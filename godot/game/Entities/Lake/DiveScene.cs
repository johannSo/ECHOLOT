using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World.Lake;
using Echolot.Game.Render;
using Echolot.Game.Render.Post;
using Godot;

namespace Echolot.Game.Entities.Lake;

/// <summary>
/// The picture of the dive under the ice of Europa (the drawing half of src/game/dive.ts). <see cref="Dive"/> tells it when to
/// come and go; in every frame it reads what the dive has calculated.
/// </summary>
/// <remarks>
/// The lake is a world of its own: its things are in a layer that only the camera of the dive sees, and of the stages between
/// scene and picture only the water runs. Everything is made in Load and freed in Unload or at the end of the session.
/// </remarks>
public sealed class DiveScene : IDiveScene, IRenderPart, IDisposable
{
    /// <summary>Frames during which everything is drawn behind the black picture.</summary>
    private const int WarmFrames = 4;

    /// <summary>The parts of the picture while the lake is loaded.</summary>
    private sealed record Parts(LakeKit Kit, Node3D Lake, Node3D AtCamera, LampShadows Shadows, CeilingView Ceiling, BedView Bed, ShaftView Shaft, WreckView Wreck, GrazersView Grazers,
        CapsuleView Capsule, FriendCapsules? Friends, SingersView Singers, SnowView Snow);

    private readonly GameCore g;
    private readonly RenderHost _host;
    private readonly Dive _dive;
    private readonly WaterStage _water;
    /// <summary>Headlights of the others. The surfaces bring their weakening along, so it comes after the water.</summary>
    private readonly FriendLampStage _friendLamps;
    private CabinScreens? _screens;
    private Parts? _parts;
    private LakeKit? _loading;
    private DivePhase _phase;
    private uint _mask;
    private bool _shown, _warming, _loaded;

    public bool Ready => !_dive.Active || (_loaded && !_warming && _screens!.Layouts >= CapsulePages.Count);
    /// <summary>For checks.</summary>
    internal CabinScreens? Screens => _screens;

    public DiveScene(GameCore game, RenderHost host, Dive dive)
    {
        (g, _host, _dive) = (game, host, dive);
        _water = new WaterStage(game);
        host.Post.AddStage(WaterStage.Order, _water);
        _friendLamps = new FriendLampStage(game, () => (game.Crew?.Capsules as Capsules)?.Lamps);
        host.Post.AddStage(WaterStage.Order + 1, _friendLamps);
    }

    // ---------- Coming and going ----------

    public async GameTask Load()
    {
        Unload();
        _screens ??= new CabinScreens(_host);
        var kit = _loading = new LakeKit(_host);
        try
        {
            var lake = kit.Root(new Node3D { Name = "lake" });
            var near = kit.Root(new Node3D { Name = "lake_at_camera" });
            var density = LakeSnow.Density(g.Settings.Quality);
            var shadows = kit.Keep(new LampShadows(kit, _host));
            var ceiling = await CeilingView.Load(kit, lake, shadows);
            var bed = await BedView.Load(kit, lake, shadows);
            var shaft = await ShaftView.Load(kit, lake, shadows, _dive.Ice);
            var wreck = await WreckView.Load(kit, lake, shadows, _dive.Ice, _dive.Wreck);
            var grazers = await GrazersView.Load(kit, lake, _dive);
            var capsule = await CapsuleView.Load(kit, _host, _screens);
            var friends = g.Crew is { } crew ? new FriendCapsules(kit, _host, capsule.Outside, shadows, crew.Me) : null;
            var singers = await SingersView.Load(kit, near, _dive.Singers.Swim.Bodies.Length, (int)MathX.Round(170 * density));
            var clouds = await Assets.Run(() => LakeSnow.Clouds(density));
            _parts = new Parts(kit, lake, near, shadows, ceiling, bed, shaft, wreck, grazers, capsule, friends, singers, new SnowView(kit, near, clouds));
            _loaded = true;
        }
        catch
        {
            kit.Dispose();
            throw;
        }
        finally
        {
            _loading = null;
        }
    }

    public void Unload()
    {
        Show(false);
        _loaded = false;
        _parts?.Kit.Dispose();
        _parts = null;
    }

