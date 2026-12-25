using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>
/// An open centripetal curve through points, walked at even speed, and a tube around it: CatmullRomCurve3 and TubeGeometry of
/// three.js with their points and triangles.
/// </summary>
public sealed class SmoothCurve
{
    /// <summary>Parts by which the length of the way is measured.</summary>
    private const int Parts = 200;

    private readonly DVec3[] _knots;
    private readonly double[] _lengths = new double[Parts + 1];

    public SmoothCurve(DVec3[] knots)
    {
        _knots = knots;
        var last = At(0);
        for (var i = 1; i <= Parts; i++)
        {
            var next = At((double)i / Parts);
            _lengths[i] = _lengths[i - 1] + next.DistanceTo(last);
            last = next;
        }
    }

    public double Length => _lengths[Parts];

    private DVec3 At(double t) => CableLay.Centripetal(_knots, t);

    /// <summary>From a share of the length to the parameter of the curve.</summary>
    private double Parameter(double share)
    {
        var wanted = share * Length;
        int low = 0, high = Parts;
        while (low <= high)
        {
            var middle = low + (high - low) / 2;
            var difference = _lengths[middle] - wanted;
            if (difference < 0) low = middle + 1;
            else if (difference > 0) high = middle - 1;
            else
            {
                high = middle;
                break;
            }
        }
        if (_lengths[high] == wanted) return high / (double)Parts;
        return (high + (wanted - _lengths[high]) / (_lengths[high + 1] - _lengths[high])) / Parts;
    }

    /// <summary>Point after a share 0…1 of the length.</summary>
    public DVec3 Point(double share) => At(Parameter(share));

    private DVec3 Direction(double share)
    {
        const double delta = 0.0001;
        var t = Parameter(share);
        return (At(Math.Min(1, t + delta)) - At(Math.Max(0, t - delta))).Normalized();
    }

    /// <summary>A tube with rings at equal distances.</summary>
    public MeshData Tube(int segments, double radius, int sides)
    {
        var mesh = new MeshData();
        var along = Direction(0);
        var normal = Across(along);
        for (var i = 0; i <= segments; i++)
        {
            var share = (double)i / segments;
            if (i > 0)
            {
                var next = Direction(share);
                var axis = along.Cross(next);
                // Number.EPSILON
                if (axis.Length > 2.220446049250313e-16)
                    normal = normal.RotateAxisAngle(axis.Normalized(), Math.Acos(MathX.Clamp(along.Dot(next), -1, 1)));
                along = next;
            }
            var other = along.Cross(normal);
            var middle = Point(share);
            for (var k = 0; k <= sides; k++)
            {
                var angle = (double)k / sides * Math.PI * 2;
                var outwards = (normal * -Math.Cos(angle) + other * Math.Sin(angle)).Normalized();
                mesh.Add(middle + outwards * radius, outwards, share, (double)k / sides);
                if (i == 0 || k == 0) continue;
                int v = i * (sides + 1) + k, a = v - sides - 2, b = v - 1, c = v, d = v - sides - 1;
                mesh.Indices.AddRange([a, b, d, b, c, d]);
            }
        }
        return mesh;
    }

    /// <summary>First direction across: from the axis along which the curve runs least.</summary>
    private static DVec3 Across(in DVec3 along)
    {
        double x = Math.Abs(along.X), y = Math.Abs(along.Y), z = Math.Abs(along.Z);
        var axis = DVec3.UnitX;
        var least = x;
        if (y <= least)
        {
            least = y;
            axis = DVec3.UnitY;
        }
        if (z <= least) axis = DVec3.UnitZ;
        return along.Cross(along.Cross(axis).Normalized());
    }
}
