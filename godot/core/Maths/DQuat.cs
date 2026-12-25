namespace Echolot.Core.Maths;

/// <summary>Order of Euler angles, named as in three.js.</summary>
public enum EulerOrder { XYZ, YXZ, ZXY, ZYX, YZX, XZY }

/// <summary>Quaternion in doubles with the exact formulas of three.js. Methods return new values.</summary>
public struct DQuat(double x, double y, double z, double w) : IEquatable<DQuat>
{
    public double X = x, Y = y, Z = z, W = w;

    public static readonly DQuat Identity = new(0, 0, 0, 1);

    /// <summary>a·b: rotates by b first, then by a. three's q.multiply(b) is q * b, q.premultiply(a) is a * q.</summary>
    public static DQuat operator *(in DQuat a, in DQuat b) => new(
        a.X * b.W + a.W * b.X + a.Y * b.Z - a.Z * b.Y,
        a.Y * b.W + a.W * b.Y + a.Z * b.X - a.X * b.Z,
        a.Z * b.W + a.W * b.Z + a.X * b.Y - a.Y * b.X,
        a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);

    public static DQuat FromAxisAngle(in DVec3 axis, double angle)
    {
        var half = angle / 2;
        var s = Math.Sin(half);
        return new DQuat(axis.X * s, axis.Y * s, axis.Z * s, Math.Cos(half));
    }

    /// <summary>Shortest rotation between two unit vectors.</summary>
    public static DQuat FromUnitVectors(in DVec3 from, in DVec3 to)
    {
        var r = from.Dot(to) + 1;
        if (r >= 1e-8)
        {
            var c = from.Cross(to);
            return new DQuat(c.X, c.Y, c.Z, r).Normalized();
        }
        return Math.Abs(from.X) > Math.Abs(from.Z)
            ? new DQuat(-from.Y, from.X, 0, 0).Normalized()
            : new DQuat(0, -from.Z, from.Y, 0).Normalized();
    }

    /// <summary>From the three columns of a pure rotation matrix.</summary>
    public static DQuat FromBasis(in DVec3 x, in DVec3 y, in DVec3 z)
    {
        double m11 = x.X, m12 = y.X, m13 = z.X, m21 = x.Y, m22 = y.Y, m23 = z.Y, m31 = x.Z, m32 = y.Z, m33 = z.Z;
        var trace = m11 + m22 + m33;
        if (trace > 0)
        {
            var s = 0.5 / Math.Sqrt(trace + 1.0);
            return new DQuat((m32 - m23) * s, (m13 - m31) * s, (m21 - m12) * s, 0.25 / s);
        }
        if (m11 > m22 && m11 > m33)
        {
            var s = 2.0 * Math.Sqrt(1.0 + m11 - m22 - m33);
            return new DQuat(0.25 * s, (m12 + m21) / s, (m13 + m31) / s, (m32 - m23) / s);
        }
        if (m22 > m33)
        {
            var s = 2.0 * Math.Sqrt(1.0 + m22 - m11 - m33);
            return new DQuat((m12 + m21) / s, 0.25 * s, (m23 + m32) / s, (m13 - m31) / s);
        }
        else
        {
            var s = 2.0 * Math.Sqrt(1.0 + m33 - m11 - m22);
            return new DQuat((m13 + m31) / s, (m23 + m32) / s, 0.25 * s, (m21 - m12) / s);
        }
    }

    public static DQuat FromEuler(double x, double y, double z, EulerOrder order = EulerOrder.XYZ)
    {
        double c1 = Math.Cos(x / 2), c2 = Math.Cos(y / 2), c3 = Math.Cos(z / 2);
        double s1 = Math.Sin(x / 2), s2 = Math.Sin(y / 2), s3 = Math.Sin(z / 2);
        // The orders differ only in the sign of the second product of each component.
        var (sx, sy, sz, sw) = order switch
        {
            EulerOrder.XYZ => (1, -1, 1, -1),
            EulerOrder.YXZ => (1, -1, -1, 1),
            EulerOrder.ZXY => (-1, 1, 1, -1),
            EulerOrder.ZYX => (-1, 1, -1, 1),
            EulerOrder.YZX => (1, 1, -1, -1),
            _ => (-1, -1, 1, 1),
        };
        return new DQuat(
            s1 * c2 * c3 + sx * (c1 * s2 * s3),
            c1 * s2 * c3 + sy * (s1 * c2 * s3),
            c1 * c2 * s3 + sz * (s1 * s2 * c3),
            c1 * c2 * c3 + sw * (s1 * s2 * s3));
    }

    public readonly double Dot(in DQuat b) => X * b.X + Y * b.Y + Z * b.Z + W * b.W;
    public readonly double Length => Math.Sqrt(X * X + Y * Y + Z * Z + W * W);

    public readonly DQuat Normalized()
    {
        var l = Length;
        if (l == 0) return Identity;
        l = 1 / l;
        return new DQuat(X * l, Y * l, Z * l, W * l);
    }

    /// <summary>Inverse of a unit quaternion.</summary>
    public readonly DQuat Inverse() => new(-X, -Y, -Z, W);

    public readonly double AngleTo(in DQuat b) => 2 * Math.Acos(Math.Abs(MathX.Clamp(Dot(b), -1, 1)));

    public readonly DQuat Slerp(in DQuat to, double t)
    {
        double x = to.X, y = to.Y, z = to.Z, w = to.W;
        var dot = Dot(to);
        if (dot < 0)
        {
            x = -x;
            y = -y;
            z = -z;
            w = -w;
            dot = -dot;
        }
        var s = 1 - t;
        if (dot >= 0.9995) return new DQuat(X * s + x * t, Y * s + y * t, Z * s + z * t, W * s + w * t).Normalized();
        var theta = Math.Acos(dot);
        var sin = Math.Sin(theta);
        s = Math.Sin(s * theta) / sin;
        t = Math.Sin(t * theta) / sin;
        return new DQuat(X * s + x * t, Y * s + y * t, Z * s + z * t, W * s + w * t);
    }

    public readonly DQuat RotateTowards(in DQuat to, double step)
    {
        var angle = AngleTo(to);
        return angle == 0 ? this : Slerp(to, Math.Min(1, step / angle));
    }

    /// <summary>Columns of the rotation matrix, as in three's Matrix4.makeRotationFromQuaternion.</summary>
    public readonly (DVec3 X, DVec3 Y, DVec3 Z) ToBasis()
    {
        double x2 = X + X, y2 = Y + Y, z2 = Z + Z;
        double xx = X * x2, xy = X * y2, xz = X * z2, yy = Y * y2, yz = Y * z2, zz = Z * z2, wx = W * x2, wy = W * y2, wz = W * z2;
        return (new DVec3(1 - (yy + zz), xy + wz, xz - wy), new DVec3(xy - wz, 1 - (xx + zz), yz + wx), new DVec3(xz + wy, yz - wx, 1 - (xx + yy)));
    }

    public readonly bool Equals(DQuat other) => X == other.X && Y == other.Y && Z == other.Z && W == other.W;
    public override readonly bool Equals(object? obj) => obj is DQuat q && Equals(q);
    public override readonly int GetHashCode() => HashCode.Combine(X, Y, Z, W);
    public static bool operator ==(in DQuat a, in DQuat b) => a.Equals(b);
    public static bool operator !=(in DQuat a, in DQuat b) => !a.Equals(b);
    public override readonly string ToString() => $"({X}, {Y}, {Z}, {W})";
}
