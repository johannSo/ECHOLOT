using Echolot.Core.Maths;
using Echolot.Core.World.Sites;

namespace Echolot.Core.Crew;

/// <summary>Folding seats of the cabin, built of boxes (fit() in src/crew/cabincrew.ts). Origin = eye of whoever sits there.</summary>
public static class FoldingSeat
{
    /// <summary>Cushion, back and belts. The cushion lies 0.78 m below the eye, as for the pilot.</summary>
    public static MeshData Cloth()
    {
        var m = new MeshData();
        Box(m, new(0.42, 0.07, 0.4), new(0, -0.835, -0.12), 0.03, 0.04);
        Box(m, new(0.4, 0.52, 0.07), new(0, -0.48, 0.17), 0.03, -0.1);
        foreach (var x in (double[])[-0.11, 0.11]) Box(m, new(0.045, 0.46, 0.012), new(x, -0.44, 0.128), 0, -0.1);
        return m;
    }

    /// <summary>Frame.</summary>
    public static MeshData Steel()
    {
        var m = new MeshData();
        Box(m, new(0.44, 0.022, 0.42), new(0, -0.878, -0.12));
        foreach (var x in (double[])[-0.2, 0.2])
        {
            Box(m, new(0.03, 0.72, 0.03), new(x, -0.62, 0.215), 0, -0.1);
            Box(m, new(0.03, 0.035, 0.36), new(x, -0.9, 0));
            Box(m, new(0.026, 0.46, 0.026), new(x, -1.1, -0.02), 0, 0.62);
        }
        return m;
    }

    /// <summary>A box, turned around x and then moved. With rounded edges it is RoundedBoxGeometry(…, 3, radius) of three.js.</summary>
    private static void Box(MeshData mesh, in DVec3 size, in DVec3 at, double radius = 0, double turn = 0)
    {
        var steps = radius > 0 ? 7 : 1;
        var half = size * 0.5 - new DVec3(radius, radius, radius);
        double cos = Math.Cos(turn), sin = Math.Sin(turn);
        for (var face = 0; face < 6; face++)
        {
            var out1 = face % 2 == 0 ? 1.0 : -1.0;
            var first = mesh.Points;
            for (var j = 0; j <= steps; j++)
            {
                for (var i = 0; i <= steps; i++)
                {
                    // On the unit box: a and b run over the face so that a × b points outwards.
                    double a = (double)i / steps - 0.5, b = (double)j / steps - 0.5;
                    var unit = (face / 2) switch { 0 => new DVec3(0.5 * out1, a * out1, b), 1 => new DVec3(b, 0.5 * out1, a * out1), _ => new DVec3(a * out1, b, 0.5 * out1) };
                    var n = (face / 2) switch { 0 => new DVec3(out1, 0, 0), 1 => new DVec3(0, out1, 0), _ => new DVec3(0, 0, out1) };
                    if (radius > 0)
                    {
                        var part = 0.5 / steps;
                        n = new DVec3(unit.X - Math.Sign(unit.X) * part, unit.Y - Math.Sign(unit.Y) * part, unit.Z - Math.Sign(unit.Z) * part).Normalized();
                    }
                    var p = new DVec3(half.X * Side(unit.X), half.Y * Side(unit.Y), half.Z * Side(unit.Z)) + n * radius;
                    if (radius == 0) p = new DVec3(unit.X * size.X, unit.Y * size.Y, unit.Z * size.Z);
                    mesh.Add(Turn(p) + at, Turn(n), a + 0.5, b + 0.5);
                }
            }
            for (var j = 0; j < steps; j++)
            {
                for (var i = 0; i < steps; i++)
                {
                    int p = first + j * (steps + 1) + i, q = p + steps + 1;
                    mesh.Indices.AddRange([p, p + 1, q + 1, p, q + 1, q]);
                }
            }
        }

        DVec3 Turn(in DVec3 v) => new(v.X, v.Y * cos - v.Z * sin, v.Y * sin + v.Z * cos);
        static double Side(double x) => Math.Sign(x);
    }
}
