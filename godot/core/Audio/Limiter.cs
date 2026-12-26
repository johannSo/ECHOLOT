namespace Echolot.Core.Audio;

/// <summary>
/// End of the mixer: compressor, the gain that takes back what Chrome adds behind it, and a soft clipper. The compressor
/// repeats Chromium's DynamicsCompressor step by step, in 32-bit floats, with the settings of AudioEngine.ts.
/// </summary>
public sealed class Limiter
{
    private const float Threshold = -5, Knee = 4, Ratio = 16, Attack = 0.002f, Release = 0.14f;
    /// <summary>The compressor of the browser raises everything behind it on its own; this takes back exactly that.</summary>
    private const float Makeup = 0.77f;
    /// <summary>The peaks pass 6 ms after they have been measured.</summary>
    private const int Delay = 288;
    /// <summary>The gain is planned anew after this many samples.</summary>
    private const int Division = 32;
    private const int CurveSize = 2049;
    private const float HalfPi = MathF.PI / 2;

    // Curve: straight up to the threshold, then a knee, then the ratio
    private readonly float _threshold = ToLinear(Threshold), _kneeEnd = ToLinear(Threshold + Knee), _kneeEndOut, _k, _post;
    /// <summary>Frames to let go, as a polynomial of the compression.</summary>
    private readonly float _a, _b, _c, _d, _e;
    private readonly float[] _shape = new float[CurveSize];

    private readonly float[] _left = new float[512], _right = new float[512];
    private int _read, _write = Delay;
    private float _detector, _gain = 1, _deepest = -1;

    /// <summary>For tests: without the gain and the clipper behind the compressor.</summary>
    public bool CompressorOnly { get; init; }

    public Limiter()
    {
        _k = KAtSlope(1 / Ratio);
        _kneeEndOut = ToDecibels(KneeCurve(_kneeEnd, _k));
        _post = MathF.Pow(1 / Saturate(1), 0.6f);

        const float frames = Dsp.Rate * Release;
        const float y1 = frames * 0.09f, y2 = frames * 0.16f, y3 = frames * 0.42f, y4 = frames * 0.98f;
        _a = 0.9999999999999998f * y1 + 1.8432219684323923e-16f * y2 - 1.9373394351676423e-16f * y3 + 8.824516011816245e-18f * y4;
        _b = -1.5788320352845888f * y1 + 2.3305837032074286f * y2 - 0.9141194204840429f * y3 + 0.1623677525612032f * y4;
        _c = 0.5334142869106424f * y1 - 1.272736789213631f * y2 + 0.9258856042207512f * y3 - 0.18656310191776226f * y4;
        _d = 0.08783463138207234f * y1 - 0.1694162967925622f * y2 + 0.08588057951595272f * y3 - 0.00429891410546283f * y4;
        _e = -0.042416883008123074f * y1 + 0.1115693827987602f * y2 - 0.09764676325265872f * y3 + 0.028494263462021576f * y4;

        for (var i = 0; i < CurveSize; i++)
        {
            double x = i / 1024.0 - 1, a = Math.Abs(x);
            _shape[i] = (float)(Math.Sign(x) * (a < 0.7 ? a : 0.7 + 0.22 * Math.Tanh((a - 0.7) / 0.22)));
        }
    }

    private static float ToLinear(float decibels) => MathF.Pow(10, 0.05f * decibels);
    private static float ToDecibels(float linear) => 20 * MathF.Log10(linear);

    private float KneeCurve(float x, float k) => x < _threshold ? x : _threshold + (1 - MathF.Exp(-k * (x - _threshold))) / k;

    private float Saturate(float x)
    {
        if (x < _kneeEnd) return KneeCurve(x, _k);
        return ToLinear(_kneeEndOut + (ToDecibels(x) - (Threshold + Knee)) / Ratio);
    }

