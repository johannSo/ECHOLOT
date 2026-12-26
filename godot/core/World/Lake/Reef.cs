using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World.Sites;
using static Echolot.Core.Game.DiveLayout;

namespace Echolot.Core.World.Lake;

/// <summary>Port of Nereus.settle in src/entities/dive/nereus.ts.</summary>
public static class Reef
{
    /// <summary>Lays the reef against the ice: its head follows the relief, the rim of the crust runs out unevenly.</summary>
    public static void Settle(MeshData mesh, IceUnderside ice, NereusWreck wreck)
    {
        var p = mesh.Positions;
        for (var i = 0; i < p.Count; i += 3)
        {
            double x = p[i], y = p[i + 1], z = p[i + 2];
            var w = MathX.Smoothstep(-0.8, 0, y);
            if (w <= 0) continue;
            var rim = 0.13 * Fbm(x * 0.9 + 5, z * 0.9 + 2, 3) * MathX.Smoothstep(1.6, 2.6, MathX.Hypot(x, z));
            p[i + 1] = (float)(y + w * (ice.HeightAt(wreck.Pos.X + x, wreck.Pos.Z + z) - wreck.IceHeight + rim));
        }
    }
}
