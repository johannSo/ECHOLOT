using Echolot.Core.Game;
using Echolot.Core.Maths;
using static Echolot.Core.Game.DiveLayout;

namespace Echolot.Core.Creatures;

/// <summary>
/// Port of the mesh in the class Choir of src/entities/dive/singers.ts: the choir in the deep, far singers that only the
/// pulse of the wreck brings out of the dark. One simple body for all; the shader bends it along a circle of its own.
/// </summary>
public sealed class EuropaChoir
{
    /// <summary>position: x = around the body or across the fin, y = part (0 body, ±1 fin), z = nose … tail.</summary>
    public MeshData Mesh { get; }
    /// <summary>Four numbers per animal: middle of its circle (local) and phase; radius, size, random number, direction.</summary>
    public float[] A { get; }
    public float[] B { get; }
    public int Count { get; }

    public EuropaChoir(int count)
    {
        Count = count;
        Mesh = Body();
        A = new float[count * 4];
        B = new float[count * 4];
        var back = Math.Atan2(Nereus.X - Stage.X, Nereus.Z - Stage.Z);
        for (var i = 0; i < count; i++)
        {
            // Denser in the line of sight from the stage, else all around
            var k = (i + 0.5) / count;
            var turn = back + (i % 5 < 3 ? (Hash(i, 71) - 0.5) * 2.1 : Hash(i, 72) * 6.283);
            var d = 27 + 118 * Math.Pow(k, 0.85) * (0.75 + 0.25 * Hash(i, 73));
            double x = Nereus.X + Math.Sin(turn) * d, z = Nereus.Z + Math.Cos(turn) * d;
            var y = Math.Max(FloorY(x, z) + 5, -4.8 - (0.05 + 0.95 * Hash(i, 74)) * (6 + d * 0.21));
            Set(A, i, x, y, z, Hash(i, 75) * 6.283);
            Set(B, i, 7 + 9 * Hash(i, 76), 0.75 + 0.6 * Hash(i, 77), Hash(i, 78), Hash(i, 79) > 0.5 ? 1 : -1);
        }
    }

    private static void Set(float[] to, int i, double x, double y, double z, double w) =>
        (to[i * 4], to[i * 4 + 1], to[i * 4 + 2], to[i * 4 + 3]) = ((float)x, (float)y, (float)z, (float)w);

    private static MeshData Body()
    {
        const int along = 30, around = 7;
        var b = new GeoBuilder(("position", 3));
        Part(around, 6.28319, 0);
        Part(2, 1, -1);
        Part(2, 1, 1);
        return b.Build();

        void Part(int across, double width, double kind) => b.Grid(across, along, (_, v, i, _, p) =>
        {
            p[0] = (double)i / across * width;
            p[1] = kind;
            p[2] = v;
        });
    }
}
