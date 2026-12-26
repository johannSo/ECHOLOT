using Echolot.Core.Maths;
using static Echolot.Core.World.Sites.IceNoise;

namespace Echolot.Core.World.Sites;

/// <summary>The two walls of broken ice on Verona Rupes.</summary>
public sealed partial class VeronaPlan
{
    /// <summary>A column of the broken edge.</summary>
    /// <param name="Q">Along the edge.</param>
    /// <param name="U">Length along the line of the break.</param>
    /// <param name="NormalW">Direction outwards, share towards the valley.</param>
    /// <param name="NormalQ">Share along the edge.</param>
    /// <param name="Line">Mean place of the break.</param>
    private readonly record struct EdgeColumn(double Q, double U, double NormalW, double NormalQ, double Line)
    {
        /// <summary>0…1: runs out into the terrain at both ends.</summary>
        public double Fade { get; init; }
        /// <summary>Slope of the ledge towards the edge.</summary>
        public double Slope { get; init; }
        /// <summary>Radius of the rounded upper edge.</summary>
        public double Round { get; init; }
        /// <summary>Height of the wall.</summary>
        public double Height { get; init; }
        /// <summary>The upper edge itself.</summary>
        public double LipW { get; init; }
        public double LipQ { get; init; }
    }

    /// <summary>A column of the wall behind the ledge.</summary>
    /// <param name="Q">Along it.</param>
    /// <param name="Foot">Height of the ground there.</param>
    /// <param name="Height">Of the wall.</param>
    /// <param name="W">Where it stands.</param>
    /// <param name="Slope">Height of the slope of rubble.</param>
    /// <param name="Fade">0…1: runs out at both ends.</param>
    private readonly record struct BackColumn(double Q, double Foot, double Height, double W, double Slope, double Fade);

    private EdgeColumn[] _edge = [];
    private BackColumn[] _behind = [];

    /// <summary>Rows or columns with a growing step: up to so far, with this step at the end.</summary>
    private static List<double> Steps(double from, ReadOnlySpan<(double To, double Step)> parts)
    {
        var rows = new List<double> { from };
        double x = from, step = parts[0].Step;
        foreach (var (to, wanted) in parts)
        {
            double first = step, start = x;
            while (x < to - wanted * 0.4)
            {
                step = first + (wanted - first) * Math.Min(1, (x - start) / Math.Max(1e-6, to - start));
                x += step;
                rows.Add(x);
            }
        }
        return rows;
    }

    /// <summary>Relief of a broken wall in m outwards: large pillars, blocks in three sizes, ledges, upright joints, roughness.</summary>
    private static double Relief(double q, double y, double s, double strength)
    {
        double u = q + 1.1 * Noise(q / 9, y / 14, s) + 0.4 * Noise(q / 2.6, y / 3.6, s + 3), v = y + 1.2 * Noise(q / 7, y / 9, s + 9);
        var layer = y + 0.05 * q + 2.2 * Noise(q / 24, y / 40, s + 5);
        var ledges = Sharp(Noise(layer / 5.6, 3.7, s)) * 0.6 + Sharp(Noise(layer / 2.1, 8.1, s)) * 0.28;
        double where = Smooth(-0.3, 0.4, Noise(q / 15, y / 21, s + 21)), joint = Math.Abs(Noise(u / 8, y / 70, s + 33)), rough = Smooth(-0.5, 0.5, Noise(q / 11, y / 9, s + 41));
        var seed = (int)s;
        return strength * (2.3 * Blocks(u / 9, v / 21, 101 + seed, 0.09) + (0.6 + 0.8 * rough) * Blocks(u / 3.3, v / 6.4, 131 + seed, 0.13, 0.5)
            + (0.16 + 0.34 * rough) * Blocks(u / 1.35, v / 2.1, 171 + seed, 0.22, 0.5) + 1.1 * where * ledges - 2.0 * Math.Exp(-Math.Pow(joint / 0.045, 2))
            + 0.32 * Fbm(q / 3.6, y / 3.6, s + 51, 3));

        static double Sharp(double x) => x / Math.Sqrt(x * x + 0.05);
    }

    private static double Aside(double q) => 11 * Smooth(98, 124, Math.Abs(q));

    /// <summary>
    /// The line of the break: the dusty ledge runs out in spurs with niches between them. The middle, where the story leads,
    /// ends in a niche: so one sees the flanks on the left and right.
    /// </summary>
    private static double BreakLine(double q)
    {
        return Math.Max(65.2, 66.8 + 1.7 * Noise(q / 6.5, 4.1) + Spur(-17, 9, 13) + Spur(19, 8.5, 11) + Spur(-44, 10, 9) + Spur(41, 9, 14) + Spur(70, 12, 9)
            + Spur(-74, 13, 12) + Spur(98, 9, 8) + Spur(-101, 9, 9)) - Aside(q);

        double Spur(double middle, double width, double length) => length * Smooth(width * 1.5, width * 0.45, Math.Abs(q - middle + 1.5 * Noise(q / 5, middle)));
    }

