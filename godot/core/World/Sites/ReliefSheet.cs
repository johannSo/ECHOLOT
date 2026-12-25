using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>Some columns of a <see cref="ReliefSheet"/> as a mesh with points of its own.</summary>
public sealed record SheetPiece(MeshData Mesh, int First, int Last);

/// <summary>
/// Port of Sheet in src/entities/sites/icekit.ts: a wall or cover as a grid of rows and columns that is shifted in several
/// scales, with smoothed dust on top. Seen from outside columns run to the right and rows down; flip = the other way round.
/// </summary>
public sealed class ReliefSheet
{
    private readonly bool _flip;

    public int Columns { get; }
    public int Rows { get; }
    public float[] Positions { get; }
    public float[] Normals { get; }
    /// <summary>Cover of dust or snow 0…1.</summary>
    public float[] Dust { get; }
    /// <summary>Share of the sky 0…1, from the hollows.</summary>
    public float[] Sky { get; }
    /// <summary>Hollows and ridges, −1…1.</summary>
    public float[] Hollow { get; }

    public ReliefSheet(int columns, int rows, Func<int, int, DVec3> point, bool flip = false)
    {
        Columns = columns;
        Rows = rows;
        _flip = flip;
        var count = columns * rows;
        Positions = new float[count * 3];
        Normals = new float[count * 3];
        Dust = new float[count];
        Sky = new float[count];
        Array.Fill(Sky, 1);
        Hollow = new float[count];
        for (var j = 0; j < rows; j++)
            for (var i = 0; i < columns; i++) Set(Positions, j * columns + i, point(i, j));
        ComputeNormals();
    }

    private static void Set(float[] values, int at, in DVec3 v)
    {
        values[at * 3] = (float)v.X;
        values[at * 3 + 1] = (float)v.Y;
        values[at * 3 + 2] = (float)v.Z;
    }

    private static DVec3 Get(float[] values, int at) => new(values[at * 3], values[at * 3 + 1], values[at * 3 + 2]);

    public DVec3 Position(int at) => Get(Positions, at);
    public DVec3 Normal(int at) => Get(Normals, at);

    private void ComputeNormals()
    {
        var sign = _flip ? -1 : 1;
        for (var j = 0; j < Rows; j++)
        {
            for (var i = 0; i < Columns; i++)
            {
                var u = Position(j * Columns + Math.Min(Columns - 1, i + 1)) - Position(j * Columns + Math.Max(0, i - 1));
                var v = Position(Math.Min(Rows - 1, j + 1) * Columns + i) - Position(Math.Max(0, j - 1) * Columns + i);
                Set(Normals, j * Columns + i, (v.Cross(u) * sign).Normalized());
            }
        }
    }

    /// <summary>Dust lies down on everything level and in hollows and rounds it.</summary>
    /// <param name="rounds">How often it is smoothed.</param>
    /// <param name="low">Height of the normal from which on some stays.</param>
    /// <param name="high">Height of the normal from which on all of it stays.</param>
    /// <param name="strength">Of the smoothing.</param>
    public ReliefSheet Settle(int rounds, double low, double high, double strength)
    {
        for (var round = 0; round <= rounds; round++)
        {
            for (var q = 0; q < Dust.Length; q++)
            {
                var p = Position(q);
                Dust[q] = (float)IceNoise.Smooth(low, high,
                    Normals[q * 3 + 1] + 0.10 * IceNoise.Noise(p.X * 0.7, p.Y * 0.7, p.Z * 0.7) + 0.05 * IceNoise.Noise(p.X * 2.3, p.Y * 2.3, p.Z * 2.3));
            }
            if (round == rounds) break;
            var old = (float[])Positions.Clone();
            for (var j = 1; j < Rows - 1; j++)
            {
                for (var i = 1; i < Columns - 1; i++)
                {
                    var q = j * Columns + i;
                    var weight = strength * Dust[q];
                    if (weight < 0.02) continue;
                    for (var c = 0; c < 3; c++)
                    {
                        var at = q * 3 + c;
                        var mean = ((double)old[at - 3] + old[at + 3] + old[at - Columns * 3] + old[at + Columns * 3]) / 4;
                        Positions[at] = (float)MathX.Lerp(old[at], mean, weight);
                    }
                }
            }
            ComputeNormals();
        }
        return this;
    }

    /// <summary>The rows first…last, raised by some metres.</summary>
    public ReliefSheet Strip(int first, int last, double raised)
    {
        var strip = new ReliefSheet(Columns, last - first + 1, (i, j) =>
        {
            var q = (first + j) * Columns + i;
            return Position(q).AddScaled(Normal(q), raised);
        }, _flip);
        Array.Copy(Sky, first * Columns, strip.Sky, 0, strip.Sky.Length);
        Array.Copy(Hollow, first * Columns, strip.Hollow, 0, strip.Hollow.Length);
        return strip;
    }

