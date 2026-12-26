using System.Numerics;
using System.Runtime.InteropServices;

namespace Echolot.Core.Audio;

/// <summary>
/// The answer of a room, cut into parts and transformed, ready for <see cref="Convolver"/>. The first 1024 samples stand in
/// parts of one block, so that the room answers without delay; the rest in parts of 1024, which is eight times less work.
/// </summary>
public sealed class RoomAnswer
{
    internal const int Small = Dsp.Block, Large = 1024;
    /// <summary>One bin more than half the transform, filled up to whole vectors.</summary>
    internal const int SmallBins = Small + 16, LargeBins = Large + 16;

    /// <summary>Samples of the answer.</summary>
    public int Length { get; }
    /// <summary>Per part: left real, left imaginary, right real, right imaginary.</summary>
    internal readonly float[] Head, Tail;
    internal readonly int HeadParts, TailParts;

    public RoomAnswer(float[] left, float[] right)
    {
        Length = left.Length;
        HeadParts = Math.Min(Large / Small, Parts(Length, Small));
        TailParts = Parts(Length - Large, Large);
        Head = Transform(left, right, 0, HeadParts, Small, SmallBins);
        Tail = Transform(left, right, Large, TailParts, Large, LargeBins);
    }

    private static int Parts(int samples, int size) => Math.Max(0, (samples + size - 1) / size);

    private static float[] Transform(float[] left, float[] right, int from, int parts, int size, int bins)
    {
        var fft = new Fft(2 * size);
        var result = new float[parts * 4 * bins];
        for (var p = 0; p < parts; p++)
        {
            var re = new float[2 * size];
            var im = new float[2 * size];
            var at = from + p * size;
            var n = Math.Min(size, left.Length - at);
            Array.Copy(left, at, re, 0, n);
            Array.Copy(right, at, im, 0, n);
            fft.Transform(re, im);
            Split(re, im, result.AsSpan(p * 4 * bins, 4 * bins), size, bins);
        }
        return result;
    }

    /// <summary>Both channels were transformed at once as real and imaginary part; takes them apart.</summary>
    internal static void Split(float[] re, float[] im, Span<float> to, int size, int bins)
    {
        Span<float> lr = to[..bins], li = to.Slice(bins, bins), rr = to.Slice(2 * bins, bins), ri = to.Slice(3 * bins, bins);
        var mask = 2 * size - 1;
        for (var k = 0; k <= size; k++)
        {
            var m = -k & mask;
            lr[k] = 0.5f * (re[k] + re[m]);
            li[k] = 0.5f * (im[k] - im[m]);
            rr[k] = 0.5f * (im[k] + im[m]);
            ri[k] = 0.5f * (re[m] - re[k]);
        }
    }
}

/// <summary>ConvolverNode without normalisation: left with left, right with right. All memory is taken at the beginning.</summary>
public sealed class Convolver
{
    /// <summary>One size of parts: remembers the transformed input and multiplies it with the answer.</summary>
    private sealed class Stage(int size, int bins, int parts)
    {
        private readonly Fft _fft = new(2 * size);
        private readonly float[] _past = new float[parts * 4 * bins], _sum = new float[4 * bins];
        private readonly float[] _inLeft = new float[2 * size], _inRight = new float[2 * size];
        private readonly float[] _re = new float[2 * size], _im = new float[2 * size];
        private int _newest;

        public void Clear()
        {
            Array.Clear(_past);
            Array.Clear(_inLeft);
            Array.Clear(_inRight);
        }

        /// <summary>Takes `size` samples and gives as many: the input so far with the answer of this stage.</summary>
        public void Run(ReadOnlySpan<float> left, ReadOnlySpan<float> right, float[] answer, int used, Span<float> outLeft, Span<float> outRight)
        {
            Array.Copy(_inLeft, size, _inLeft, 0, size);
            Array.Copy(_inRight, size, _inRight, 0, size);
            left.CopyTo(_inLeft.AsSpan(size));
            right.CopyTo(_inRight.AsSpan(size));
            Array.Copy(_inLeft, _re, 2 * size);
            Array.Copy(_inRight, _im, 2 * size);
            _fft.Transform(_re, _im);
            _newest = (_newest + parts - 1) % parts;
            var block = 4 * bins;
            RoomAnswer.Split(_re, _im, _past.AsSpan(_newest * block, block), size, bins);

            Array.Clear(_sum);
            for (var p = 0; p < used; p++)
            {
                var x = _past.AsSpan((_newest + p) % parts * block, block);
                var h = answer.AsSpan(p * block, block);
                Accumulate(x[..(2 * bins)], h[..(2 * bins)], _sum.AsSpan(0, 2 * bins));
                Accumulate(x[(2 * bins)..], h[(2 * bins)..], _sum.AsSpan(2 * bins, 2 * bins));
            }

            // Join both channels again and go back; the arrays are exchanged, which turns the direction around.
            for (var k = 0; k <= size; k++)
            {
                float lr = _sum[k], li = _sum[bins + k], rr = _sum[2 * bins + k], ri = _sum[3 * bins + k];
                _re[k] = lr - ri;
                _im[k] = li + rr;
                if (k is 0 || k == size) continue;
                _re[2 * size - k] = lr + ri;
                _im[2 * size - k] = rr - li;
            }
            _fft.Transform(_im, _re);
            var scale = 1f / (2 * size);
            for (var i = 0; i < size; i++)
            {
                outLeft[i] = _re[size + i] * scale;
                outRight[i] = _im[size + i] * scale;
            }
        }

