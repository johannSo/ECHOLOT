using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Echolot.Game.Render;
using Echolot.Game.Render.Creatures;
using Godot;

namespace Echolot.Game.Entities.Lake;

/// <summary>Draws the ice grazers of Europa (src/entities/creatures/eur_grazer.ts): the nearest finely, the others coarsely.</summary>
public sealed class GrazersView
{
    /// <summary>Numbers per animal: three rows of a transform, then INSTANCE_CUSTOM.</summary>
    private const int Floats = 16;

    /// <summary>Animals that share a mesh. A group may be drawn twice: first only its depth, so that its own far side stays hidden.</summary>
    private sealed class Group
    {
        private readonly EuropaGrazers.Shown _shown;
        private readonly MultiMesh _multi;
        private readonly MultiMeshInstance3D[] _nodes;
        private readonly float[] _values;
        private readonly int _capacity;

        public Group(LakeKit kit, Node3D root, string name, ArrayMesh mesh, EuropaGrazers.Shown shown, params ShaderMaterial[] materials)
        {
            _shown = shown;
            _capacity = shown.Values.Length / EuropaGrazers.Stride;
            _values = new float[_capacity * Floats];
            _multi = kit.Keep(new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = mesh, InstanceCount = _capacity });
            _nodes = Array.ConvertAll(materials, material => LakeKit.Settle(new MultiMeshInstance3D { Name = name, Multimesh = _multi, MaterialOverride = material, Visible = false }));
            foreach (var node in _nodes) root.AddChild(node);
        }

        public void Update(in Aabb box)
        {
            var some = _shown.Count > 0;
            foreach (var node in _nodes)
            {
                if (node.Visible != some) node.Visible = some;
                if (some) node.CustomAabb = box;
            }
            if (!some) return;
            for (var i = 0; i < _shown.Count; i++)
            {
                var from = _shown.Values.AsSpan(i * EuropaGrazers.Stride, EuropaGrazers.Stride);
                var to = _values.AsSpan(i * Floats, Floats);
                for (var row = 0; row < 3; row++) for (var column = 0; column < 4; column++) to[row * 4 + column] = from[column * 4 + row];
                from[16..].CopyTo(to[12..]);
            }
            if (_multi.VisibleInstanceCount != _shown.Count) _multi.VisibleInstanceCount = _shown.Count;
            RenderingServer.MultimeshSetBuffer(_multi.GetRid(), _values);
        }

        /// <summary>For preparing the shaders.</summary>
        public void ShowAll()
        {
            _multi.VisibleInstanceCount = _capacity;
            // Without a box the engine draws nothing as long as all transforms are zero.
            foreach (var node in _nodes) node.CustomAabb = LakeKit.Around;
        }
    }

    private readonly Node3D _root;
    private readonly Group[] _groups;

    private GrazersView(LakeKit kit, Node3D root, Dive dive, ArrayMesh[] meshes, Texture2D detail, Texture2D normal)
    {
        foreach (var mesh in meshes) kit.Keep(mesh);
        _root = new Node3D { Name = "grazers", Position = new Vector3((float)DiveLayout.Graze.X, (float)dive.GrazeY, (float)DiveLayout.Graze.Z) };
        root.AddChild(_root);
        ShaderMaterial Of(string shader, int priority)
        {
            var material = kit.Material(shader, priority);
            material.SetShaderParameter("tDetail", detail);
            material.SetShaderParameter("tNormal", normal);
            return material;
        }
        var flock = dive.Grazers;
        var gut = Of("grazer_gut", 0);
        _groups =
        [
            new Group(kit, _root, "near", meshes[0], flock.Near, Of("grazer_depth", 1), Of("grazer_shell", 3)),
            new Group(kit, _root, "near_guts", meshes[1], flock.NearGuts, gut),
            new Group(kit, _root, "far", meshes[2], flock.Far, Of("grazer_shell", 2)),
            new Group(kit, _root, "far_guts", meshes[3], flock.FarGuts, gut),
        ];
    }

    public static async GameTask<GrazersView> Load(LakeKit kit, Node3D root, Dive dive)
    {
        var detail = await CreatureArt.Detail();
        var normal = await CreatureArt.Normal();
        var fine = await CreatureArt.Geometries("creatures/eur_grazer_hi.glb");
        var coarse = await CreatureArt.Geometries("creatures/eur_grazer_lo.glb");
        var meshes = await Assets.Run(() => (ArrayMesh[])[CreatureArt.Mesh(fine["body"]), CreatureArt.Mesh(fine["gut"]), CreatureArt.Mesh(coarse["body"]), CreatureArt.Mesh(coarse["gut"])]);
        return new GrazersView(kit, root, dive, meshes, detail, normal);
    }

    public void Update(Dive dive)
    {
        if (_root.Visible != dive.GrazersShown) _root.Visible = dive.GrazersShown;
        if (!dive.GrazersShown) return;
        var reach = Vector3.One * (float)dive.Grazers.Reach;
        var box = new Aabb(-reach, reach * 2);
        foreach (var group in _groups) group.Update(box);
    }

    public void ShowAll()
    {
        foreach (var group in _groups) group.ShowAll();
    }
}