    private void MeasureEdge()
    {
        // Columns in even steps along the line of the break, coarser towards the ends
        var columns = new List<EdgeColumn>();
        double length = 0;
        for (var q = -126.0; q < 126;)
        {
            var bend = Math.Max(-2, Math.Min(2, (BreakLine(q + 2) - BreakLine(q - 2)) / 4));
            var l = Math.Sqrt(1 + bend * bend);
            var c = new EdgeColumn(q, length, 1 / l, -bend / l, BreakLine(q))
            {
                Fade = Smooth(100, 122, Math.Abs(q)), Slope = Math.Max(-0.7, Math.Min(0.05, (Terrain(60, q) - Terrain(56, q)) / 4)),
                Round = 0.3 + 0.7 * Math.Pow(0.5 + 0.5 * Noise(q / 3, 9.2), 1.5),
            };
            var (w1, q1) = Rand(c, 0);
            columns.Add(c with { LipW = w1, LipQ = q1, Height = TopGround(w1, q, c.Slope) - Terrain(w1 + 10, q) + 16 });

            var m = (BreakLine(q + 0.2) - BreakLine(q - 0.2)) / 0.4;
            var step = 0.40 + 0.75 * Smooth(26, 50, Math.Abs(q)) + 1.3 * Smooth(55, 100, Math.Abs(q));
            q += step / Math.Sqrt(1 + m * m);
            length += step;
        }
        _edge = [.. columns];
    }

    /// <summary>Point of the wall in a depth h below the edge. The terrain itself falls by 72 m over 4 m here, and the wall has to stay in front of it.</summary>
    private static (double W, double Q) Rand(in EdgeColumn c, double h)
    {
        var d = Relief(c.U, -h, 0, 0.42 + 0.23 * Smooth(0, 5, h)) + 0.075 * h;
        return (Math.Max(Edge + 1.5 + 0.045 * h + 0.2 * Math.Max(0, h - 70) - Aside(c.Q), c.Line + c.NormalW * d), c.Q + c.NormalQ * d);
    }

    private double TopGround(double w, double q, double slope) =>
        Terrain(Math.Min(w, 60), q) + slope * Math.Max(0, Math.Min(w, 68) - 60) - 0.13 * Math.Max(0, w - 65);

    /// <summary>
    /// The top: bumps of ice; towards the edge it breaks off in uneven steps, dust lies on their treads and their fronts are bare.
    /// d = distance to the edge.
    /// </summary>
    private double TopHeight(double w, double q, double d, in EdgeColumn c)
    {
        double begins = Smooth(47 + 0.2, 47 + 2.4, w), free = Smooth(1.6, 4.5, Math.Abs(q)), ahead = Smooth(62.2, 63.6, w);
        var bumps = Math.Max(0, 0.7 * Blocks(q / 3.1 + 0.3 * Noise(q, w), w / 2.2, 211, 0.14, 0.2) + 0.9 * Noise(q / 6, w / 5, 61) - 0.2) * Smooth(14, 3, d) * free * begins;
        var e = d + 1.4 * Noise(q / 4.2, w / 6, 77) + 0.7 * Blocks(q / 1.9, w / 1.7, 78, 0.2, 0);
        var steps = 0.6 * (Smooth(4.3, 4.0, e) + Smooth(2.6, 2.35, e) + 1.3 * Smooth(1.2, 0.95, e)) * ahead
            * (0.25 + 0.75 * Smooth(-0.35, 0.3, Noise(q / 11, w / 11, 81))) * (0.35 + 0.65 * free);
        var blocks = (0.55 * Blocks(q / 2.1, w / 1.7, 223, 0.14, 0.4) + 0.16 * Blocks(q / 0.85, w / 0.8, 227, 0.3, 0.4))
            * Math.Max(Smooth(4.6, 1.6, d), 0.75 * Smooth(66, 70, w)) * ahead * (0.25 + 0.75 * free);
        return TopGround(w, q, c.Slope) - 0.4 + 0.5 * begins + 0.05 * Fbm(q / 2, w / 2, 71, 3) * begins + bumps - steps + blocks - 5 * c.Fade;
    }

