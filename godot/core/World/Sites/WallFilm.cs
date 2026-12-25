using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>
/// Port of biofilm() in src/entities/sites/candor.ts: a sheet laid onto a true wall by rays from the middle of the room. Its
/// depth is smoothed, so that it spans the cracks and no edge of the rock pierces it.
/// </summary>
public sealed class WallFilm
{
    /// <summary>Size in m, and rays along both sides.</summary>
    public const double Width = 4.6, Height = 2.7;
    private const int Across = 92, Upwards = 54;
    /// <summary>The rays start this far in front of the wall.</summary>
    private const double Start = 2.2;

    private readonly DVec3 _center;
    private readonly double[] _depth;

    /// <summary>Horizontal direction out of the wall, and along it.</summary>
    public DVec3 Out { get; }
    public DVec3 Right { get; }
    public DVec3 Middle { get; }

    public WallFilm(TriBvh wall, DVec3 center, DVec3 outwards)
    {
        outwards.Y = 0;
        Out = outwards.Normalized();
        Right = DVec3.UnitY.Cross(Out).Normalized();
        center.Y -= 0.15;
        _center = center;
        _depth = Smooth(Widest(Measure(wall)));
        Middle = Point(0.5, 0.5).AddScaled(Out, Depth(0.5, 0.5) + 0.02);
    }

    private DVec3 Point(double u, double v) => _center.AddScaled(Right, (u - 0.5) * Width).AddScaled(DVec3.UnitY, (v - 0.5) * Height);

    /// <summary>Depth of the wall in front of the plane of the film. Holes and what lies far off get the mean.</summary>
    private float[] Measure(TriBvh wall)
    {
        var depth = new float[Across * Upwards];
        double mean = 0;
        var n = 0;
        for (var j = 0; j < Upwards; j++)
        {
            for (var i = 0; i < Across; i++)
            {
                var from = Point(i / (Across - 1.0), j / (Upwards - 1.0)).AddScaled(Out, Start);
                var hits = wall.RaycastFirst(from, -Out, 0, double.PositiveInfinity, out var hit);
                depth[j * Across + i] = hits ? (float)(Start - hit.Distance) : float.NaN;
            }
        }
        foreach (var d in depth)
        {
            if (float.IsNaN(d)) continue;
            mean += d;
            n++;
        }
        mean /= Math.Max(1, n);
        for (var i = 0; i < depth.Length; i++) if (!(Math.Abs(depth[i] - mean) < 1.3)) depth[i] = (float)mean;
        return depth;
    }

    /// <summary>Largest value around every point, twice.</summary>
    private static float[] Widest(float[] depth)
    {
        for (var pass = 0; pass < 2; pass++)
        {
            var before = (float[])depth.Clone();
            for (var j = 0; j < Upwards; j++)
            {
                for (var i = 0; i < Across; i++)
                {
                    ref var here = ref depth[j * Across + i];
                    for (var y = Math.Max(0, j - 1); y <= Math.Min(Upwards - 1, j + 1); y++)
                        for (var x = Math.Max(0, i - 1); x <= Math.Min(Across - 1, i + 1); x++) here = Math.Max(here, before[y * Across + x]);
                }
            }
        }
        return depth;
    }

    /// <summary>Mean around every point, eight times, but never behind the wall.</summary>
    private static double[] Smooth(float[] wall)
    {
        var smooth = (float[])wall.Clone();
        for (var pass = 0; pass < 8; pass++)
        {
            var next = new float[smooth.Length];
            for (var j = 0; j < Upwards; j++)
            {
                for (var i = 0; i < Across; i++)
                {
                    double sum = 0;
                    var n = 0;
                    for (var y = Math.Max(0, j - 1); y <= Math.Min(Upwards - 1, j + 1); y++)
                    {
                        for (var x = Math.Max(0, i - 1); x <= Math.Min(Across - 1, i + 1); x++)
                        {
                            sum += smooth[y * Across + x];
                            n++;
                        }
                    }
                    next[j * Across + i] = (float)Math.Max(sum / n, wall[j * Across + i] + 0.004);
                }
            }
            smooth = next;
        }
        return Array.ConvertAll(smooth, d => (double)d);
    }

    private double Depth(double u, double v)
    {
        double x = MathX.Saturate(u) * (Across - 1), y = MathX.Saturate(v) * (Upwards - 1);
        int i = Math.Min(Across - 2, (int)Math.Floor(x)), j = Math.Min(Upwards - 2, (int)Math.Floor(y)), o = j * Across + i;
        double f = x - i, g = y - j;
        return (_depth[o] * (1 - f) + _depth[o + 1] * f) * (1 - g) + (_depth[o + Across] * (1 - f) + _depth[o + Across + 1] * f) * g;
    }

    /// <summary>Point and normal of the film at u, v (0…1).</summary>
    public (DVec3 Pos, DVec3 Normal) Surface(double u, double v)
    {
        const double e = 0.012;
        var pos = Point(u, v).AddScaled(Out, Depth(u, v) + 0.006);
        var du = (Depth(u + e, v) - Depth(u - e, v)) / (2 * e * Width);
        var dv = (Depth(u, v + e) - Depth(u, v - e)) / (2 * e * Height);
        return (pos, Out.AddScaled(Right, -du).AddScaled(DVec3.UnitY, -dv).Normalized());
    }
}