    private float SlopeAt(float x, float k)
    {
        if (x < _threshold) return 1;
        var x2 = x * 1.001f;
        return (ToDecibels(KneeCurve(x2, k)) - ToDecibels(KneeCurve(x, k))) / (ToDecibels(x2) - ToDecibels(x));
    }

    /// <summary>Bend of the knee with which it ends in the wanted slope.</summary>
    private float KAtSlope(float slope)
    {
        float min = 0.1f, max = 10000, k = 5;
        for (var i = 0; i < 15; i++)
        {
            if (SlopeAt(_kneeEnd, k) < slope) max = k;
            else min = k;
            k = MathF.Sqrt(min * max);
        }
        return k;
    }

    /// <summary>The clipper, a table with straight lines between its points like a WaveShaperNode.</summary>
    public float Shape(float x)
    {
        var at = 0.5f * (x + 1) * (CurveSize - 1);
        if (at <= 0) return _shape[0];
        if (at >= CurveSize - 1) return _shape[^1];
        var i = (int)at;
        var part = at - i;
        return (1 - part) * _shape[i] + part * _shape[i + 1];
    }

    /// <summary>One block, in place.</summary>
    public void Process(Bus bus)
    {
        for (var at = 0; at < Dsp.Block; at += Division) Divide(bus.Left.AsSpan(at, Division), bus.Right.AsSpan(at, Division));
        bus.Silent = false;
    }

    private void Divide(Span<float> left, Span<float> right)
    {
        const float attackFrames = Attack * Dsp.Rate, detectorRelease = 0.0025f * Dsp.Rate;
        // Slowest release of the detector, for everything below the threshold
        var slowest = ToLinear(2 / detectorRelease) - 1;
        // Bent beforehand, so that the sine below leads to the wanted gain
        var wanted = MathF.Asin(_detector) / HalfPi;
        var apart = ToDecibels(_gain / wanted);
        float rate;
        if (wanted > _gain)
        {
            _deepest = -1;
            if (!float.IsFinite(apart)) apart = -1;
            // The deeper the compression, the faster it lets go.
            var x = 0.25f * (Math.Clamp(apart, -12, 0) + 12);
            float x2 = x * x, x3 = x2 * x, x4 = x2 * x2;
            rate = ToLinear(5 / (_a + _b * x + _c * x2 + _d * x3 + _e * x4));
        }
        else
        {
            if (!float.IsFinite(apart)) apart = 1;
            if (_deepest == -1 || _deepest < apart) _deepest = apart;
            rate = 1 - MathF.Pow(0.25f / Math.Max(0.5f, _deepest), 1 / attackFrames);
        }
        float detector = _detector, gain = _gain;
        for (var i = 0; i < left.Length; i++)
        {
            _left[_write] = left[i];
            _right[_write] = right[i];
            var input = Math.Max(Math.Abs(left[i]), Math.Abs(right[i]));
            var attenuation = 1f;
            var release = slowest;
            if (input >= _threshold)
            {
                attenuation = Saturate(input) / input;
                release = ToLinear(Math.Max(2, -ToDecibels(attenuation)) / detectorRelease) - 1;
            }
            detector += (attenuation - detector) * (attenuation > detector ? release : 1);
            detector = Math.Min(1, detector);
            if (!float.IsFinite(detector)) detector = 1;

            if (rate < 1) gain += (wanted - gain) * rate;
            else gain = Math.Min(1, gain * rate);

            var total = _post * (gain == 1 ? 1 : MathF.Sin(HalfPi * gain));
            left[i] = Finish(_left[_read] * total);
            right[i] = Finish(_right[_read] * total);
            _read = (_read + 1) & 511;
            _write = (_write + 1) & 511;
        }
        (_detector, _gain) = (detector, gain);
    }

    private float Finish(float x)
    {
        if (CompressorOnly) return x;
        x *= Makeup;
        // Up to 0.7 the table is the straight line itself.
        return Math.Abs(x) < 0.699f ? x : Shape(x);
    }
}
