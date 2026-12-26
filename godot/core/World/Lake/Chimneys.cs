using System.Globalization;
using Echolot.Core.Maths;
using Echolot.Core.World.Sites;
using static Echolot.Core.Game.DiveLayout;

namespace Echolot.Core.World.Lake;

/// <summary>
/// Port of spireGeo and Floor.scatter in src/entities/dive/floor.ts: the chimneys of salt and magnesium minerals (model: Lost
/// City on the Mid-Atlantic Ridge) and the blocks that have broken off them.
/// </summary>
public static class Chimneys
{
    /// <summary>There are three shapes, 30 m high, with a foot of about 4.6 m at y = 0.</summary>
    public const int Shapes = 3;
    public const int BlocksPerHeap = 30;
    private const int Rocks = 7;

    /// <summary>A heap of blocks at a foot: which rock of the model, and place, turn and size of each relative to At.</summary>
    public readonly record struct Heap(int Rock, DVec3 At, (DVec3 At, DQuat Turn, DVec3 Scale)[] Places);

    /// <summary>Size of a chimney relative to its shape.</summary>
    public static DVec3 Scale(in Spire s) => new(s.R / 4.6, s.H / 30, s.R / 4.6);

    /// <summary>
    /// Several towers grown together, leaning, with ledges and ribs. Colour red = colonies (crowns, ledges), blue = hollows.
    /// </summary>
    public static MeshData Shape(int variant)
    {
        var mesh = new MeshData();
        for (var t = 0; t < 5 + variant; t++) Tower(mesh, variant, t);
        mesh.ComputeNormals();
        SmoothSeams(mesh);
        return mesh;
    }

    private static void Tower(MeshData mesh, int variant, int t)
    {
        double Random(int k) => Hash(variant * 31 + 7, k * 17 + 3);
        var main = t == 0;
        var height = main ? 30 : 30 * (0.22 + 0.62 * Math.Pow(Random(t), 1.2));
        var towards = t * 2.1 + Random(t + 20) * 1.4;
        var off = main ? 0 : 1.1 + 2.1 * Random(t + 40);
        var lean = main ? 0.03 : 0.05 + 0.13 * Random(t + 60);
        var radius = main ? 3.1 : 1.3 + 1.5 * Random(t + 80);
        int around = main ? 44 : 30, along = main ? 84 : 48;
        var seed = variant * 13.7 + t * 5.1;
        var first = mesh.Points;
        for (var j = 0; j <= along; j++)
        {
            for (var i = 0; i <= around; i++)
            {
                double h = (double)j / along, y = height * h, a = (double)i / around * Math.PI * 2, ca = Math.Cos(a), sa = Math.Sin(a);
                var cx = Math.Cos(towards) * (off + lean * y) + 0.5 * Math.Sin(y * 0.21 + seed);
                var cz = Math.Sin(towards) * (off + lean * y) + 0.5 * Math.Cos(y * 0.17 + seed * 2);
                // Tapers, a wider foot, a round top
                var top = (h - 0.97) / 0.03;
                var r = radius * (0.16 + 0.84 * Math.Pow(1 - h, 0.75)) * (1 + 0.35 * Math.Exp(-h * 9)) * (h > 0.97 ? Math.Sqrt(Math.Max(0, 1 - top * top)) : 1);
                var ledge = Math.Max(0, Vn(y * 0.34 + seed, ca * 0.9 + seed) - 0.62) * 2.6;
                var shelf = ledge * (0.4 + 0.9 * Vn(ca * 1.4 + seed, sa * 1.4 + y * 0.09));
                var rib = Fbm(ca * 2.3 + seed, sa * 2.3 + y * 0.10, 4);
                var knob = Fbm(ca * radius * 1.3 + y * 0.55 + seed, sa * radius * 1.3 - y * 0.62, 4);
                r *= 1 + 0.42 * rib + 0.28 * knob;
                r += shelf * (0.5 + 0.22 * radius) * (1 - h * 0.4);
                mesh.AddPoint(new DVec3(cx + ca * r, y - 0.22 * shelf * shelf + 0.35 * knob, cz + sa * r));
                mesh.Uvs.AddRange([(float)(a / 6.2832 * Math.Max(2, MathX.Round(radius * 2.2))), (float)(y / 2.4)]);
                var crown = Math.Min(1, Math.Max(0, (h - 0.72) / 0.25));
                mesh.Colors.AddRange([(float)Math.Min(1, 0.05 + crown * 0.85 + Math.Min(1, shelf * 1.2) * 0.7), 0.5f, (float)Math.Min(1, Math.Max(0, -rib * 1.7 - knob * 1.1)), 1]);
                if (i == around || j == along) continue;
                var o = first + j * (around + 1) + i;
                mesh.Indices.AddRange([o, o + around + 1, o + 1, o + 1, o + around + 1, o + around + 2]);
            }
        }
    }

