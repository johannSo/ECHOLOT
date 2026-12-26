using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>Meshes and rows for the pieces of ice of src/render/icechunks.ts. The shader cuts every ball into its shape.</summary>
public static class IceMeshes
{
    /// <summary>Pieces that can be drawn at the same time, and segments of the visible beam.</summary>
    public const int PieceCount = 8, RaySegments = 24;
    /// <summary>Subdivisions of the ball for a piece and for a splinter.</summary>
    public const int PieceDetail = 9, SplinterDetail = 2;
    /// <summary>Floats per row: place and size (iP), orientation (iQ), number of the shape, cracks, glow, 0 (iA).</summary>
    public const int RowSize = 12;

    private static readonly double Golden = (1 + Math.Sqrt(5)) / 2;
    private static readonly DVec3[] Corners =
    [
        new(-1, Golden, 0), new(1, Golden, 0), new(-1, -Golden, 0), new(1, -Golden, 0), new(0, -1, Golden), new(0, 1, Golden),
        new(0, -1, -Golden), new(0, 1, -Golden), new(Golden, 0, -1), new(Golden, 0, 1), new(-Golden, 0, -1), new(-Golden, 0, 1),
    ];
    private static readonly int[] Faces =
    [
        0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
        3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
    ];

    /// <summary>
    /// Unit ball like IcosahedronGeometry(1, detail) of three.js: every triangle has corners of its own, three numbers each,
    /// anticlockwise seen from outside.
    /// </summary>
    public static float[] Ball(int detail)
    {
        var columns = detail + 1;
        var points = new List<float>(Faces.Length * columns * columns * 3);
        for (var f = 0; f < Faces.Length; f += 3)
        {
            DVec3 a = Corners[Faces[f]], b = Corners[Faces[f + 1]], c = Corners[Faces[f + 2]];
            for (var i = 0; i < columns; i++)
            {
                for (var j = 0; j < 2 * (columns - i) - 1; j++)
                {
                    var k = j / 2;
                    Push(Node(i, k + 1));
                    Push(j % 2 == 0 ? Node(i + 1, k) : Node(i + 1, k + 1));
                    Push(j % 2 == 0 ? Node(i, k) : Node(i + 1, k));
                }
            }
            DVec3 Node(int i, int j)
            {
                double t = (double)i / columns;
                var rows = columns - i;
                return rows == 0 ? a.Lerp(c, t) : a.Lerp(c, t).Lerp(b.Lerp(c, t), (double)j / rows);
            }
        }
        return [.. points];

        void Push(in DVec3 p)
        {
            // three.js normalizes what it has stored as numbers, not as floats.
            var unit = p.Normalized();
            points.Add((float)unit.X);
            points.Add((float)unit.Y);
            points.Add((float)unit.Z);
        }
    }

    /// <summary>Band of the visible beam: x −0.5…0.5 across, y 0…1 along.</summary>
    public static float[] Ray()
    {
        var points = new float[RaySegments * 18];
        var at = 0;
        for (var i = 0; i < RaySegments; i++)
        {
            float a = (float)((double)i / RaySegments), b = (float)((i + 1.0) / RaySegments);
            foreach (var (x, y) in ((float, float)[])[(-0.5f, a), (0.5f, a), (0.5f, b), (-0.5f, a), (0.5f, b), (-0.5f, b)])
            {
                points[at++] = x;
                points[at++] = y;
                at++;
            }
        }
        return points;
    }

    /// <summary>Writes the living pieces, eight at most. Rows begin every stride floats. Returns how many there are.</summary>
    public static int WritePieces(IReadOnlyList<IceChunk> pieces, Span<float> rows, int stride = RowSize)
    {
        var n = 0;
        for (var i = 0; i < pieces.Count && n < PieceCount; i++)
        {
            var c = pieces[i];
            if (c.Live) Write(rows[(n++ * stride)..], c.Offset, c.R, c.Quat, c.Seed, c.Crack, c.Glow);
        }
        return n;
    }

    /// <summary>Writes the living splinters; they shrink during their last third of a second.</summary>
    public static int WriteShards(IceShard[] shards, Span<float> rows, int stride = RowSize)
    {
        var n = 0;
        foreach (ref readonly var s in shards.AsSpan())
        {
            if (s.T > 0) Write(rows[(n++ * stride)..], s.Pos, s.Size * Math.Min(1, s.T * 3), s.Quat, s.Seed, 0, 0);
        }
        return n;
    }

    private static void Write(Span<float> row, in DVec3 p, double size, in DQuat q, double seed, double crack, double glow)
    {
        row[0] = (float)p.X;
        row[1] = (float)p.Y;
        row[2] = (float)p.Z;
        row[3] = (float)size;
        row[4] = (float)q.X;
        row[5] = (float)q.Y;
        row[6] = (float)q.Z;
        row[7] = (float)q.W;
        row[8] = (float)seed;
        row[9] = (float)crack;
        row[10] = (float)glow;
        row[11] = 0;
    }
}