    public void Show(bool on)
    {
        if (on == _shown || (on && _parts is null)) return;
        _shown = on;
        // Or Jupiter would stand in the lake.
        if (_host.IsInsideTree()) FarMesh.CullAll(_host.GetTree(), on);
        _phase = DivePhase.Off;
        _parts!.Lake.Visible = on;
        _parts.AtCamera.Visible = on;
        (_water.Dive, _water.Lake) = on ? (_dive, _parts.Kit.Rows) : (null, null);
        (_host.Post.Only, _host.Post.AndThen) = on ? (_water, _friendLamps) : (null, null);
        _parts.Shadows.Begin(on ? g.Settings.Quality : null);
        if (on)
        {
            _mask = _host.Camera.CullMask;
            _host.Camera.CullMask = LakeKit.Layer;
            return;
        }
        _host.Camera.CullMask = _mask;
        _parts.Capsule.Hide();
        _warming = false;
    }

    /// <summary>
    /// The engine compiles a shader when something with it is drawn for the first time. So everything is drawn now, wherever
    /// it stands: also what is out of sight, far away, or comes only later.
    /// </summary>
    public async GameTask Warm()
    {
        if (_parts is null) return;
        _warming = true;
        Cull(false);
        for (var i = 0; i < WarmFrames && _shown; i++) await Assets.NextFrame();
        if (_parts is not null) Cull(true);
        _warming = false;
        // Tiles are only laid anew when the phase changes: those shown for the warm-up alone have to go again.
        _phase = DivePhase.Off;
        // The meter has seen everything at once until now.
        if (_shown) g.Pipeline.ResetExposure = true;
    }

    private IEnumerable<GeometryInstance3D> Things()
    {
        foreach (var root in _host.GetChildren())
        {
            if (root is not Node3D) continue;
            foreach (var node in root.FindChildren("*", nameof(GeometryInstance3D), true, false))
                if (node is GeometryInstance3D { Layers: LakeKit.Layer or LampShadows.Layer } thing) yield return thing;
        }
    }

    private void Cull(bool on)
    {
        foreach (var thing in Things()) RenderingServer.InstanceSetIgnoreCulling(thing.GetInstance(), !on);
    }

    private void ShowAll()
    {
        _parts!.Grazers.ShowAll();
        _parts.Singers.ShowAll();
        foreach (var thing in Things())
            for (Node3D? node = thing; node is not null && node != _host; node = node.GetParent() as Node3D) node.Visible = true;
    }

    // ---------- Every frame ----------

    public void FrameDone(double real)
    {
        if (!_shown || _parts is not { } p) return;
        // The lake has no sun. Its shadows are not needed either.
        _host.Sun.Visible = false;
        var camera = _dive.Water.Camera;
        var water = _dive.Phase == DivePhase.Water;

        var rows = p.Kit.Rows;
        rows.Fill(_dive.Water);
        rows.Light(LakeRows.Glow, _dive.Glow, true);
        rows.Light(LakeRows.Stern, _dive.Stern, true);
        rows.Light(LakeRows.Wreck, _dive.Wreck.Light, true);
        p.Capsule.Light(rows, _dive);
        p.Kit.Upload();

        _host.Place(p.Lake, new DVec3(0, DiveLayout.RY, 0));
        p.AtCamera.Position = _host.Shift.ToGodot();
        if (_dive.Phase != _phase)
        {
            // The way down and the way up begin in the shaft: everything around its lower end has to be there at once.
            _phase = _dive.Phase;
            if (!water) p.Ceiling.Update(_dive.Local, true);
        }
        if (water) p.Ceiling.Update(camera, false);
        p.Bed.Update(camera, water, false);
        p.Shaft.Update(_dive);
        p.Wreck.Update(_dive);
        p.Grazers.Update(_dive);
        p.Singers.Update(_dive);
        p.Snow.Update(_dive, g.Pipeline.Height, g.View.Fov);
        p.Capsule.Update(_dive);
        if (g.Crew?.Capsules is Capsules capsules) p.Friends?.Update(capsules);
        p.Shadows.Update(g.Lamps);
        if (_dive.View == "inside") _screens!.Update(g.Paused ? 0 : real, _dive);
        if (_warming) ShowAll();
    }

    public void Dispose()
    {
        _loading?.Dispose();
        Unload();
    }
}
