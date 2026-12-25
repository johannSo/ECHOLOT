using System.Runtime.CompilerServices;

namespace Echolot.Core.Maths;

/// <summary>
/// Vector in doubles with the exact formulas of three.js' Vector3, so that results can be compared digit by digit.
/// Values are never changed in place: every method returns a new vector.
/// </summary>
public struct DVec3(double x, double y, double z) : IEquatable<DVec3>
{
    public double X = x, Y = y, Z = z;

    public static readonly DVec3 Zero = new(0, 0, 0);
    public static readonly DVec3 One = new(1, 1, 1);
    public static readonly DVec3 UnitX = new(1, 0, 0);
    public static readonly DVec3 UnitY = new(0, 1, 0);
    public static readonly DVec3 UnitZ = new(0, 0, 1);

    public static DVec3 operator +(in DVec3 a, in DVec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static DVec3 operator -(in DVec3 a, in DVec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static DVec3 operator -(in DVec3 a) => new(-a.X, -a.Y, -a.Z);
    public static DVec3 operator *(in DVec3 a, double s) => new(a.X * s, a.Y * s, a.Z * s);
    public static DVec3 operator *(double s, in DVec3 a) => new(a.X * s, a.Y * s, a.Z * s);
    /// <summary>Component by component, like three's multiply().</summary>
    public static DVec3 operator *(in DVec3 a, in DVec3 b) => new(a.X * b.X, a.Y * b.Y, a.Z * b.Z);
    /// <summary>Multiplies by the reciprocal, like three's divideScalar().</summary>
    public static DVec3 operator /(in DVec3 a, double s) => a * (1 / s);

    /// <summary>this + v·s</summary>
    public readonly DVec3 AddScaled(in DVec3 v, double s) => new(X + v.X * s, Y + v.Y * s, Z + v.Z * s);

    public readonly double Dot(in DVec3 b) => X * b.X + Y * b.Y + Z * b.Z;

    public readonly DVec3 Cross(in DVec3 b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);

    public readonly double LengthSq => X * X + Y * Y + Z * Z;
    public readonly double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

    /// <summary>Unit vector; the zero vector stays zero.</summary>
    public readonly DVec3 Normalized()
    {
        var length = Length;
        return this / (length == 0 || double.IsNaN(length) ? 1 : length);
    }

    public readonly DVec3 WithLength(double length) => Normalized() * length;

    public readonly DVec3 ClampLength(double min, double max)
    {
        var length = Length;
        return this / (length == 0 || double.IsNaN(length) ? 1 : length) * MathX.Clamp(length, min, max);
    }

    public readonly double DistanceToSq(in DVec3 b)
    {
        double dx = X - b.X, dy = Y - b.Y, dz = Z - b.Z;
        return dx * dx + dy * dy + dz * dz;
    }

    public readonly double DistanceTo(in DVec3 b) => Math.Sqrt(DistanceToSq(b));

    public readonly DVec3 Lerp(in DVec3 b, double t) => new(X + (b.X - X) * t, Y + (b.Y - Y) * t, Z + (b.Z - Z) * t);

    public readonly double AngleTo(in DVec3 b)
    {
        var denominator = Math.Sqrt(LengthSq * b.LengthSq);
        return denominator == 0 ? Math.PI / 2 : Math.Acos(MathX.Clamp(Dot(b) / denominator, -1, 1));
    }

    public readonly DVec3 ProjectOnVector(in DVec3 v)
    {
        var denominator = v.LengthSq;
        return denominator == 0 ? Zero : v * (v.Dot(this) / denominator);
    }

    public readonly DVec3 ProjectOnPlane(in DVec3 normal) => this - ProjectOnVector(normal);

    public readonly DVec3 Reflect(in DVec3 normal) => this - normal * (2 * Dot(normal));

    /// <summary>Rotates by a unit quaternion.</summary>
    public readonly DVec3 Rotate(in DQuat q)
    {
        var tx = 2 * (q.Y * Z - q.Z * Y);
        var ty = 2 * (q.Z * X - q.X * Z);
        var tz = 2 * (q.X * Y - q.Y * X);
        return new DVec3(
            X + q.W * tx + q.Y * tz - q.Z * ty,
            Y + q.W * ty + q.Z * tx - q.X * tz,
            Z + q.W * tz + q.X * ty - q.Y * tx);
    }

    public readonly DVec3 RotateAxisAngle(in DVec3 axis, double angle) => Rotate(DQuat.FromAxisAngle(axis, angle));

    public readonly DVec3 Min(in DVec3 b) => new(Math.Min(X, b.X), Math.Min(Y, b.Y), Math.Min(Z, b.Z));
    public readonly DVec3 Max(in DVec3 b) => new(Math.Max(X, b.X), Math.Max(Y, b.Y), Math.Max(Z, b.Z));

    /// <summary>Component by index: 0 = X, 1 = Y, 2 = Z.</summary>
    public double this[int i]
    {
        readonly get => i switch { 0 => X, 1 => Y, 2 => Z, _ => throw new ArgumentOutOfRangeException(nameof(i)) };
        set
        {
            switch (i)
            {
                case 0: X = value; break;
                case 1: Y = value; break;
                case 2: Z = value; break;
                default: throw new ArgumentOutOfRangeException(nameof(i));
            }
        }
    }

    public readonly bool IsFinite => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Z);

    public readonly bool Equals(DVec3 other) => X == other.X && Y == other.Y && Z == other.Z;
    public override readonly bool Equals(object? obj) => obj is DVec3 v && Equals(v);
    public override readonly int GetHashCode() => HashCode.Combine(X, Y, Z);
    public static bool operator ==(in DVec3 a, in DVec3 b) => a.Equals(b);
    public static bool operator !=(in DVec3 a, in DVec3 b) => !a.Equals(b);
    public override readonly string ToString() => $"({X}, {Y}, {Z})";
}
