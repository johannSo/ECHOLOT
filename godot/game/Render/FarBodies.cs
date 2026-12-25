using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Godot;

namespace Echolot.Game.Render;

/// <summary>A picture of its own for one body (Earth, worlds of clouds with their rings).</summary>
public interface IBodyView
{
    Node3D Node { get; }
    /// <summary>May be drawn; until then the plain ball stands in.</summary>
    bool Ready { get; }
    /// <summary>Nothing the present size asks for is still on its way (sharp map, rings). Reference pictures wait for it.</summary>
    bool Complete => Ready;
    /// <summary>Radius of its globe, whose shader darkens the outline with rimOf (globe.gdshaderinc); the atmosphere has to know. 0 = no such globe.</summary>
    double SoftRim { get; }
    /// <summary>In every frame, drawn or not: px = radius of the disc in pixels. Loads what will be needed.</summary>
    void Want(double px);
    /// <summary>Only while drawn. coarse: small enough for a simple mesh.</summary>
    void Update(bool coarse);
}

/// <summary>
/// Port of src/render/bodies.ts: distant bodies as balls. The reference body disappears once its terrain is there.
/// Bodies with a view of their own are added with <see cref="SetView"/>.
/// </summary>
public sealed class FarBodies : IRenderPart, IDisposable
{
    private sealed class Ball(BodyDef body, MeshInstance3D node, ShaderMaterial material)
    {
        public readonly BodyDef Body = body;
        public readonly MeshInstance3D Node = node;
        public readonly ShaderMaterial Material = material;
        public bool Loading, Loaded, Shown;
        public IBodyView? View;
    }

    private static readonly StringName Map = "uMap", Tint = "uTint", ToSun = "uToSun", E = "uE", Lunar = "uLunar", Occ = "uOcc", Parent = "uParent", ParentC = "uParentC";

    private readonly GameCore g;
    private readonly RenderHost _host;
    private readonly List<Ball> _balls = [];

    public FarBodies(GameCore game, RenderHost host)
    {
        g = game;
        _host = host;
        var mesh = FarMesh.Ball(96, 64);
        foreach (var body in Bodies.All)
        {
            if (body.Kind == "star") continue;
            var material = FarMesh.Material("body");
            material.SetShaderParameter(Tint, body.Albedo.ToGodot());
            material.SetShaderParameter(Lunar, body.Kind == "rocky" && body.GeoAlbedo < 0.35 && body.Atmo is null ? 1f : 0f);
            var node = FarMesh.Create("body_" + body.Id, mesh, material);
            host.AddChild(node);
            _balls.Add(new Ball(body, node, material));
        }
    }

    public void SetView(string id, IBodyView view)
    {
        _balls.Find(b => b.Body.Id == id)!.View = view;
        _host.AddChild(view.Node);
    }

    public void Dispose()
    {
        foreach (var b in _balls) (b.View as IDisposable)?.Dispose();
    }

    public bool Ready
    {
        get
        {
            foreach (var b in _balls)
                if (b.Shown && !(b.View?.Complete ?? (b.Loaded || !b.Loading))) return false;
            return true;
        }
    }

