namespace Echolot.Core.Audio;

/// <summary>
/// A piece of music that is unpacked while it plays. A loading thread fills a ring (<see cref="Fill"/>), the audio thread empties
/// it. Both count samples since the beginning of the piece and never jump back: if the loading thread is late, there is silence and
/// the music goes on in its bar afterwards. Always at normal speed.
/// </summary>
public sealed class MusicStream : SampleSource, IDisposable
{
    /// <summary>
    /// 10.9 s. The game asks for more once per frame as soon as less than 3/4 are left, so the music outlasts 8 s in which the game
    /// stands still (loading, a driver that compiles shaders).
    /// </summary>
    private const int Capacity = 1 << 19;
    private const int Part = 4096;

    private readonly IPcmReader _reader;
    private readonly long _length, _offset;
    private readonly bool _loop;
    private readonly float[]? _seam;
    private readonly float[] _left = new float[Capacity], _right = new float[Capacity];
    private readonly float[] _part;
    private readonly Lock _filling = new();
    private bool _disposed;

    /// <summary>The ring holds the samples from _base up to _head; the audio thread stands at _play.</summary>
    private long _base, _head, _play;
    /// <summary>Where the reader stands in the recording.</summary>
    private long _at;

    /// <param name="length">Samples of the recording that count (the reader may have a few more).</param>
    /// <param name="offset">Sample at which the music begins.</param>
    /// <param name="seam">Per channel the step behind the jump back, see <see cref="Clip.Seam"/>.</param>
    public MusicStream(IPcmReader reader, long length, bool loop, long offset = 0, float[]? seam = null)
    {
        _reader = reader;
        _length = length;
        _loop = loop;
        _seam = seam;
        _part = new float[Part * reader.Channels];
        _offset = loop ? offset % length : Math.Min(offset, length);
        _at = _offset;
        if (_at > 0) reader.Seek(_at);
    }

    public override int Channels => 2;
    /// <summary>The audio thread fills the ring itself when it runs dry. For rendering faster than real time.</summary>
    public bool Offline { get; set; }
    /// <summary>Samples ready to be played.</summary>
    public long Ahead => Math.Max(0, Volatile.Read(ref _head) - Volatile.Read(ref _play));
    /// <summary>A loading thread is at work or was asked to. Belongs to the game thread.</summary>
    public bool Asked { get; set; }
    public bool WantsMore => !_disposed && !Finished && Ahead < Capacity / 4 * 3;
    private bool Finished => !_loop && Volatile.Read(ref _head) >= _length - _offset;
    public long Bytes => 2L * Capacity * sizeof(float) + _reader.Bytes;
    /// <summary>Samples that were due but not there yet.</summary>
    public long Missed { get; private set; }

    /// <summary>Loading thread: fills the ring, at most so many samples.</summary>
    public void Fill(int most = Capacity)
    {
        lock (_filling)
        {
            while (most > 0 && !_disposed && !Finished)
            {
                var play = Volatile.Read(ref _play);
                if (play > _head) CatchUp(play);
                var room = Capacity - (_head - Math.Max(play, _base));
                if (room < Part) return;
                most -= Unpack();
            }
        }
    }

    /// <summary>The audio thread is ahead (no output for a while): goes on just before it.</summary>
    private void CatchUp(long play)
    {
        // This order: while it changes, the ring looks empty to the audio thread.
        Volatile.Write(ref _base, play);
        Volatile.Write(ref _head, play);
        _at = _loop ? (_offset + play) % _length : Math.Min(_length, _offset + play);
        if (_at < _length) _reader.Seek(_at);
    }

    private int Unpack()
    {
        if (_at >= _length)
        {
            _at = 0;
            _reader.Seek(0);
        }
        var channels = _reader.Channels;
        var n = (int)Math.Min(Part, _length - _at);
        var got = _reader.Read(_part.AsSpan(0, n * channels));
        if (got == 0)
        {
            // Shorter than it should be: silence, so that the bars stay right.
            got = n;
            Array.Clear(_part);
        }
        for (var i = 0; i < got; i++)
        {
            var to = (int)((_head + i) % Capacity);
            float l = _part[i * channels], r = _part[i * channels + channels - 1];
            if (_seam is not null && _at + i < Clip.SeamFade)
            {
                l -= Clip.Seam(_seam[0], _at + i);
                r -= Clip.Seam(_seam[^1], _at + i);
            }
            _left[to] = l;
            _right[to] = r;
        }
        _at += got;
        Volatile.Write(ref _head, _head + got);
        return got;
    }

    /// <summary>The place was chosen when the stream was made.</summary>
    public override void Begin(double sample) { }

    public override int Read(Span<float> left, Span<float> right, double rate)
    {
        var n = _loop ? left.Length : (int)Math.Clamp(_length - _offset - _play, 0, left.Length);
        if (Offline && Volatile.Read(ref _head) < _play + n) Fill();
        // The base after the head: a ring that is being moved then looks empty.
        long head = Volatile.Read(ref _head), first = Volatile.Read(ref _base);
        for (var i = 0; i < n; i++)
        {
            var at = _play + i;
            if (at < first || at >= head)
            {
                left[i] = right[i] = 0;
                Missed++;
                continue;
            }
            var from = (int)(at % Capacity);
            left[i] = _left[from];
            right[i] = _right[from];
        }
        Volatile.Write(ref _play, _play + n);
        return n;
    }

    public override bool Skip(long samples, double rate)
    {
        Volatile.Write(ref _play, _play + samples);
        return _loop || _play < _length - _offset;
    }

    public void Dispose()
    {
        _disposed = true;
        lock (_filling) _reader.Dispose();
    }
}
