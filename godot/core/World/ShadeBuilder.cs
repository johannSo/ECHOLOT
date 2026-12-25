using Echolot.Core.Maths;

namespace Echolot.Core.World;

// Port of the far shadows in src/world/terrain.worker.ts.

/// <summary>
/// Shadow height map number K (0 = finest) of N×N points: the plane through Up with axes East and North, half an edge
/// long Half metres. Sun is in reference axes.
/// </summary>
public readonly record struct ShadeJob(int K, int N, double Half, DVec3 Up, DVec3 East, DVec3 North, DVec3 Sun);

/// <summary>Data holds the height of the shadow edge and the distance to what casts it, two numbers per point.</summary>
public sealed record ShadeData(ShadeJob Job, float[] Data);

/// <summary>
/// S(x) = highest shadow edge above x in plane coordinates, T = distance to its cause, found column by column away from
/// the sun. Remembers the last map of each level: the coarser one tells what shades from outside the finer one.
/// </summary>
public sealed class ShadeBuilder(HeightField field)
{
    private readonly (ShadeJob Job, float[] S)?[] _last = new (ShadeJob, float[])?[4];

    /// <summary>cancelled is asked between rows; a cancelled run returns null.</summary>
    public ShadeData? Build(in ShadeJob j, Func<bool>? cancelled = null)
    {
        var n = j.N;
        double R = field.R, px = 2 * j.Half / n;
        var heights = new float[n * n];
        for (var y = 0; y < n; y++)
        {
            for (var x = 0; x < n; x++)
            {
                double a = ((x + 0.5) * px - j.Half) / R, b = ((y + 0.5) * px - j.Half) / R;
                var c = Math.Sqrt(Math.Max(0.01, 1 - a * a - b * b));
                var h = field.Height(j.Up * c + j.East * a + j.North * b, px * 0.45);
                heights[y * n + x] = (float)((R + h) * c - R);
            }
            if (cancelled?.Invoke() == true) return null;
        }

        double sx = j.Sun.Dot(j.East), sy = j.Sun.Dot(j.North), sz = j.Sun.Dot(j.Up), flat = MathX.Hypot(sx, sy);
        float[] S = new float[n * n], T = new float[n * n];
        if (flat < 0.03)
        {
            Array.Fill(S, -1e6f);
        }
        else
        {
            double tan = sz / flat, ax = sx / flat, ay = sy / flat;
            var alongX = Math.Abs(ax) >= Math.Abs(ay);
            var dm = (int)MathX.Sign(alongX ? ax : ay);
            var side = alongX ? ay / Math.Abs(ax) : ax / Math.Abs(ay);
            double step = px * Math.Sqrt(1 + side * side), drop = step * tan;
            for (var a = dm > 0 ? n - 1 : 0; a >= 0 && a < n; a -= dm)
            {
                for (var b = 0; b < n; b++)
                {
                    int x = alongX ? a : b, y = alongX ? b : a, o = y * n + x, a2 = a + dm;
                    var f = b + side;
                    var i = (int)Math.Floor(f);
                    var w = f - i;
                    if (a2 < 0 || a2 >= n || i < 0 || i + 1 >= n)
                    {
                        S[o] = (float)Outside(j, px, x, y, heights[o], drop);
                        T[o] = (float)(px * 8);
                        continue;
                    }
                    int p = alongX ? i * n + a2 : a2 * n + i, q = alongX ? p + n : p + 1;
                    double ground = heights[p] * (1 - w) + heights[q] * w, shadow = S[p] * (1 - w) + S[q] * w;
                    if (ground >= shadow)
                    {
                        S[o] = (float)(ground - drop);
                        T[o] = (float)step;
                    }
                    else
                    {
                        S[o] = (float)(shadow - drop);
                        T[o] = (float)(T[p] * (1 - w) + T[q] * w + step);
                    }
                }
            }
        }
        _last[j.K] = (j, S);
        var data = new float[n * n * 2];
        for (var i = 0; i < n * n; i++)
        {
            data[i * 2] = S[i];
            data[i * 2 + 1] = T[i];
        }
        return new ShadeData(j, data);
    }

    /// <summary>A point at the border asks the coarser map.</summary>
    private double Outside(in ShadeJob j, double px, int x, int y, double ground, double drop)
    {
        var R = field.R;
        if (_last[j.K + 1] is var (q, coarse))
        {
            double a = ((x + 0.5) * px - j.Half) / R, b = ((y + 0.5) * px - j.Half) / R;
            var c = Math.Sqrt(Math.Max(0.01, 1 - a * a - b * b));
            var d = j.Up * c + j.East * a + j.North * b;
            double X = (d.Dot(q.East) * R / q.Half * 0.5 + 0.5) * q.N - 0.5, Y = (d.Dot(q.North) * R / q.Half * 0.5 + 0.5) * q.N - 0.5;
            int i = (int)Math.Floor(X), k = (int)Math.Floor(Y);
            if (i >= 0 && k >= 0 && i < q.N - 1 && k < q.N - 1)
            {
                double fx = X - i, fy = Y - k;
                var o = k * q.N + i;
                var s = (coarse[o] * (1 - fx) + coarse[o + 1] * fx) * (1 - fy) + (coarse[o + q.N] * (1 - fx) + coarse[o + q.N + 1] * fx) * fy;
                if (s > -1e5) return (R + s) / d.Dot(q.Up) * c - R;
            }
        }
        return ground - Math.Abs(drop) * 2 - 5;
    }
}
