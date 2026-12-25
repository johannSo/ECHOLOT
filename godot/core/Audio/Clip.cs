using NVorbis;

namespace Echolot.Core.Audio;

/// <summary>A short sound, completely in memory: one or two channels at 48 kHz.</summary>
public sealed class Clip(float[][] channels)
{
    /// <summary>Length of the correction behind a loop's jump back, 20 ms (SEAM_FADE in tools/assets/audio.mjs).</summary>
    public const int SeamFade = 960;

    public float[][] Channels => channels;
    public int Samples => channels[0].Length;
    public long Bytes => (long)Samples * channels.Length * sizeof(float);
    public double Duration => (double)Samples / Dsp.Rate;

    /// <summary>Unpacks an Ogg Vorbis file. samples is the exact length, or 0 if unknown; NVorbis returns a few too many.</summary>
    public static Clip Decode(byte[] file, int samples = 0, float[]? seam = null)
    {
        using var reader = new VorbisPcm(file);
        var n = samples > 0 ? samples : (int)reader.Samples;
        var channels = new float[reader.Channels][];
        for (var ch = 0; ch < channels.Length; ch++) channels[ch] = new float[n];
        var part = new float[4096 * channels.Length];
        for (var at = 0; at < n;)
        {
            var got = Math.Min(reader.Read(part), n - at);
            if (got == 0) break;
            for (var ch = 0; ch < channels.Length; ch++) for (var i = 0; i < got; i++) channels[ch][at + i] = part[i * channels.Length + ch];
            at += got;
        }
        if (seam is not null) for (var ch = 0; ch < channels.Length; ch++) for (var i = 0; i < Math.Min(SeamFade, n); i++) channels[ch][i] -= Seam(seam[ch], i);
        return new Clip(channels);
    }

    /// <summary>What has to be taken off sample i after the jump back: the step that Vorbis added there.</summary>
    public static float Seam(float step, long i) => i >= SeamFade ? 0 : (float)(step * (0.5 + 0.5 * Math.Cos(Math.PI * i / SeamFade)));
}

/// <summary>Reads a long recording piece by piece. Used by one thread at a time.</summary>
public interface IPcmReader : IDisposable
{
    int Channels { get; }
    long Samples { get; }
    /// <summary>What it takes in memory.</summary>
    long Bytes { get; }
    void Seek(long sample);
    /// <summary>Channels alternate. Returns samples per channel, 0 at the end.</summary>
    int Read(Span<float> to);
}

/// <summary>
/// Ogg Vorbis through NVorbis. Its SeekTo (0.10.5) only works in the middle of a file: on the first page it throws, never returns or
/// comes out elsewhere, on the last one it throws. So both ends are reached by reading on from a safe place.
/// </summary>
public sealed class VorbisPcm : IPcmReader
{
    /// <summary>Far more than a page, which holds about 1 s.</summary>
    private const int Unsafe = 2 * Dsp.Rate;

    private readonly byte[] _file;
    private VorbisReader _reader;
    private float[]? _dropped;

    public VorbisPcm(byte[] file)
    {
        _file = file;
        _reader = Open();
        if (_reader.SampleRate == Dsp.Rate && _reader.Channels is 1 or 2) return;
        _reader.Dispose();
        throw new InvalidDataException($"{_reader.SampleRate} Hz with {_reader.Channels} channels");
    }

    public int Channels => _reader.Channels;
    public long Samples => _reader.TotalSamples;
    public long Bytes => _file.Length;
    public int Read(Span<float> to) => _reader.ReadSamples(to) / Channels;
    public void Dispose() => _reader.Dispose();

    private VorbisReader Open() => new(new MemoryStream(_file, false)) { ClipSamples = false };

    public void Seek(long sample)
    {
        var safe = Math.Min(sample, Samples - Unsafe);
        if (safe < Unsafe)
        {
            _reader.Dispose();
            _reader = Open();
            safe = 0;
        }
        else
        {
            _reader.SeekTo(safe);
        }
        if (safe == sample) return;
        _dropped ??= new float[4096 * Channels];
        for (var left = sample - safe; left > 0;)
        {
            var got = Read(_dropped.AsSpan(0, (int)Math.Min(4096, left) * Channels));
            if (got == 0) return;
            left -= got;
        }
    }
}

/// <summary>A clip as a recording, for tests and calculated sounds.</summary>
public sealed class ClipPcm(Clip clip) : IPcmReader
{
    private int _at;
    public int Channels => clip.Channels.Length;
    public long Samples => clip.Samples;
    public long Bytes => clip.Bytes;
    public void Seek(long sample) => _at = (int)sample;

    public int Read(Span<float> to)
    {
        var n = Math.Min(to.Length / Channels, clip.Samples - _at);
        for (var ch = 0; ch < Channels; ch++) for (var i = 0; i < n; i++) to[i * Channels + ch] = clip.Channels[ch][_at + i];
        _at += n;
        return n;
    }

    public void Dispose() { }
}
