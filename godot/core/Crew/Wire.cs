using System.Buffers.Binary;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Crew;

/// <summary>
/// Port of src/crew/wire.ts: binary formats of the packets (CREW.md 3.4), smallest byte first, then Base64. Decoding returns null as
/// soon as something does not fit the format, the tables or into finite numbers; <see cref="Check"/> checks the limits of the world.
/// This file: bytes and directions. Wire.Packets.cs: figure, ship, machine, fights. Wire.Cards.cs: state card.
/// </summary>
public static partial class Wire
{
    /// <summary>Largest object of a player in bytes of JSON (CAP).</summary>
    public const int Cap = 3900;
    /// <summary>Largest state card in bytes.</summary>
    public const int CardBytes = 600;
    internal const int FigureBytes = 66, ShipBytes = 80, MachineBytes = 48, StormBytes = 20, IceBytes = 14, PieceBytes = 28;

    // ---------- Base64 ----------

    /// <summary>Between min and max bytes, otherwise null.</summary>
    internal static byte[]? Unpack(string? text, int min, int max)
    {
        if (text is null || text.Length > (max + 2) / 3 * 4 || text.Length % 4 != 0) return null;
        var filled = text.Length;
        while (filled > 0 && text.Length - filled < 2 && text[filled - 1] == '=') filled--;
        var bytes = new byte[filled * 3 / 4];
        if (bytes.Length < min || bytes.Length > max) return null;
        int n = 0, bits = 0, collected = 0;
        for (var i = 0; i < filled; i++)
        {
            var value = text[i] switch
            {
                >= 'A' and <= 'Z' => text[i] - 'A',
                >= 'a' and <= 'z' => text[i] - 'a' + 26,
                >= '0' and <= '9' => text[i] - '0' + 52,
                '+' => 62,
                '/' => 63,
                _ => -1,
            };
            if (value < 0) return null;
            collected = (collected << 6) | value;
            bits += 6;
            if (bits < 8) continue;
            bits -= 8;
            bytes[n++] = (byte)(collected >> bits);
            collected &= (1 << bits) - 1;
        }
        return bytes;
    }

    private static byte[]? Unpack(string? text, int size) => Unpack(text, size, size);

    // ---------- Directions ----------

    /// <summary>Unit vector as an octahedron: two numbers −1…1.</summary>
    internal static (double X, double Y) Fold(in DVec3 v)
    {
        var l = Math.Abs(v.X) + Math.Abs(v.Y) + Math.Abs(v.Z);
        if (!(l > 1e-9)) return (0, 0);
        double x = v.X / l, y = v.Y / l;
        return v.Z >= 0 ? (x, y) : ((1 - Math.Abs(y)) * (x < 0 ? -1 : 1), (1 - Math.Abs(x)) * (y < 0 ? -1 : 1));
    }

    internal static DVec3 Unfold(double x, double y)
    {
        var z = 1 - Math.Abs(x) - Math.Abs(y);
        if (z >= 0) return new DVec3(x, y, z).Normalized();
        var foldedX = (1 - Math.Abs(y)) * (x < 0 ? -1 : 1);
        // As in the browser version: the second one is folded with the first as it was.
        return new DVec3(foldedX, (1 - Math.Abs(x)) * (y < 0 ? -1 : 1), z).Normalized();
    }

    /// <summary>Within limits; what is no number becomes the lower one.</summary>
    private static double Limit(double x, double min, double max) => x > min ? x < max ? x : max : min;

    private static double Millis(double seconds) => Limit(MathX.Round(seconds * 1000), 0, uint.MaxValue);

    private static bool Finite(in DVec3 v) => double.IsFinite(v.X) && double.IsFinite(v.Y) && double.IsFinite(v.Z);

    private static string? BodyAt(int index) => index < Bodies.All.Count ? Bodies.All[index].Id : null;

    private static int BodyIndex(string id)
    {
        for (var i = 0; i < Bodies.All.Count; i++) if (Bodies.All[i].Id == id) return i;
        throw new ArgumentException("Körper unbekannt: " + id);
    }

    private static int IndexIn<T>(IReadOnlyList<T> table, T entry)
    {
        for (var i = 0; i < table.Count; i++) if (EqualityComparer<T>.Default.Equals(table[i], entry)) return i;
        return -1;
    }

    private static T? At<T>(IReadOnlyList<T> table, int index) where T : class => index < table.Count ? table[index] : null;

