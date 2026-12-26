using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>Port of compose: where the rosettes of the choir are.</summary>
public sealed partial class TritonFeldPlan
{
    /// <summary>
    /// Colonies, seen from the anchor "klareis" towards Neptune: metres ahead, to the right, radius, strength, number of large,
    /// middle and small rosettes. Between them the ice stays dark; the reflection of Neptune lies free.
    /// </summary>
    private static readonly (double Ahead, double Right, double Radius, double Strength, int Large, int Middle, int Small)[] Groups =
    [
        (-4, 0.5, 6.5, 1, 0, 4, 40), (13, -9, 5, 1, 1, 5, 24), (31, 15, 9, 1, 2, 9, 46), (54, -21, 13, 1, 3, 12, 64), (82, 30, 17, 0.9, 3, 14, 80), (98, -46, 19, 0.9, 3, 14, 80),
        (9.5, 16, 3, 0.7, 0, 3, 12), (-13, 24, 8, 0.9, 1, 6, 30), (-7, -13, 3.4, 0.6, 0, 3, 11), (62, 62, 17, 0.8, 2, 10, 56), (22, -44, 9, 0.7, 1, 6, 30),
    ];

    /// <summary>The large group below the feet where the story stops: ahead, right, size, depth in m, brightness.</summary>
    private static readonly (double Ahead, double Right, double Size, double Depth, double Brightness)[] Feet =
    [
        (-5.4, 0.4, 5.0, 1.8, 1), (-2.2, -2.9, 6.8, 2.5, 0.95), (-1.2, 3.2, 5.8, 2.3, 0.9), (-6.6, -3.0, 3.0, 1.2, 0.9), (-7.0, 3.2, 2.5, 1.1, 0.8), (-3.4, 5.6, 3.2, 1.6, 0.7),
        (1.4, -0.2, 4.4, 2.9, 0.8), (-10.2, 0.9, 3.4, 1.7, 0.8), (-11.6, -2.8, 4.6, 2.4, 0.8), (-4.4, -6.4, 3.6, 1.9, 0.75),
    ];

    /// <summary>Rosettes: x and z seen from the middle of the choir, size, depth, brightness.</summary>
    public double[][] Spots { get; }
    /// <summary>uKol: x and z of the colonies, radius, strength.</summary>
    public (double X, double Z, double Radius, double Strength)[] Colonies { get; } = new (double, double, double, double)[Groups.Length];
    /// <summary>uClear: no frost in this circle around the group below the feet.</summary>
    public DVec3 Clearing { get; private set; }

    /// <summary>Per colony a few large ones in the middle and many small ones at the edge, and single ones in the dark.</summary>
    private double[][] Compose(DVec3 ahead)
    {
        var random = new IceRng(41);
        var spots = new List<double[]>();
        foreach (var (f, s, size, depth, brightness) in Feet) Put(IceX + ahead.X * f - ahead.Z * s, IceZ + ahead.Z * f + ahead.X * s, size, depth, brightness);
        Clearing = new DVec3(IceX - ahead.X * 5 - ChoirX, IceZ - ahead.Z * 5 - ChoirZ, 17);
        for (var i = 0; i < Groups.Length; i++)
        {
            var c = Groups[i];
            double x = IceX + ahead.X * c.Ahead - ahead.Z * c.Right, z = IceZ + ahead.Z * c.Ahead + ahead.X * c.Right;
            Colonies[i] = (x - ChoirX, z - ChoirZ, c.Radius, c.Strength);
            Ring(x, z, c.Radius, c.Large, 0.35, (4.6, 7), (1.7, 2.6));
            Ring(x, z, c.Radius, c.Middle, 0.75, (1.9, 3.4), (1.2, 2.6));
            Ring(x, z, c.Radius, c.Small, 1.15, (0.45, 1.5), (0.7, 2.4));
        }
        for (var j = 0; j < 46; j++)
        {
            double a = random.Next() * 6.283, q = ChoirRadius * Math.Sqrt(random.Next());
            var size = 0.4 + 1.2 * random.Next() * random.Next();
            var depth = 1 + 1.6 * random.Next();
            Put(ChoirX + Math.Cos(a) * q, ChoirZ + Math.Sin(a) * q, size, depth, 0.25 * random.Next());
        }
        return [.. spots];

        void Put(double x, double z, double size, double depth, double brightness)
        {
            if (MathX.Hypot(x - LakeX, z - LakeZ) < LakeRadius - 5 && MathX.Hypot(x - ChoirX, z - ChoirZ) < ChoirRadius)
                spots.Add([x - ChoirX, z - ChoirZ, size, depth, brightness]);
        }

        void Ring(double cx, double cz, double radius, int count, double spread, (double From, double To) sizes, (double From, double To) depths)
        {
            for (var j = 0; j < count; j++)
            {
                double x = cx + Gauss() * radius * spread, z = cz + Gauss() * radius * spread;
                var size = sizes.From + (sizes.To - sizes.From) * random.Next();
                var depth = depths.From + (depths.To - depths.From) * random.Next();
                Put(x, z, size, depth, 0.35 + 0.65 * random.Next());
            }
        }

        double Gauss() => (random.Next() + random.Next() + random.Next() - 1.5) * 1.15;
    }
}