    public void FrameDone(double real)
    {
        var w = g.World;
        var fovPx = g.Pipeline.Height / Math.Tan(g.View.Fov * Math.PI / 360);
        var terrain = g.SurfaceReady ? g.SurfaceId : null;
        double r0 = w.Camera.Length, R0 = w.Ref.R;
        // Angle of the horizon below the horizontal, lowered for valleys
        var dip = terrain is null ? 9 : Math.Acos(Math.Min(1, R0 * (R0 < 4e5 ? 0.95 : 0.985) / r0));
        var air = _host.Post.Air;
        air.SoftRim = 0;
        air.BelowHorizon = false;
        air.Strength = 1;
        foreach (var b in _balls)
        {
            var body = b.Body;
            var rel = w.BodyPos(body.Id) - w.Camera;
            var d = rel.Length;
            var px = body.R / d * fovPx;
            var below = dip < 1.5 && Math.Asin(MathX.Clamp(rel.Dot(w.Camera) / (d * r0), -1, 1))
                + Math.Asin(Math.Min(1, body.R * (body.Kind == "gas" ? 2.6 : 1.05) / d)) < -dip;
            if (below && g.Atmos?.Body.Id == body.Id) air.BelowHorizon = true;
            b.Shown = px > 0.8 && terrain != body.Id && !below;
            var own = false;
            if (b.View is { } view)
            {
                view.Want(px);
                own = b.Shown && view.Ready;
                Show(view.Node, own);
                if (own)
                {
                    view.Update(px < 900 && d > body.R * 3);
                    if (g.Atmos?.Body.Id == body.Id) air.SoftRim = view.SoftRim;
                }
            }
            var plain = b.Shown && !own;
            Show(b.Node, plain);
            if (plain) Update(b, px);
        }
    }

    private static void Show(Node3D node, bool visible)
    {
        if (node.Visible != visible) node.Visible = visible;
    }

    private void Update(Ball b, double px)
    {
        var w = g.World;
        var body = b.Body;
        var p = w.BodyPos(body.Id);
        var basis = w.BodyQuat(body.Id).ToGodotBasis();
        float r = (float)body.R, polar = (float)(body.R * (1 - body.Flat));
        b.Node.Transform = new Transform3D(new Basis(basis.X * r, basis.Y * polar, basis.Z * r), (p - w.Camera).ToGodot());
        var toSun = (w.BodyPos("sun") - p).Normalized();
        var e = w.SunE(p);
        b.Material.SetShaderParameter(ToSun, toSun.ToGodot());
        b.Material.SetShaderParameter(E, new Vector3((float)e, (float)(e * 0.985), (float)(e * 0.96)));
        if (body.Parent is { } id && id != "sun")
        {
            var parent = Bodies.Get(id);
            var at = (w.BodyPos(id) - w.Camera).ToGodot();
            var to = w.BodyPos(id) - p;
            var d = to.Length;
            to /= d;
            var phase = 0.5 - 0.5 * to.Dot(toSun);
            var shine = parent.GeoAlbedo * (parent.R / d) * (parent.R / d) * phase;
            var c = parent.Albedo.ToGodot();
            b.Material.SetShaderParameter(Occ, new Vector4(at.X, at.Y, at.Z, (float)parent.R));
            b.Material.SetShaderParameter(Parent, new Vector4((float)to.X, (float)to.Y, (float)to.Z, (float)shine));
            b.Material.SetShaderParameter(ParentC, c * ((float)e / Math.Max(c.X, Math.Max(c.Y, c.Z))));
        }
        if (px > 6 && !b.Loading && b.View is null)
        {
            b.Loading = true;
            Load(b);
        }
    }

    /// <summary>
    /// Factor on the small map. The one of Europa was made before the colours of its terrain were changed: in the browser
    /// version its hue jumps when the terrain takes over. These are the means of both, see the check GlobeMeetsTerrain.
    /// </summary>
    internal static Vector3 MapTint(string id) => id == "europa" ? new Vector3(0.906f, 1.002f, 1.098f) : Vector3.One;

    /// <summary>Bodies without terrain have no small copy of their map.</summary>
    private static string MapOf(BodyDef body) => body.Kind == "rocky" ? "color_lo.webp" : body.Id == "jupiter" ? "color_2k.webp" : "color.webp";

    private async void Load(Ball b)
    {
        try
        {
            var map = await Assets.Texture($"bodies/{b.Body.Id}/{MapOf(b.Body)}", srgb: true);
            b.Material.SetShaderParameter(Map, map);
            b.Material.SetShaderParameter(Tint, MapTint(b.Body.Id));
        }
        catch (Exception e)
        {
            g.Warn("map of " + b.Body.Id, e);
        }
        b.Loaded = true;
    }
}
