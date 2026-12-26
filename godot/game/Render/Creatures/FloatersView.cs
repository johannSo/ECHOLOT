using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Echolot.Game.Render.Post;
using Godot;

namespace Echolot.Game.Render.Creatures;

/// <summary>
/// Draws the floaters of Jupiter (<see cref="Floaters"/>): skin and siphon of the two nearest finely, of the others coarsely,
/// then all tentacles, then the sinkers. They are drawn after the clouds and dim themselves (cloud_haze.gdshaderinc).
/// </summary>
/// <remarks>Six calls, in the order of the browser version: the skin hides what is drawn after it, and a calf in front of the lead animal is already coarse. Drawn first, it would cut a hole into the lead animal behind it.</remarks>
public sealed class FloatersView : IDisposable
{
    private static readonly StringName Time = "uCrTime", Beat = "uBeat", Voice = "uVoice", Player = "uPlayer", Haze = "uCloudHaze";

    /// <summary>Animals that share a mesh.</summary>
    private sealed class Group : IDisposable
    {
        private readonly MultiMesh _multi;
        private readonly FloaterRows _rows;
        private readonly ArrayMesh _mesh;
        public MultiMeshInstance3D Node { get; }

        public Group(string name, ArrayMesh mesh, FloaterRows rows)
        {
            (_mesh, _rows) = (mesh, rows);
            _multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = mesh, InstanceCount = rows.Capacity };
            Node = new MultiMeshInstance3D
            {
                Name = name,
                Multimesh = _multi,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                GIMode = GeometryInstance3D.GIModeEnum.Disabled,
            };
            RenderingServer.InstanceSetIgnoreCulling(Node.GetInstance(), true);
        }

        public void Update()
        {
            var some = _rows.Count > 0;
            if (Node.Visible != some) Node.Visible = some;
            if (!some) return;
            if (_multi.VisibleInstanceCount != _rows.Count) _multi.VisibleInstanceCount = _rows.Count;
            RenderingServer.MultimeshSetBuffer(_multi.GetRid(), _rows.Values);
        }

        public void Dispose()
        {
            if (GodotObject.IsInstanceValid(Node)) Node.Free();
            _multi.Dispose();
            _mesh.Dispose();
        }
    }

    private sealed record Meshes(Floaters Floaters, ArrayMesh Fine, ArrayMesh Coarse, ArrayMesh Strands, ArrayMesh Sinker);

    private readonly ShaderMaterial[] _materials =
    [
        CreatureArt.Material("floater_skin", 1), CreatureArt.Material("floater_siphon", 2), CreatureArt.Material("floater_skin", 3),
        CreatureArt.Material("floater_siphon", 4), CreatureArt.Material("floater_arms", 5), CreatureArt.Material("floater_sinker", 6),
    ];
    private readonly Rid[] _rids;
    private readonly Group _coarse, _fine, _arms;
    private readonly RowInstances _sinkers;

    public Floaters Floaters { get; }
    public Node3D Root { get; } = new() { Name = "floaters", Visible = false };

    private FloatersView(Meshes made, Texture2D detail, Texture2D normal, AirVeil veil)
    {
        Floaters = made.Floaters;
        foreach (var material in _materials)
        {
            material.SetShaderParameter("tDetail", detail);
            material.SetShaderParameter("tNormal", normal);
            veil.Attach(material);
        }
        _rids = [.. _materials.Select(m => m.GetRid())];
        _coarse = new Group("floaters_far", made.Coarse, Floaters.CoarseRows);
        _fine = new Group("floaters_near", made.Fine, Floaters.FineRows);
        _arms = new Group("floater_arms", made.Strands, Floaters.ArmRows);
        made.Coarse.SurfaceSetMaterial(0, _materials[2]);
        made.Coarse.SurfaceSetMaterial(1, _materials[3]);
        made.Fine.SurfaceSetMaterial(0, _materials[0]);
        made.Fine.SurfaceSetMaterial(1, _materials[1]);
        made.Strands.SurfaceSetMaterial(0, _materials[4]);
        var count = Floaters.SinkerRows.Length / 4;
        _materials[5].SetShaderParameter("uBox", (float)Floaters.SinkerBox);
        _sinkers = new RowInstances("sinkers", made.Sinker, _materials[5], count);
        for (var i = 0; i < count; i++) Floaters.SinkerRows.AsSpan(i * 4, 4).CopyTo(_sinkers.Rows.Row(i));
        _sinkers.Rows.Upload();
        _sinkers.Count = count;
        foreach (var node in (ReadOnlySpan<Node3D>)[_coarse.Node, _fine.Node, _arms.Node, _sinkers.Node]) Root.AddChild(node);
    }

    public static async GameTask<FloatersView> Load(FloaterOptions options, AirVeil veil)
    {
        var detail = await CreatureArt.Detail();
        var normal = await CreatureArt.Normal();
        var made = await Assets.Run(() =>
        {
            var floaters = new Floaters(options);
            return new Meshes(floaters, CreatureArt.Mesh(floaters.FineSkin), CreatureArt.Mesh(floaters.CoarseSkin), CreatureArt.Mesh(floaters.Strands), CreatureArt.Mesh(floaters.Sinker));
        });
        return new FloatersView(made, detail, normal, veil);
    }

    /// <summary>Hands the numbers of this frame over.</summary>
    /// <param name="haze">Haze in 1/m and the distance up to which it is drawn; zero without clouds.</param>
    public void Update(Vector2 haze)
    {
        _coarse.Update();
        _fine.Update();
        _arms.Update();
        foreach (var material in _rids)
        {
            RenderingServer.MaterialSetParam(material, Time, (float)Floaters.Time);
            RenderingServer.MaterialSetParam(material, Haze, haze);
        }
        foreach (var material in _rids.AsSpan(0, 5))
        {
            RenderingServer.MaterialSetParam(material, Beat, (float)Floaters.Beat);
            RenderingServer.MaterialSetParam(material, Voice, (float)Floaters.Voice);
        }
        RenderingServer.MaterialSetParam(_rids[5], Player, Floaters.Player.ToGodot());
    }

    public void Dispose()
    {
        Floaters.Dispose();
        _coarse.Dispose();
        _fine.Dispose();
        _arms.Dispose();
        _sinkers.Dispose();
        if (GodotObject.IsInstanceValid(Root)) Root.Free();
        foreach (var material in _materials.AsSpan(0, 5)) material.Dispose();
    }
}