    /// <summary>Writes one after the other. Every number is rounded and kept within its size.</summary>
    private ref struct Writer(Span<byte> bytes)
    {
        private readonly Span<byte> _bytes = bytes;
        public int Length { get; private set; }

        private Span<byte> Next(int n)
        {
            var part = _bytes.Slice(Length, n);
            Length += n;
            return part;
        }

        public void U8(double x) => Next(1)[0] = (byte)Limit(MathX.Round(x), 0, 255);
        public void U16(double x) => BinaryPrimitives.WriteUInt16LittleEndian(Next(2), (ushort)Limit(MathX.Round(x), 0, 65535));
        public void U32(double x) => BinaryPrimitives.WriteUInt32LittleEndian(Next(4), (uint)Limit(MathX.Round(x), 0, uint.MaxValue));
        public void I8(double x) => Next(1)[0] = (byte)(sbyte)Limit(MathX.Round(x), -127, 127);
        public void I16(double x) => BinaryPrimitives.WriteInt16LittleEndian(Next(2), (short)Limit(MathX.Round(x), -32767, 32767));
        public void I32(double x) => BinaryPrimitives.WriteInt32LittleEndian(Next(4), (int)Limit(MathX.Round(x), -int.MaxValue, int.MaxValue));
        public void F32(double x) => BinaryPrimitives.WriteSingleLittleEndian(Next(4), (float)x);
        public void F64(double x) => BinaryPrimitives.WriteDoubleLittleEndian(Next(8), x);

        public void Doubles(in DVec3 v)
        {
            F64(v.X);
            F64(v.Y);
            F64(v.Z);
        }

        public void Floats(in DVec3 v)
        {
            F32(v.X);
            F32(v.Y);
            F32(v.Z);
        }

        public void Shorts(in DVec3 v, double scale)
        {
            I16(v.X * scale);
            I16(v.Y * scale);
            I16(v.Z * scale);
        }

        public void Bytes(in DVec3 v)
        {
            I8(v.X * 127);
            I8(v.Y * 127);
            I8(v.Z * 127);
        }

        public void Direction(in DVec3 v)
        {
            var (x, y) = Fold(v);
            I16(x * 32767);
            I16(y * 32767);
        }

        public readonly string Text() => Convert.ToBase64String(_bytes[..Length]);
    }

    private static int Bits(params ReadOnlySpan<bool> flags)
    {
        var bits = 0;
        for (var i = 0; i < flags.Length; i++) if (flags[i]) bits |= 1 << i;
        return bits;
    }

    /// <summary>Reads one after the other. Behind the end everything is 0 and Short is set.</summary>
    private ref struct Reader(ReadOnlySpan<byte> bytes)
    {
        private static ReadOnlySpan<byte> Nothing => [0, 0, 0, 0, 0, 0, 0, 0];

        private readonly ReadOnlySpan<byte> _bytes = bytes;
        private int _at;
        /// <summary>Somebody has read more than there is.</summary>
        public bool Short { get; private set; }
        public readonly int Left => _bytes.Length - _at;

        public ReadOnlySpan<byte> Next(int n)
        {
            if (n > Left)
            {
                Short = true;
                _at = _bytes.Length;
                return Nothing[..Math.Min(n, Nothing.Length)];
            }
            var part = _bytes.Slice(_at, n);
            _at += n;
            return part;
        }

        public int U8() => Next(1)[0];
        public int U16() => BinaryPrimitives.ReadUInt16LittleEndian(Next(2));
        public uint U32() => BinaryPrimitives.ReadUInt32LittleEndian(Next(4));
        public int I8() => (sbyte)Next(1)[0];
        public int I16() => BinaryPrimitives.ReadInt16LittleEndian(Next(2));
        public int I32() => BinaryPrimitives.ReadInt32LittleEndian(Next(4));
        public double F32() => BinaryPrimitives.ReadSingleLittleEndian(Next(4));
        public double F64() => BinaryPrimitives.ReadDoubleLittleEndian(Next(8));

        // Arguments are evaluated from left to right.
        public DVec3 Doubles() => new(F64(), F64(), F64());
        public DVec3 Floats() => new(F32(), F32(), F32());
        public DVec3 Shorts(double scale) => new(I16() / scale, I16() / scale, I16() / scale);
        public DVec3 Bytes() => new(I8() / 127.0, I8() / 127.0, I8() / 127.0);

        public DVec3 Direction()
        {
            double x = I16() / 32767.0, y = I16() / 32767.0;
            return Unfold(Limit(x, -1, 1), Limit(y, -1, 1));
        }
    }
}
