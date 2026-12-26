using System.Runtime.Intrinsics;

namespace Echolot.Core.Audio;

public enum FilterKind { Lowpass, Highpass, Peaking }

/// <summary>Coefficients of a filter of second order, by the formulas of WebAudio's BiquadFilterNode. A0 is divided out.</summary>
public readonly record struct BiquadCoefficients(double B0, double B1, double B2, double A1, double A2)
{
    /// <summary>q counts in dB for lowpass and highpass and is the plain quality for peaking; gain in dB only matters for peaking.</summary>
    public static BiquadCoefficients Of(FilterKind kind, double hz, double q, double gain)
    {
        var f = Math.Clamp(hz / (Dsp.Rate / 2.0), 0, 1);
        var nothing = new BiquadCoefficients(0, 0, 0, 0, 0);
        var everything = new BiquadCoefficients(1, 0, 0, 0, 0);
        if (kind == FilterKind.Peaking)
        {
            var a = Math.Pow(10, gain / 40);
            if (f is <= 0 or >= 1) return everything;
            if (q <= 0) return new BiquadCoefficients(a * a, 0, 0, 0, 0);
            var (sin, cos) = Math.SinCos(Math.PI * f);
            var alpha = sin / (2 * q);
            return Divided(1 + alpha * a, -2 * cos, 1 - alpha * a, 1 + alpha / a, -2 * cos, 1 - alpha / a);
        }
        var low = kind == FilterKind.Lowpass;
        if (f >= 1) return low ? everything : nothing;
        if (f <= 0) return low ? nothing : everything;
        {
            var (sin, cos) = Math.SinCos(Math.PI * f);
            var alpha = sin / (2 * Math.Pow(10, q / 20));
            var beta = low ? (1 - cos) / 2 : (1 + cos) / 2;
            return Divided(beta, low ? 2 * beta : -2 * beta, beta, 1 + alpha, -2 * cos, 1 - alpha);
        }
    }

    private static BiquadCoefficients Divided(double b0, double b1, double b2, double a0, double a1, double a2) => new(b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0);

    /// <summary>How much louder a tone of this frequency comes out (1 = the same).</summary>
    public double Magnitude(double hz)
    {
        var w = 2 * Math.PI * hz / Dsp.Rate;
        var z = System.Numerics.Complex.FromPolarCoordinates(1, -w);
        return ((B0 + (B1 + B2 * z) * z) / (1 + (A1 + A2 * z) * z)).Magnitude;
    }
}

/// <summary>BiquadFilterNode for one or two channels. Frequency and gain may move; then the coefficients follow with every sample.</summary>
public sealed class Biquad(FilterKind kind, Param frequency, double q, Param? gain = null)
{
    /// <summary>So quiet that the filter may rest (-200 dB).</summary>
    private const double Nothing = 1e-10;

    private BiquadCoefficients _c;
    private double _hz = double.NaN, _gain = double.NaN;
    /// <summary>The last two inputs and outputs, left and right.</summary>
    private Vector128<double> _x1, _x2, _y1, _y2;
    private bool _resting = true;

    public Param Frequency => frequency;
    public Param? Gain => gain;

    public void Process(Bus bus, long frame, Span<float> scratch, Span<float> scratch2)
    {
        if (bus.Silent && _resting) return;
        Process(bus.Left, bus.Right, frame, scratch, scratch2);
        if (!bus.Silent)
        {
            _resting = false;
            return;
        }
        // Only what rings on is left.
        var rest = Vector128.Max(Vector128.Max(Vector128.Abs(_y1), Vector128.Abs(_y2)), Vector128.Max(Vector128.Abs(_x1), Vector128.Abs(_x2)));
        _resting = rest[0] < Nothing && rest[1] < Nothing;
        bus.Silent = false;
        if (_resting) _x1 = _x2 = _y1 = _y2 = default;
    }

    /// <summary>In place. right may be empty.</summary>
    public void Process(Span<float> left, Span<float> right, long frame, Span<float> scratch, Span<float> scratch2)
    {
        var hz = frequency.Fill(frame, scratch);
        float? db = gain is null ? 0 : gain.Fill(frame, scratch2);
        if (hz is { } h && db is { } g)
        {
            if (h != _hz || g != _gain) (_c, _hz, _gain) = (BiquadCoefficients.Of(kind, h, q, g), h, g);
            Run(left, right, _c);
            return;
        }
        for (var i = 0; i < left.Length; i++)
        {
            var c = BiquadCoefficients.Of(kind, hz ?? scratch[i], q, db ?? scratch2[i]);
            Run(left.Slice(i, 1), right.IsEmpty ? right : right.Slice(i, 1), c);
        }
        _hz = double.NaN;
    }

    private void Run(Span<float> left, Span<float> right, in BiquadCoefficients c)
    {
        Vector128<double> b0 = Vector128.Create(c.B0), b1 = Vector128.Create(c.B1), b2 = Vector128.Create(c.B2);
        Vector128<double> a1 = Vector128.Create(c.A1), a2 = Vector128.Create(c.A2);
        Vector128<double> x1 = _x1, x2 = _x2, y1 = _y1, y2 = _y2;
        for (var i = 0; i < left.Length; i++)
        {
            var x = Vector128.Create(left[i], right.IsEmpty ? 0.0 : right[i]);
            var y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
            left[i] = (float)y[0];
            if (!right.IsEmpty) right[i] = (float)y[1];
            x2 = x1;
            x1 = x;
            y2 = y1;
            y1 = y;
        }
        (_x1, _x2, _y1, _y2) = (x1, x2, y1, y2);
    }
}
