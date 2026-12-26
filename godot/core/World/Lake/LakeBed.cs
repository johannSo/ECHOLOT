using Echolot.Core.Maths;
using Echolot.Core.World.Sites;
using static Echolot.Core.Game.DiveLayout;

namespace Echolot.Core.World.Lake;

/// <summary>
/// Port of the pieces of the lake bed in src/entities/dive/floor.ts: ice under salty mud. Pieces of 64 m are made where they
/// can be seen at all, one per frame, and stay until the dive is over.
/// </summary>
public sealed class LakeBed
{
    public const double Side = 64;
    private const int Cells = 36;

    public sealed class Chunk
    {
        public required int I { get; init; }
        public required int J { get; init; }
        /// <summary>Heights are local, x and z count from the corner of the piece.</summary>
        public required MeshData Mesh { get; init; }
        public required double Low { get; init; }
        public required double High { get; init; }
        public bool Visible { get; internal set; }
        public DVec3 Corner => new(I * Side, 0, J * Side);
    }

    /// <summary>In the order in which they were made.</summary>
    public List<Chunk> Chunks { get; } = [];
    public event Action<Chunk>? Made;

    /// <param name="camera">Local.</param>
    /// <param name="sync">All at once.</param>
    public void Update(in DVec3 camera, bool sync = false)
    {
        var deep = camera.Y - FloorY(camera.X, camera.Z) < 62;
        var reach = MathX.Hypot(camera.X - Nereus.X, camera.Z - Nereus.Z) < 260 ? 128 : 76;
        foreach (var c in Chunks) c.Visible = false;
        if (!deep && reach < 100) return;
        var made = 0;
        int i0 = (int)Math.Floor((camera.X - reach) / Side), i1 = (int)Math.Floor((camera.X + reach) / Side);
        int j0 = (int)Math.Floor((camera.Z - reach) / Side), j1 = (int)Math.Floor((camera.Z + reach) / Side);
        for (var j = j0; j <= j1; j++)
        {
            for (var i = i0; i <= i1; i++)
            {
                var chunk = At(i, j);
                if (chunk is null)
                {
                    if (made >= (sync ? 99 : 1)) continue;
                    made++;
                    chunk = Prepare(i, j);
                }
                chunk.Visible = true;
            }
        }
    }

    /// <summary>Makes a piece that does not exist yet; Update decides when it is seen.</summary>
    public Chunk Prepare(int i, int j)
    {
        var chunk = Make(i, j);
        Chunks.Add(chunk);
        Made?.Invoke(chunk);
        return chunk;
    }

    private Chunk? At(int i, int j)
    {
        foreach (var c in Chunks) if (c.I == i && c.J == j) return c;
        return null;
    }

    public static Chunk Make(int i, int j)
    {
        const int n = Cells + 1, wide = n + 2;
        const double step = Side / Cells;
        var heights = new float[wide * wide];
        for (var b = 0; b < wide; b++)
        {
            for (var a = 0; a < wide; a++) heights[b * wide + a] = (float)FloorY(i * Side + (a - 1) * step, j * Side + (b - 1) * step);
        }
        var mesh = new MeshData();
        double low = 1e9, high = -1e9;
        for (var b = 0; b < n; b++)
        {
            for (var a = 0; a < n; a++)
            {
                int o = b * n + a, h = (b + 1) * wide + a + 1;
                double y = heights[h];
                var normal = new DVec3((double)heights[h - 1] - heights[h + 1], 2 * step, (double)heights[h - wide] - heights[h + wide]).Normalized();
                mesh.Add(new DVec3(a * step, y, b * step), normal, (i * Side + a * step) / 3.4, -(j * Side + b * step) / 3.4);
                low = Math.Min(low, y);
                high = Math.Max(high, y);
                if (a < Cells && b < Cells) mesh.Indices.AddRange([o, o + n, o + 1, o + 1, o + n, o + n + 1]);
            }
        }
        return new Chunk { I = i, J = j, Mesh = mesh, Low = low, High = high };
    }
}
