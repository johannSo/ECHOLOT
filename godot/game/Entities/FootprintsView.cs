using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities;

/// <summary>Draws the system "footprints": prints of the boots, dust and the thin beams of the jets (src/entities/footprints.ts).</summary>
public sealed class FootprintsView : IRenderPart
{
    private static readonly StringName T = "uT", Gravity = "uGravity", Drag = "uDrag", Top = "uTop", Wind = "uWind", Grain = "uGrain";

    private readonly GameCore g;
    private readonly RenderHost _host;
    private readonly Footprints _prints;
    private readonly RingTexture _dustRows = new(Footprints.MaxDust);
    private readonly ShaderMaterial _dust = new() { Shader = ModelMaterials.Shader("boot_dust"), RenderPriority = 30 };
    private readonly MeshInstance3D _dustNode;
    private BootPrints? _boots;
    private int _count = -1;
    private DVec3 _churned = new(-1, 0, 0);

    public FootprintsView(GameCore game, RenderHost host, Footprints prints)
    {
        (g, _host, _prints) = (game, host, prints);
        _dust.SetShaderParameter("uRing", _dustRows.Texture);
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = new Vector3[Footprints.MaxDust];
        var points = new ArrayMesh();
        points.AddSurfaceFromArrays(Mesh.PrimitiveType.Points, arrays);
        _dustNode = new MeshInstance3D
        {
            Name = "BootDust", Mesh = points, MaterialOverride = _dust, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(-Vector3.One * 60, Vector3.One * 120),
        };
        host.AddChild(_dustNode);
        LoadPrints();
    }

    private async void LoadPrints()
    {
        try
        {
            var relief = await BootPrints.Relief();
            _boots = new BootPrints("BootPrints", Footprints.MaxPrints, relief);
            _host.AddChild(_boots.Node);
            // The prints themselves are drawn by Sites.Init already, with the same material.
            await WarmUp.Draw(_host, (Node3D)_dustNode.Duplicate());
        }
        catch (Exception e)
        {
            g.Warn("boot prints", e); // stays without them
        }
    }

    void IRenderPart.FrameDone(double real)
    {
        if (_boots is not null) DrawPrints(_boots);
        if (_dustNode.Visible != _prints.DustVisible) _dustNode.Visible = _prints.DustVisible;
        if (_prints.DustVisible) DrawDust();
    }

    private void DrawPrints(BootPrints boots)
    {
        if (boots.Node.Visible != _prints.PrintsVisible) boots.Node.Visible = _prints.PrintsVisible;
        if (!_prints.PrintsVisible) return;
        if (_churned != _prints.ChurnColor)
        {
            _churned = _prints.ChurnColor;
            boots.SetGround(Looks.Get(g.World.Ref.Style), _churned);
        }
        var ring = _prints.Prints;
        for (var k = 0; k < ring.Changed; k++)
        {
            var i = (ring.ChangedFrom + k) % ring.Capacity;
            Span<float> from = ring.Row(i), to = boots.Rows.Row(i);
            from[..3].CopyTo(to);
            to[3] = from[9];
            from.Slice(3, 3).CopyTo(to[4..]);
            to[7] = from[10];
            from.Slice(6, 3).CopyTo(to[8..]);
            to[11] = from[11];
            to[12] = from[12];
        }
        if (ring.Changed > 0) boots.Rows.Upload();
        ring.Uploaded();
        // The anchor follows the figure after 2 km.
        if (_count != _prints.Count) boots.SetCount(_count = _prints.Count, 2100);
        boots.SetTime(g.Time);
        _host.Place(boots.Node, _prints.PrintAnchor);
    }

    private void DrawDust()
    {
        var ring = _prints.Dust;
        for (var k = 0; k < ring.Changed; k++)
        {
            var i = (ring.ChangedFrom + k) % ring.Capacity;
            Span<float> from = ring.Row(i), to = _dustRows.Row(i);
            from[..3].CopyTo(to);
            to[3] = from[6];
            from.Slice(3, 3).CopyTo(to[4..]);
            to[7] = from[7];
            to[8] = from[8];
            to[9] = from[9];
            to[10] = from[10];
            to[11] = from[11];
            to[12] = from[12];
            to[13] = from[13];
        }
        if (ring.Changed > 0) _dustRows.Upload();
        ring.Uploaded();
        var material = _dust.GetRid();
        RenderingServer.MaterialSetParam(material, T, (float)(g.Time % 4096));
        RenderingServer.MaterialSetParam(material, Gravity, (float)(g.Get<Eva>("eva")?.Grav ?? 1.6));
        RenderingServer.MaterialSetParam(material, Drag, (float)_prints.Drag);
        RenderingServer.MaterialSetParam(material, Top, _prints.DustAnchor.Normalized().ToGodot());
        RenderingServer.MaterialSetParam(material, Wind, _prints.Wind.ToGodot());
        RenderingServer.MaterialSetParam(material, Grain, _prints.DustColor.ToGodot());
        _host.Place(_dustNode, _prints.DustAnchor);
    }
}