    private static string Millimetres(float v) => ((double)v).ToString("F3", CultureInfo.InvariantCulture);

    /// <summary>Points at the same place (to a millimetre) share their normal.</summary>
    private static void SmoothSeams(MeshData mesh)
    {
        var seen = new Dictionary<(string, string, string), int>();
        for (var i = 0; i < mesh.Points; i++)
        {
            var key = (Millimetres(mesh.Positions[i * 3]), Millimetres(mesh.Positions[i * 3 + 1]), Millimetres(mesh.Positions[i * 3 + 2]));
            if (seen.TryAdd(key, i)) continue;
            var other = seen[key];
            var both = (mesh.Normal(other) + mesh.Normal(i)).Normalized();
            mesh.SetNormal(other, both);
            mesh.SetNormal(i, both);
        }
    }

    /// <summary>Heaps at the feet of every second chimney.</summary>
    public static Heap[] Blocks()
    {
        var heaps = new List<Heap>();
        var n = 0;
        for (var k = 0; k < Spires.Length; k += 2)
        {
            var s = Spires[k];
            var middle = new DVec3(s.X, s.Y, s.Z);
            var places = new (DVec3, DQuat, DVec3)[BlocksPerHeap];
            for (var i = 0; i < places.Length; i++, n++)
            {
                var a = Hash(n, 1) * 6.283;
                var d = s.R * (0.9 + 2.6 * Math.Pow(Hash(n, 2), 1.4));
                double x = s.X + Math.Cos(a) * d, z = s.Z + Math.Sin(a) * d;
                var size = 0.35 + 2.4 * Math.Pow(Hash(n, 3), 3);
                var up = new DVec3(FloorY(x - 0.6, z) - FloorY(x + 0.6, z), 1.2, FloorY(x, z - 0.6) - FloorY(x, z + 0.6)).Normalized();
                var turn = DQuat.FromUnitVectors(DVec3.UnitY, up) * DQuat.FromAxisAngle(DVec3.UnitY, Hash(n, 4) * 6.28);
                places[i] = (new DVec3(x, FloorY(x, z) - 0.16 * size, z) - middle, turn, new DVec3(size, size * (0.6 + 0.6 * Hash(n, 5)), size));
            }
            heaps.Add(new Heap(k % Rocks, middle, places));
        }
        return [.. heaps];
    }

    /// <summary>A whole heap as one mesh.</summary>
    public static MeshData Bake(in Heap heap, MeshData rock)
    {
        var mesh = new MeshData();
        foreach (var (at, turn, scale) in heap.Places)
        {
            var first = mesh.Points;
            for (var i = 0; i < rock.Points; i++)
            {
                var n = rock.Normal(i);
                n = new DVec3(n.X / scale.X, n.Y / scale.Y, n.Z / scale.Z).Rotate(turn).Normalized();
                mesh.Add((rock.Position(i) * scale).Rotate(turn) + at, n, rock.Uvs[i * 2], rock.Uvs[i * 2 + 1]);
            }
            foreach (var i in rock.Indices) mesh.Indices.Add(first + i);
        }
        return mesh;
    }
}