    /// <summary>Hollows in several radii (in points): joints and niches become dark, what stands out bright.</summary>
    public ReliefSheet Shade(ReadOnlySpan<int> radii, double strength)
    {
        var count = Columns * Rows;
        var across = new float[count * 3];
        var mean = new float[count * 3];
        Array.Fill(Sky, 1);
        Array.Clear(Hollow);
        foreach (var r in radii)
        {
            for (var j = 0; j < Rows; j++)
                for (var c = 0; c < 3; c++) Smooth(Positions, across, j * Columns * 3 + c, 3, Columns, r);
            for (var i = 0; i < Columns; i++)
                for (var c = 0; c < 3; c++) Smooth(across, mean, i * 3 + c, Columns * 3, Rows, r);
            for (var q = 0; q < count; q++)
            {
                int x = q % Columns, y = q / Columns, left = Math.Max(0, x - r), right = Math.Min(Columns - 1, x + r);
                var length = (Position(y * Columns + right) - Position(y * Columns + left)).Length / Math.Max(1, right - left) * r;
                if (length == 0) length = 1;
                var hollow = Math.Max(-1, Math.Min(1, (Get(mean, q) - Position(q)).Dot(Normal(q)) / length));
                Sky[q] = (float)(Sky[q] * (1 / (1 + strength * 2.2 * Math.Max(0, hollow))));
                Hollow[q] = (float)Math.Max(-1, Math.Min(1, Hollow[q] + hollow * 1.4));
            }
        }
        return this;
    }

    /// <summary>Running mean over r neighbours on both sides along a line of the grid.</summary>
    private static void Smooth(float[] from, float[] to, int start, int step, int count, int r)
    {
        double sum = 0;
        var number = 0;
        for (var i = -r; i < count; i++)
        {
            if (i + r < count)
            {
                sum += from[start + (i + r) * step];
                number++;
            }
            if (i - r - 1 >= 0)
            {
                sum -= from[start + (i - r - 1) * step];
                number--;
            }
            if (i >= 0) to[start + i * step] = (float)(sum / number);
        }
    }

    /// <summary>Divided into pieces of about so many columns.</summary>
    public List<SheetPiece> Pieces(int columns)
    {
        var pieces = new List<SheetPiece>();
        var count = (int)Math.Max(1, MathX.Round((Columns - 1) / (double)columns));
        for (var k = 0; k < count; k++)
            pieces.Add(Piece((int)MathX.Round((Columns - 1) * k / (double)count), (int)MathX.Round((Columns - 1) * (k + 1) / (double)count)));
        return pieces;
    }

    private SheetPiece Piece(int first, int last)
    {
        var width = last - first + 1;
        var mesh = new MeshData();
        var piece = new SheetPiece(mesh, first, last);
        mesh.Positions.AddRange(Cut(Positions, 3, piece));
        mesh.Normals.AddRange(Cut(Normals, 3, piece));
        for (var j = 0; j < Rows - 1; j++)
        {
            for (var i = 0; i < width - 1; i++)
            {
                int a = j * width + i, b = a + 1, c = a + width, e = c + 1, at = j * Columns + first + i;
                var falling = Position(at).DistanceToSq(Position(at + Columns + 1)) < Position(at + 1).DistanceToSq(Position(at + Columns));
                Add(a, c, falling ? e : b);
                if (falling) Add(a, e, b);
                else Add(b, c, e);
            }
        }
        return piece;

        void Add(int a, int b, int c) => mesh.Indices.AddRange(_flip ? [a, c, b] : [a, b, c]);
    }

    /// <summary>The numbers of the points of a piece out of an array with so many per point.</summary>
    public float[] Cut(float[] values, int size, SheetPiece piece)
    {
        var width = piece.Last - piece.First + 1;
        var cut = new float[width * Rows * size];
        for (var j = 0; j < Rows; j++) Array.Copy(values, (j * Columns + piece.First) * size, cut, j * width * size, width * size);
        return cut;
    }

    /// <summary>In pieces with what the shader of the ground needs; the dust is in the first number of the uvs.</summary>
    /// <param name="toWorld">From the axes of the place to a true position.</param>
    /// <param name="radius">Of the body, in m.</param>
    /// <param name="brightness">Of the ground, −1…1.</param>
    /// <param name="columns">Per piece.</param>
    public List<GroundPatch> Ground(Func<DVec3, DVec3> toWorld, double radius, double brightness, int columns)
    {
        var count = Columns * Rows;
        var grain = new float[count * 4];
        var look = new float[count * 4];
        var dust = new float[count * 2];
        double k = Math.PI / 4 * radius, baseU = 0, baseV = 0, wideU = 0, wideV = 0;
        var side = -1;
        for (var q = 0; q < count; q++)
        {
            var pos = toWorld(Position(q));
            var length = pos.Length;
            var (face, u, v) = CubeSphere.FromDir(new DVec3(pos.X / length, pos.Y / length, pos.Z / length));
            if (side < 0)
            {
                side = face;
                baseU = Math.Floor(u * k / 1024) * 1024;
                baseV = Math.Floor(v * k / 1024) * 1024;
                wideU = Modulo(baseU, 2097152) - baseU;
                wideV = Modulo(baseV, 2097152) - baseV;
            }
            grain[q * 4] = (float)(u * k - baseU);
            grain[q * 4 + 1] = (float)(v * k - baseV);
            grain[q * 4 + 2] = (float)(length - radius);
            grain[q * 4 + 3] = (float)(u * k + wideU);
            look[q * 4] = (float)(v * k + wideV);
            look[q * 4 + 1] = (float)brightness;
            look[q * 4 + 2] = Sky[q];
            look[q * 4 + 3] = Hollow[q];
            dust[q * 2] = Dust[q];
        }
        var patches = new List<GroundPatch>();
        foreach (var piece in Pieces(columns))
        {
            piece.Mesh.Uvs.AddRange(Cut(dust, 2, piece));
            var patch = new GroundPatch { Mesh = piece.Mesh, Face = side };
            patch.Grain.AddRange(Cut(grain, 4, piece));
            patch.Look.AddRange(Cut(look, 4, piece));
            patches.Add(patch);
        }
        return patches;
    }

