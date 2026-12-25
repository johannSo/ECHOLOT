using Echolot.Core.Maths;
using static Echolot.Core.World.Sites.IceNoise;

namespace Echolot.Core.World.Sites;

/// <summary>
/// Port of Wand in src/entities/sites/damascus.ts: the ice walls of the crevice, in the same axes as <see cref="CreviceSnow"/>.
/// Their basic shape follows the old passage, measured with rays and strongly smoothed; on top of it soft waves, upright
/// flutes, flat ledges with snow, and a round lip that runs out into the snow around.
/// </summary>
public sealed class CreviceWall
{
    /// <summary>Here the walls meet at the far end.</summary>
    private const double End = -30.5;
    /// <summary>The grid in which the old passage was measured: along the crevice and upwards.</summary>
    private const int Along = 45, Up = 24;
    private const double Z0 = 34, Y0 = -28, StepZ = 1.45, StepY = 1.25;

    private readonly CreviceSnow _snow;
    private readonly Func<double, double, double> _ground;
    private readonly DVec3[] _vents;
    /// <summary>Half width of the old passage on the left and on the right.</summary>
    private readonly float[][] _old;

    /// <param name="snow">The snow in it.</param>
    /// <param name="ground">Terrain without the pit, in the axes of the crevice.</param>
    /// <param name="vents">Where vapour comes out.</param>
    public CreviceWall(CreviceSnow snow, Func<double, double, double> ground, DVec3[] vents)
    {
        _snow = snow;
        _ground = ground;
        _vents = vents;
        _old = [new float[Along * Up], new float[Along * Up]];
        foreach (var grid in _old) Array.Fill(grid, float.NaN);
        for (var i = 0; i < Along; i++)
        {
            double z = Math.Max(-28, Z0 - i * StepZ), middle = snow.Middle(z);
            for (var j = 0; j < Up; j++)
            {
                var (left, right) = snow.Walls(z, Y0 + j * StepY, middle);
                for (var side = 0; side < 2; side++)
                {
                    var width = Math.Abs((side == 0 ? left : right) - middle);
                    if (width < 20) _old[side][i * Up + j] = (float)Math.Max(1.1, Math.Min(5, width));
                }
            }
        }
        for (var side = 0; side < 2; side++)
        {
            FillGaps(_old[side]);
            for (var round = 0; round < 3; round++) _old[side] = Smoothed(_old[side]);
        }
    }

    private static void FillGaps(float[] grid)
    {
        for (var i = 0; i < Along; i++)
        {
            var last = float.NaN;
            for (var j = 0; j < Up; j++) Take(i * Up + j);
            for (var j = Up - 1; j >= 0; j--) Take(i * Up + j);
            for (var j = 0; j < Up; j++)
                if (float.IsNaN(grid[i * Up + j])) grid[i * Up + j] = 2;

            void Take(int at)
            {
                if (float.IsNaN(grid[at])) grid[at] = last;
                else last = grid[at];
            }
        }
    }

    private static float[] Smoothed(float[] grid)
    {
        var smooth = new float[grid.Length];
        for (var i = 0; i < Along; i++)
        {
            for (var j = 0; j < Up; j++)
            {
                double sum = 0, weights = 0;
                for (var a = -1; a <= 1; a++)
                {
                    for (var b = -1; b <= 1; b++)
                    {
                        int u = i + a, v = j + b;
                        if (u < 0 || v < 0 || u >= Along || v >= Up) continue;
                        var weight = (2 - Math.Abs(a)) * (2 - Math.Abs(b));
                        sum += (double)grid[u * Up + v] * weight;
                        weights += weight;
                    }
                }
                smooth[i * Up + j] = (float)(sum / weights);
            }
        }
        return smooth;
    }

    private double OldWidth(int side, double z, double y)
    {
        double u = MathX.Clamp((Z0 - z) / StepZ, 0, Along - 1.001), v = MathX.Clamp((y - Y0) / StepY, 0, Up - 1.001);
        int a = (int)Math.Floor(u), b = (int)Math.Floor(v);
        double f = u - a, h = v - b;
        var grid = _old[side];
        return (grid[a * Up + b] * (1 - h) + grid[a * Up + b + 1] * h) * (1 - f) + (grid[a * Up + Up + b] * (1 - h) + grid[a * Up + Up + b + 1] * h) * f;
    }

