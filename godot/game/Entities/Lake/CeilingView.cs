using System.Runtime.InteropServices;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Core.World.Lake;
using Echolot.Core.World.Sites;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Lake;

/// <summary>
/// Draws the ceiling of the lake (class Ceiling of src/entities/dive/ceiling.ts): tiles of ice that <see cref="IceTiles"/>
/// lays around the camera. All tiles of a kind share their meshes; ice_tile.gdshaderinc bends them with the coarse grid of
/// their place, so changing a tile costs two small uploads and no new points.
/// </summary>
public sealed class CeilingView
{
    private const int Cells = IceTile.Points - 1, Low = 3;
    private static readonly string[] Names = ["ceiling", "brinicles", "platelets"];
    private static readonly StringName Tile = "uTile", Shape = "uShape";

    /// <summary>A mesh and the heights it covers.</summary>
    private readonly record struct Part(ArrayMesh Mesh, double From, double To);

    /// <summary>One kind of tile: its three parts and the coarse one; the same again with the hole of the shaft.</summary>
    private sealed record Kind(Part[] Whole, Part[]? Hole);

    private readonly IceTiles _tiles = new();
    private readonly IceTile _shape = new();
    private readonly Kind[] _kinds;
    private readonly Node3D[] _slots;
    private readonly MeshInstance3D[][] _parts;
    /// <summary>Of ceiling and brinicles; empty for the coarse tiles.</summary>
    private readonly MeshInstance3D[][] _casting;
    private readonly float[] _texels = new float[Cells * Cells * 4 * 2];
    private readonly Shapes _shapes;

    private CeilingView(LakeKit kit, Node3D root, LampShadows shadows, Kind[] kinds, RockPictures ice)
    {
        _kinds = kinds;
        _shapes = kit.Keep(new Shapes(_tiles.Count * 2));
        foreach (var kind in kinds)
        {
            foreach (var part in kind.Whole) kit.Keep(part.Mesh);
            foreach (var part in kind.Hole ?? []) kit.Keep(part.Mesh);
        }
        var fine = shadows.Fall(Ice(kit, ice));
        var coarse = Ice(kit, ice);
        coarse.SetShaderParameter(ModelMaterials.Color, new Vector4(0.72f, 0.83f, 0.86f, 1));
        var plates = kit.Material("lake_platelets", -2);
        plates.SetShaderParameter(ModelMaterials.Color, new Vector4(0.62f, 0.78f, 0.84f, 0.4f));
        plates.SetShaderParameter(ModelMaterials.Roughness, 0.16f);
        plates.SetShaderParameter(Shape, _shapes.Texture);
        shadows.Fall(plates);
        var bent = kit.Material("lake_cast_ice");
        bent.SetShaderParameter(Shape, _shapes.Texture);

        _slots = new Node3D[_tiles.Count];
        _parts = new MeshInstance3D[_tiles.Count][];
        _casting = new MeshInstance3D[_tiles.Count][];
        foreach (var slot in _tiles.Full.Concat(_tiles.Coarse))
        {
            var node = _slots[slot.Index] = new Node3D { Name = $"tile_{slot.Index}", Visible = false };
            root.AddChild(node);
            _parts[slot.Index] = slot.Fine
                ? [.. Names.Select((name, i) => LakeKit.Show(node, name, null, i == 2 ? plates : fine))]
                : [LakeKit.Show(node, "low", null, coarse)];
            _casting[slot.Index] = slot.Fine ? [shadows.Cast(_parts[slot.Index][0], own: bent), shadows.Cast(_parts[slot.Index][1], own: bent)] : [];
        }
        _tiles.Shaped += Lay;
    }

    private ShaderMaterial Ice(LakeKit kit, RockPictures pictures)
    {
        var made = kit.Material("lake_ice", pictures);
        made.SetShaderParameter(ModelMaterials.Roughness, 0.62f);
        made.SetShaderParameter(ModelMaterials.Metalness, 0f);
        made.SetShaderParameter(Shape, _shapes.Texture);
        return made;
    }