    private static double Modulo(double a, double m) => (a % m + m) % m;

    /// <summary>Stretched, turned and moved into the axes of the place; directions only turned.</summary>
    public void Place(in DVec3 by, in DQuat turn)
    {
        for (var q = 0; q < Dust.Length; q++)
        {
            Set(Positions, q, Position(q).Rotate(turn) + by);
            Set(Normals, q, Normal(q).Rotate(turn));
        }
    }
}

/// <summary>
/// Port of heights in icekit.ts: heights of all faces that point upwards on a grid; blocks, anchors and grains stand on it.
/// </summary>
public sealed class HeightRaster
{
    private readonly double _x0, _z0, _step;
    private readonly int _count;
    private readonly float[] _heights;

    public HeightRaster(IEnumerable<ReliefSheet> sheets, double x0, double z0, double size, double step = 0.5)
    {
        (_x0, _z0, _step) = (x0, z0, step);
        _count = (int)Math.Ceiling(size / step);
        _heights = new float[_count * _count];
        Array.Fill(_heights, float.NegativeInfinity);
        foreach (var sheet in sheets)
        {
            for (var j = 0; j < sheet.Rows - 1; j++)
            {
                for (var i = 0; i < sheet.Columns - 1; i++)
                {
                    var a = j * sheet.Columns + i;
                    if (sheet.Normals[a * 3 + 1] < 0.45) continue;
                    Fill(sheet, a, a + 1, a + sheet.Columns);
                    Fill(sheet, a + 1, a + sheet.Columns + 1, a + sheet.Columns);
                }
            }
        }
    }

    private void Fill(ReliefSheet sheet, int i, int j, int k)
    {
        DVec3 a = Cell(i), b = Cell(j), c = Cell(k);
        var det = (b.Y - c.Y) * (a.X - c.X) + (c.X - b.X) * (a.Y - c.Y);
        if (Math.Abs(det) < 1e-9) return;
        DVec3 min = a.Min(b).Min(c), max = a.Max(b).Max(c);
        for (var v = Math.Max(0, (int)Math.Ceiling(min.Y)); v <= Math.Min(_count - 1, max.Y); v++)
        {
            for (var u = Math.Max(0, (int)Math.Ceiling(min.X)); u <= Math.Min(_count - 1, max.X); u++)
            {
                double p = ((b.Y - c.Y) * (u - c.X) + (c.X - b.X) * (v - c.Y)) / det, q = ((c.Y - a.Y) * (u - c.X) + (a.X - c.X) * (v - c.Y)) / det;
                if (p < -1e-3 || q < -1e-3 || p + q > 1.001) continue;
                var y = p * a.Z + q * b.Z + (1 - p - q) * c.Z;
                if (y > _heights[v * _count + u]) _heights[v * _count + u] = (float)y;
            }
        }

        // Column and row of the grid, height
        DVec3 Cell(int at)
        {
            var p = sheet.Position(at);
            return new DVec3((p.X - _x0) / _step, (p.Z - _z0) / _step, p.Y);
        }
    }

    /// <summary>Negative infinity where nothing lies.</summary>
    public double At(double x, double z)
    {
        double u = (x - _x0) / _step, v = (z - _z0) / _step;
        int a = (int)Math.Floor(u), b = (int)Math.Floor(v);
        if (a < 0 || b < 0 || a >= _count - 1 || b >= _count - 1) return double.NegativeInfinity;
        double weight = 0, sum = 0;
        for (var k = 0; k < 4; k++)
        {
            double height = _heights[(b + (k >> 1)) * _count + a + (k & 1)];
            var share = ((k & 1) != 0 ? u - a : 1 - u + a) * (k >> 1 != 0 ? v - b : 1 - v + b);
            if (height <= -1e8) continue;
            sum += height * share;
            weight += share;
        }
        return weight > 0.5 ? sum / weight : double.NegativeInfinity;
    }
}