    /// <summary>How near the next vent is, 0…1.</summary>
    public double Vent(double x, double y, double z)
    {
        var nearest = 99.0;
        foreach (var v in _vents)
        {
            double dx = x - v.X, dz = z - v.Z, dy = Math.Max(0, y - v.Y - 1) * 0.35;
            nearest = Math.Min(nearest, Math.Sqrt(dx * dx + dz * dz + dy * dy));
        }
        return Smooth(5.5, 1, nearest);
    }

    /// <summary>Half the width of the passage on a side: 0 left, 1 right.</summary>
    public double Width(int side, double z, double y)
    {
        double s = side * 37 + 5, middle = _snow.Middle(z), h = y - CreviceSnow.Height(z), wobble = Noise(z / 6, y / 9, s);
        var width = OldWidth(side, z, y) + 0.45 * Noise(z / 6.5, y / 4.5, s + 11) + 0.18 * Noise(z / 2.3, y / 2.6, s + 3);

        // Ledges: vapour has hollowed the ice in uneven bands.
        double t = y / 3.4 + 0.55 * Noise(z / 8, y / 7, s + 21) + 0.15 * Noise(z / 2, s), q = t - Math.Floor(t);
        width += 0.95 * (Smooth(0.62, 0.95, q) - q) * Smooth(-0.25, 0.45, Noise(z / 7, y / 5, s + 31));

        // Flutes: round grooves between narrow ridges, deeper near the vents.
        var phase = z / 1.35 + 1.1 * wobble + 1.5 * Noise(z / 4.2, y / 15, s + 43) + 0.3 * Noise(z / 1.5, y / 3.0, s + 41);
        var groove = Math.Sqrt(Math.Pow(Math.Sin(Math.PI * phase), 2) + 0.02);
        var flutes = Math.Max(0.8 * Vent(middle, y, z), Smooth(0.02, 0.5, Noise(z / 7, y / 10, s + 51)));
        width += (0.03 + 0.30 * flutes) * (groove - 0.6);

        // Cups: wide hollows with blunt ridges where there are no flutes.
        width += (1 - flutes) * (0.55 * (Math.Sqrt(Math.Pow(Noise(z / 2.6 + 0.3 * wobble, y / 1.7, s + 61), 2) + 0.004) - 0.25)
            + 0.22 * (Math.Sqrt(Math.Pow(Noise(z / 1.0, y / 0.8, s + 63), 2) + 0.004) - 0.25));

        // The passage stays free; at the far end the walls meet.
        var least = 1.62 * Smooth(-1.6, -0.2, h) * Smooth(4.2, 2.6, h) * Smooth(-26, -20, z) + 0.5;
        width = least + (width - least + Math.Sqrt((width - least) * (width - least) + 0.05)) / 2;
        return Math.Min(5.4, width) * Math.Sqrt(Smooth(End, End + 7, z)) * (1 + 0.7 * Smooth(30, 36, z));
    }

    public double X(int side, double z, double y) => _snow.Middle(z) + (side == 1 ? 1 : -1) * Width(side, z, y);

    /// <summary>Out of the wall into the passage.</summary>
    public DVec3 Normal(int side, double z, double y)
    {
        const double e = 0.35;
        double a = (Width(side, z + e, y) - Width(side, z - e, y)) / (2 * e), b = (Width(side, z, y + e) - Width(side, z, y - e)) / (2 * e);
        return new DVec3(side == 1 ? -1 : 1, b, a).Normalized();
    }

    /// <summary>Snow around: a flat bulge along the crevice, on the outside below the terrain.</summary>
    private double Top(double x, double z)
    {
        double middle = _snow.Middle(z), ends = Smooth(39, 32, Math.Abs(z)), a = Math.Abs(x), away = Math.Abs(x - middle);
        var bulge = 0.55 * Math.Exp(-Math.Pow((away - 4.2) / 3.2, 2)) * Smooth(33, 26, z) + 0.14 * Fbm(x / 2.4, z / 2.4, 91, 3) + 0.3 * Noise(x / 6, z / 6, 93) * Smooth(3, 6, away);
        return _ground(x, z) + (0.12 + bulge) * Smooth(14.4, 10.5, a) * ends - 0.45 * Math.Max(Smooth(12.6, 14.6, a), 1 - ends);
    }

