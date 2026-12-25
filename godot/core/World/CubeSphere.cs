using Echolot.Core.Maths;

namespace Echolot.Core.World;

/// <summary>Port of the cube sphere in src/world/height.ts. u × v × n is right-handed, pointing outwards.</summary>
public static class CubeSphere
{
    /// <summary>u axis of each face: T = normalize(FaceU − up·(up·FaceU)) is a smooth field of tangents for normals and detail textures.</summary>
    public static readonly DVec3[] FaceU = [new(0, 0, -1), new(0, 0, 1), new(1, 0, 0), new(1, 0, 0), new(1, 0, 0), new(-1, 0, 0)];

    /// <summary>Face and angular parameters u, v in −1…1 to a unit vector.</summary>
    public static DVec3 Dir(int face, double u, double v)
    {
        double a = Math.Tan(u * Math.PI / 4), b = Math.Tan(v * Math.PI / 4);
        var (x, y, z) = face switch
        {
            0 => (1.0, b, -a),
            1 => (-1.0, b, a),
            2 => (a, 1.0, -b),
            3 => (a, -1.0, b),
            4 => (a, b, 1.0),
            _ => (-a, b, -1.0),
        };
        var l = 1 / Math.Sqrt(x * x + y * y + z * z);
        return new DVec3(x * l, y * l, z * l);
    }

    public static (int Face, double U, double V) FromDir(in DVec3 d)
    {
        double ax = Math.Abs(d.X), ay = Math.Abs(d.Y), az = Math.Abs(d.Z);
        static double T(double q) => Math.Atan(q) * 4 / Math.PI;
        if (ax >= ay && ax >= az) return d.X > 0 ? (0, T(-d.Z / ax), T(d.Y / ax)) : (1, T(d.Z / ax), T(d.Y / ax));
        if (ay >= az) return d.Y > 0 ? (2, T(d.X / ay), T(-d.Z / ay)) : (3, T(d.X / ay), T(d.Z / ay));
        return d.Z > 0 ? (4, T(d.X / az), T(d.Y / az)) : (5, T(-d.X / az), T(d.Y / az));
    }

    /// <summary>Tangent and bitangent at a point of a face.</summary>
    public static (DVec3 T, DVec3 B) Tangents(int face, in DVec3 up)
    {
        var a = FaceU[face];
        var c = up.X * a.X + up.Y * a.Y + up.Z * a.Z;
        var t = new DVec3(a.X - up.X * c, a.Y - up.Y * c, a.Z - up.Z * c);
        var m = 1 / t.Length;
        t *= m;
        return (t, up.Cross(t));
    }
}