    public static async GameTask<CeilingView> Load(LakeKit kit, Node3D root, LampShadows shadows)
    {
        var pictures = await RockPictures.Load("props/ice_ceiling_a.glb", Names[0]);
        var kinds = await Assets.Run(() => (Kind[])[Read("props/ice_ceiling_a.glb", false), Read("props/ice_ceiling_b.glb", true)]);
        return new CeilingView(kit, root, shadows, kinds, pictures[0][0]);
    }

    /// <param name="path">The model.</param>
    /// <param name="hole">Also with the hole of the shaft, which comes out in a tile of this kind.</param>
    private static Kind Read(string path, bool hole)
    {
        using var file = new GlbFile(Assets.Bytes(path));
        MeshData[] parts = [.. Names.Select(file.Mesh), IceTile.Low(file)];
        var whole = Array.ConvertAll(parts, Convert);
        if (!hole) return new Kind(whole, null);
        foreach (var part in parts)
        {
            var kept = IceTile.WithHole(part);
            part.Indices.Clear();
            part.Indices.AddRange(kept);
        }
        return new Kind(whole, Array.ConvertAll(parts, Convert));
    }

    private static Part Convert(MeshData mesh)
    {
        var (from, to) = IceTile.Range(mesh);
        return new Part(mesh.ToGodot(), from, to);
    }

    /// <summary>A slot shows another tile now: other meshes, another place, and the large shape there.</summary>
    private void Lay(IceTiles.Slot slot)
    {
        _shape.Shape(slot.I, slot.J);
        _shape.Pack(_texels);
        _shapes.Set(slot.Index * 2, _texels);
        var kind = _kinds[slot.Kind];
        var meshes = slot.Hole ? kind.Hole! : kind.Whole;
        var parts = _parts[slot.Index];
        var numbers = new Vector4(slot.Index * 2, _shape.AtWreck ? 1 : 0, (float)_shape.X, (float)_shape.Z);
        const float half = 31;
        for (var i = 0; i < parts.Length; i++)
        {
            var (mesh, from, to) = meshes[slot.Fine ? i : Low];
            float low = (float)(_shape.Lowest + from) - 0.1f, high = (float)(_shape.Highest + to) + 0.1f;
            var box = new Aabb(new Vector3(-half, low, -half), new Vector3(2 * half, high - low, 2 * half));
            Set(parts[i], mesh, numbers, box);
            if (i < _casting[slot.Index].Length) Set(_casting[slot.Index][i], mesh, numbers, box);
        }
        _slots[slot.Index].Position = slot.Middle.ToGodot();
    }

    private static void Set(MeshInstance3D node, ArrayMesh mesh, Vector4 numbers, Aabb box)
    {
        node.Mesh = mesh;
        node.SetInstanceShaderParameter(Tile, numbers);
        node.CustomAabb = box;
    }

    /// <param name="camera">Local.</param>
    /// <param name="sync">All tiles at once.</param>
    public void Update(in DVec3 camera, bool sync)
    {
        _tiles.Update(camera, sync);
        Hide(_tiles.Full);
        Hide(_tiles.Coarse);
    }

    private void Hide(IceTiles.Slot[] slots)
    {
        foreach (var slot in slots)
        {
            var node = _slots[slot.Index];
            if (node.Visible != slot.Visible) node.Visible = slot.Visible;
        }
    }

    /// <summary>The grids of all slots, two layers each.</summary>
    private sealed class Shapes : IDisposable
    {
        private Rid _texture;

        public Texture2DArrayRD Texture { get; } = new();

        public Shapes(int layers)
        {
            _texture = GroundTextures.Create(Cells, Cells, layers, RenderingDevice.DataFormat.R32G32B32A32Sfloat);
            if (_texture.IsValid) Texture.TextureRdRid = _texture;
        }

        public void Set(int layer, float[] texels)
        {
            if (!_texture.IsValid) return;
            var one = texels.Length / 2;
            GroundTextures.Rd!.TextureUpdate(_texture, (uint)layer, MemoryMarshal.AsBytes(texels.AsSpan(0, one)));
            GroundTextures.Rd!.TextureUpdate(_texture, (uint)layer + 1, MemoryMarshal.AsBytes(texels.AsSpan(one)));
        }

        public void Dispose() => GroundTextures.Free(Texture, ref _texture);
    }
}