    /// <summary>One wall with the snow at its upper edge.</summary>
    public ReliefSheet Sheet(int side)
    {
        const int top = 26, wall = 74;
        var s = side == 1 ? 1 : -1;
        var rows = new List<double>();
        for (var z = 39.0; z > -39; z -= z > 31 ? 0.8 : z > -13 ? 0.23 : z > End ? 0.30 : 0.9) rows.Add(z);
        var edges = rows.ConvertAll(z =>
        {
            double y = _ground(X(side, z, 0), z) + 0.4, x = X(side, z, y);
            for (var r = 0; r < 3; r++)
            {
                y = Top(x + s * 1.1, z) - 1.0;
                x = X(side, z, y);
            }
            return (Z: z, X: x, Y: y, Foot: Math.Min(CreviceSnow.Height(z) - 1.1, y - 0.4));
        });
        return new ReliefSheet(rows.Count, top + wall, (i, j) =>
        {
            var c = edges[i];
            if (j < top)
            {
                // A round lip: snow above, then over the bend into the wall.
                double t = j / (top - 1.0), outside = s * 14.8, inside = c.X + s * 0.02, u = 1 - Math.Pow(1 - t, 1.9), x = outside + (inside - outside) * u;
                double d = Math.Max(0, Math.Abs(x - c.X)), drop = d < 1 ? 1 - Math.Sqrt(1 - (1 - d) * (1 - d)) : 0;
                return new DVec3(x, j == top - 1 ? c.Y + 0.02 : Top(x, c.Z) - drop, c.Z);
            }
            else
            {
                double t = (j - top + 1) / (double)wall, y = c.Y + (c.Foot - c.Y) * (t * 0.8 + 0.2 * t * t);
                var rough = 0.06 * Fbm(c.Z * 1.3, y * 1.1, 71 + side, 3) * Smooth(c.Y, c.Y - 1.2, y);
                return new DVec3(X(side, c.Z, y), y, c.Z) + Normal(side, c.Z, y) * rough;
            }
        }, side == 1);
    }

    /// <summary>The snow from wall to wall, blown up at the edges and trodden smooth in the middle.</summary>
    /// <param name="blocks">x, z and radius of the blocks around which it is piled up.</param>
    public ReliefSheet Floor(IReadOnlyList<DVec3> blocks)
    {
        const int across = 33;
        var rows = new List<double>();
        for (double z = 34; z > End + 0.3; z -= z > -14 ? 0.24 : 0.42) rows.Add(z);
        return new ReliefSheet(rows.Count, across, (i, j) =>
        {
            double z = rows[i], middle = _snow.Middle(z), y = CreviceSnow.Height(z), t = j / (across - 1.0) * 2 - 1;
            var side = t < 0 ? 0 : 1;
            double width = Width(side, z, y + 0.3) + 0.45, x = middle + t * width, a = Math.Abs(x - middle), open = Smooth(27, 32, z), edge = Smooth(0.95, width, a);
            var blown = 0.4 + 0.6 * Smooth(-0.6, 0.6, Noise(z / 3.2, side * 9 + 4));
            var h = edge * edge * (0.95 * blown * (1 - open) - 0.5 * open) + (0.05 + 0.13 * Smooth(0.6, 2, a)) * Fbm(x / 1.1, z / 1.4, 17, 3)
                + 0.05 * Noise(x / 0.9 + z * 0.3, z / 0.45, 23) * Smooth(0.3, 1.2, a);
            foreach (var b in blocks)
            {
                var d = MathX.Hypot(x - b.X, z - b.Y) / b.Z;
                if (d < 2.2) h += 0.30 * b.Z * Smooth(2.2, 0.7, d);
            }
            foreach (var v in _vents)
            {
                var d = MathX.Hypot(x - v.X, z - v.Z);
                if (d < 2.2) h += 0.34 * Math.Exp(-Math.Pow((d - 0.75) / 0.38, 2)) * Smooth(0.9, 1.5, a) - 0.4 * Smooth(0.6, 0.2, d) * Smooth(0.9, 1.5, a);
            }
            return new DVec3(x, y + h - 0.5 * Smooth(32.4, 34, z), z);
        });
    }
}