        /// <summary>sum += x * h for complex numbers, all real parts before all imaginary ones.</summary>
        private void Accumulate(ReadOnlySpan<float> x, ReadOnlySpan<float> h, Span<float> sum)
        {
            var xr = MemoryMarshal.Cast<float, Vector<float>>(x[..bins]);
            var xi = MemoryMarshal.Cast<float, Vector<float>>(x[bins..]);
            var hr = MemoryMarshal.Cast<float, Vector<float>>(h[..bins]);
            var hi = MemoryMarshal.Cast<float, Vector<float>>(h[bins..]);
            var sr = MemoryMarshal.Cast<float, Vector<float>>(sum[..bins]);
            var si = MemoryMarshal.Cast<float, Vector<float>>(sum[bins..]);
            for (var k = 0; k < sr.Length; k++)
            {
                sr[k] += xr[k] * hr[k] - xi[k] * hi[k];
                si[k] += xr[k] * hi[k] + xi[k] * hr[k];
            }
        }
    }

    private readonly Stage _head = new(RoomAnswer.Small, RoomAnswer.SmallBins, RoomAnswer.Large / RoomAnswer.Small);
    private readonly Stage _tail;
    private readonly int _longest;
    private readonly float[] _collectLeft = new float[RoomAnswer.Large], _collectRight = new float[RoomAnswer.Large];
    private readonly float[] _tailLeft = new float[RoomAnswer.Large], _tailRight = new float[RoomAnswer.Large];
    private int _collected;
    /// <summary>Samples of silence at the input; after the length of the answer nothing sounds any more.</summary>
    private int _quiet = int.MaxValue / 2;
    private RoomAnswer? _answer;

    /// <param name="longest">Samples of the longest answer that will ever be used.</param>
    public Convolver(int longest)
    {
        _longest = Math.Max(longest, 2 * RoomAnswer.Large);
        _tail = new Stage(RoomAnswer.Large, RoomAnswer.LargeBins, _longest / RoomAnswer.Large);
    }

    /// <summary>The room; a new one starts silent, as in WebAudio.</summary>
    public void Load(RoomAnswer answer)
    {
        if (answer.Length > _longest) throw new ArgumentException("answer of the room is too long", nameof(answer));
        _answer = answer;
        _head.Clear();
        _tail.Clear();
        Array.Clear(_tailLeft);
        Array.Clear(_tailRight);
        Array.Clear(_collectLeft);
        Array.Clear(_collectRight);
        _collected = 0;
        _quiet = int.MaxValue / 2;
    }

    /// <summary>One block in place: sound in, only the room out.</summary>
    public void Process(Bus bus)
    {
        if (_answer is null)
        {
            bus.Clear();
            return;
        }
        if (bus.Silent)
        {
            if (_quiet > _answer.Length + 2 * RoomAnswer.Large) return;
            _quiet += Dsp.Block;
        }
        else
        {
            _quiet = 0;
        }
        bus.Left.CopyTo(_collectLeft, _collected);
        bus.Right.CopyTo(_collectRight, _collected);
        _head.Run(bus.Left, bus.Right, _answer.Head, _answer.HeadParts, bus.Left, bus.Right);
        if (_answer.TailParts > 0)
        {
            Dsp.Add(bus.Left, _tailLeft.AsSpan(_collected, Dsp.Block));
            Dsp.Add(bus.Right, _tailRight.AsSpan(_collected, Dsp.Block));
        }
        bus.Silent = false;
        _collected += Dsp.Block;
        if (_collected < RoomAnswer.Large) return;
        _collected = 0;
        if (_answer.TailParts > 0) _tail.Run(_collectLeft, _collectRight, _answer.Tail, _answer.TailParts, _tailLeft, _tailRight);
    }
}