    private ReliefSheet BrokenEdge()
    {
        const int top = 36;
        var depths = Steps(0.08, [(1.4, 0.2), (18, 0.44), (44, 1.05), (160, 4)]);
        return new ReliefSheet(_edge.Length, top + depths.Count, (i, j) =>
        {
            ref readonly var c = ref _edge[i];
            double w, q, y, lipW = c.LipW - c.Round * c.NormalW, lipQ = c.LipQ - c.Round * c.NormalQ;
            if (j < top)
            {
                var t = 1 - Math.Pow(1 - j / (top - 1.0), 1.3);
                w = MathX.Lerp(47, lipW, t);
                q = MathX.Lerp(c.Q, lipQ, t * t);
                y = TopHeight(w, q, (lipW - w) * MathX.Lerp(1, c.NormalW, t) + c.Round, c);
            }
            else
            {
                var h = Math.Pow(depths[j - top] / depths[^1], 1 + 0.25 * Smooth(50, 90, c.Height)) * Math.Max(c.Height, 40);
                double k = Math.Min(1, h / c.Round), back = c.Round * (1 - Math.Sqrt(1 - (1 - k) * (1 - k)));
                y = TopHeight(lipW, lipQ, c.Round, c) - h;
                (w, q) = Rand(c, h);
                w -= back * c.NormalW;
                q -= back * c.NormalQ;
            }
            var (x, z) = At(w, q);
            return new DVec3(x, y, z);
        }, true).Settle(2, 0.78, 0.93, 0.45).Shade([2, 5, 13], 1.6);
    }

    /// <summary>Slopes of rubble, above them a jointed wall up to the terrain behind the ledge.</summary>
    private ReliefSheet WallBehind()
    {
        const int top = 9;
        var half = Steps(0, [(70, 0.66), (166, 1.9)]);
        double[] places = [.. half.Skip(1).Reverse().Select(x => -x), .. half];
        var heights = Steps(0, [(16, 0.6), (60, 0.72), (100, 1.1)]);
        _behind = [.. places.Select(Column)];
        return new ReliefSheet(places.Length, top + heights.Count, (i, j) =>
        {
            ref readonly var c = ref _behind[i];
            double w, y;
            if (j < top)
            {
                var t = 1 - (double)j / top;
                w = MathX.Lerp(Wall(c, c.Height), -95, Math.Pow(t, 1.4));
                y = c.Foot + c.Height + 0.4 - 1.6 * Math.Pow(t, 0.7) + 0.35 * Fbm(c.Q / 5, w / 5, 91, 3);
                if (j == 0) y -= 3;
            }
            else
            {
                var h = c.Height * Math.Pow(1 - (j - top) / (heights.Count - 1.0), 1.12) - 1.1;
                double k = Math.Min(1, (c.Height - h) / 2.2), a = Wall(c, h) - 2.2 * (1 - Math.Sqrt(1 - (1 - k) * (1 - k))), above = Math.Max(-1.1, h);
                var slope = c.W + (c.Slope - above) * 1.6 + 5.5 * Math.Exp(-Math.Max(0, above) / 2.4) + 0.55 * Fbm(c.Q / 3.4, h / 2.2, 95, 4)
                    + 0.25 * Blocks(c.Q / 1.7, h / 1.1, 97, 0.3, 0.1);
                var d = a - slope;
                w = slope + 0.5 * (d + Math.Sqrt(d * d + 0.9));
                y = c.Foot + h;
            }
            var (x, z) = At(w, c.Q);
            return new DVec3(x, y - 2 * c.Fade, z);
        }, true).Settle(3, 0.70, 0.85, 0.45).Shade([2, 5, 12], 1.6);

        BackColumn Column(double q)
        {
            double foot = Terrain(-38, q), above = Terrain(-86, q) + 0.5, fade = Smooth(132, 162, Math.Abs(q)), u = q + 5 * Noise(q / 30, 2.2);
            var cone = Math.Max(0, 1 - Math.Abs((u / 27 % 1 + 1) % 1 - 0.5) * 2);
            return new BackColumn(q, foot, Math.Max(18, above - foot), -57.5 + 3.4 * Noise(q / 19, 5.5) + 1.8 * Noise(q / 8, 6.6) - 0.0006 * q * q - 13 * fade,
                4.5 + 9.5 * Math.Pow(cone, 1.3) * (0.65 + 0.35 * Noise(q / 40, 3.3)) + 2.5 * Noise(q / 6, 8.8), fade);
        }

        static double Wall(in BackColumn c, double h)
        {
            var t = 1 - (1 - Math.Min(1, Math.Max(0, h) / 100));
            return c.W - 0.13 * h - 4 * t * t + Relief(c.Q, h + 40, 7, 1.15) * Smooth(-2, 6, h - c.Slope * 0.6) * (1 - 0.75 * Smooth(0.05, 0.8, c.Fade));
        }
    }

    /// <summary>Where the edge is at q.</summary>
    public double Lip(double q)
    {
        var k = 0;
        while (k < _edge.Length - 1 && _edge[k].LipQ < q) k++;
        return _edge[k].LipW;
    }
}
