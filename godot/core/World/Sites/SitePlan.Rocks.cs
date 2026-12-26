using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>A rock of a place. Ground: four numbers per point: height above the ground, share of the sky, brightness of the ground, unused.</summary>
public sealed record RockMesh(MeshData Mesh, List<float> Ground);

/// <summary>One block of a pile.</summary>
/// <param name="X">Towards the east.</param>
/// <param name="Z">Towards the south.</param>
/// <param name="Size">In m.</param>
/// <param name="Turn">Around the vertical, in rad.</param>
/// <param name="Variant">Which rock of the set.</param>
/// <param name="Sink">How deep it lies in the ground, as a share of its size.</param>
/// <param name="Squash">Height as a share of the size.</param>
/// <param name="Y">Height instead of that of the terrain.</param>
/// <param name="Sky">Share of the sky it sees.</param>
public readonly record struct RockItem(double X, double Z, double Size, double Turn, int Variant, double Sink = 0.12, double Squash = 1, double? Y = null, double Sky = 1);

/// <summary>Blocks of about the same size in a square of 24 m, as one mesh. CastsWithin: they cast into shadow maps up to this half width in m.</summary>
public sealed record RockTile(RockMesh Rock, double CastsWithin);

/// <summary>The rocks of a model of the kind props/rocks_*.glb: rock_0… and coarse copies rock_0_lod1….</summary>
public sealed class RockSet
{
    public MeshData[] Fine { get; }
    public MeshData?[] Coarse { get; }

    public RockSet(GlbFile model)
    {
        var names = model.MeshNames.ToArray();
        Fine = [.. names.Where(n => !n.Contains("lod1", StringComparison.Ordinal)).Select(model.Mesh)];
        var coarse = names.Where(n => n.Contains("lod1", StringComparison.Ordinal)).Select(model.Mesh).ToArray();
        Coarse = new MeshData?[Fine.Length];
        for (var i = 0; i < coarse.Length && i < Fine.Length; i++) Coarse[i] = coarse[i];
    }
}

/// <summary>Port of prepRock and rockField of SiteBase in src/entities/sites/common.ts: rocks that know the ground they lie on.</summary>
public abstract partial class SitePlan
{
    /// <summary>Edge of a tile of blocks in m: small enough to be left out, large enough for few draw calls.</summary>
    private const double TileSize = 24;

    /// <summary>Adds to a mesh in the axes of the place what the shader of rocks needs of the ground, sampled on a grid of this width.</summary>
    protected RockMesh OnRock(MeshData mesh, double every = 0.5, double sky = 1)
    {
        var known = new Dictionary<(int, int), (double Height, double Brightness)>();
        var ground = new List<float>(mesh.Points * 4);
        for (var i = 0; i < mesh.Points; i++)
        {
            var p = mesh.Position(i);
            double u = p.X / every, v = p.Z / every;
            int a = (int)Math.Floor(u), b = (int)Math.Floor(v);
            double f = u - a, h = v - b;
            var (q, r, s, t) = (At(a, b), At(a + 1, b), At(a, b + 1), At(a + 1, b + 1));
            var height = (q.Height * (1 - f) + r.Height * f) * (1 - h) + (s.Height * (1 - f) + t.Height * f) * h;
            var brightness = (q.Brightness * (1 - f) + r.Brightness * f) * (1 - h) + (s.Brightness * (1 - f) + t.Brightness * f) * h;
            ground.AddRange([(float)(p.Y - height), (float)sky, (float)brightness, 0]);
        }
        return new RockMesh(mesh, ground);

        (double Height, double Brightness) At(int i, int j)
        {
            if (known.TryGetValue((i, j), out var value)) return value;
            var y = Ground(i * every, j * every);
            return known[(i, j)] = (y, _field.Alb);
        }
    }

    /// <summary>Lays single blocks of a set. Those from solidFrom m on are obstacles.</summary>
    /// <param name="set">The rocks.</param>
    /// <param name="items">Where they lie.</param>
    /// <param name="fineFrom">From this size on with the fine mesh.</param>
    /// <param name="solidFrom">From this size on one can stand on them and not walk through.</param>
    /// <param name="surface">What they sound like under the boots.</param>
    protected List<RockTile> Rocks(RockSet set, List<RockItem> items, double fineFrom = 0.5, double solidFrom = 0.45, Surface surface = Surface.Rock)
    {
        var tiles = new Dictionary<(double, double, int), RockTile>();
        var order = new List<RockTile>();
        var solid = new MeshData();
        foreach (var item in items)
        {
            var kind = item.Variant % set.Fine.Length;
            var coarse = set.Coarse[kind] ?? set.Fine[kind];
            var y = item.Y ?? Ground(item.X, item.Z);
            var up = Normal(item.X, item.Z, Math.Max(0.3, item.Size * 0.4)).Lerp(DVec3.UnitY, 0.35).Normalized();
            var turn = DQuat.FromUnitVectors(DVec3.UnitY, up) * DQuat.FromAxisAngle(DVec3.UnitY, item.Turn);
            var pos = new DVec3(item.X, y - item.Size * item.Sink, item.Z);
            var scale = new DVec3(item.Size, item.Size * item.Squash, item.Size);
            var rock = OnRock((item.Size >= fineFrom ? set.Fine[kind] : coarse).Placed(pos, turn, scale), 0.4, item.Sky);
            var size = item.Size < 0.3 ? 0 : item.Size < 2 ? 1 : 2;
            var key = (MathX.Round(item.X / TileSize), MathX.Round(item.Z / TileSize), size);
            if (tiles.TryGetValue(key, out var tile))
            {
                tile.Rock.Mesh.Append(rock.Mesh);
                tile.Rock.Ground.AddRange(rock.Ground);
            }
            else
            {
                tiles[key] = tile = new RockTile(rock, size switch { 0 => 20, 1 => 200, _ => 1e9 });
                order.Add(tile);
            }
            if (item.Size < solidFrom) continue;
            var bare = new MeshData();
            bare.Positions.AddRange(coarse.Positions);
            bare.Indices.AddRange(coarse.Indices);
            solid.Append(bare.Placed(pos, turn, scale));
        }
        if (solid.Points > 0) Solids.Add(new SolidPart(solid.ToBvh(), surface));
        return order;
    }
}
