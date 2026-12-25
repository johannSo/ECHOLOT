using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Core.World.Sites;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Scenery;

/// <summary>
/// Port of SiteBase in src/entities/sites/common.ts: a place that can be built, taken down and built again.
/// </summary>
/// <remarks>
/// NEW PLACE: a plan in core/World/Sites (everything that is calculated, derived from <see cref="SitePlan"/>), a class here
/// derived from this one, and a line in <see cref="Sites"/>.
/// - Build makes the plan and all meshes on a worker thread (Assets.Run), then hands the plan to <see cref="Adopt"/> and
///   puts nodes below Root. Root has the local axes: X east, Y up, Z south, metres, origin on the ground.
/// - State of the story (open, closed …) belongs into fields of the class, because it has to survive unloading; Apply shows it.
/// - Everything it draws has to be drawn once when the game starts, or the picture stops on the way there: Sites.Init.
/// - Own(…) frees something when the place is taken down. Models from Model(…) are given back by themselves.
/// - Call answers the methods of docs/STORY_HOOKS.md; they may be called before the place is built.
/// </remarks>
public abstract class SiteBase : ISite
{
    /// <summary>From this distance on a place is smaller than a few pixels, in m.</summary>
    private const double Unseen = 8000;

    protected readonly GameCore g;
    private readonly RenderHost _host;
    private readonly List<Collider> _colliders = [];
    private readonly List<RockCircle> _circles = [];
    private readonly List<IDisposable> _own = [];
    private readonly HashSet<string> _models = [];
    private SitePlan? _plan;

    public Place Place { get; }
    public Node3D Root { get; }
    /// <summary>Everything stands and is visible.</summary>
    public bool Ready { get; private set; }
    /// <summary>The terrain it was built for, or null.</summary>
    public Terrain? Terrain { get; private set; }
    public DVec3 Origin => _plan?.Origin ?? DVec3.Zero;
    public DQuat Quat => _plan?.Quat ?? DQuat.Identity;

    protected SiteBase(GameCore game, RenderHost host, string placeId)
    {
        g = game;
        _host = host;
        Place = Places.Get(placeId);
        Root = new Node3D { Name = "Site_" + placeId, Visible = false };
    }

    protected abstract GameTask Build(Terrain terrain);
    /// <summary>Shows the state of the story at once; called when everything stands.</summary>
    protected abstract void Apply();
    public abstract object? Call(string api, params object?[] args);
    /// <summary>Only while the place stands; in Late the camera is fixed and Root is in its place.</summary>
    public virtual void Update(double dt) { }
    public virtual void Late(double dt) { }

    public DVec3? Anchor(string name) => Ready && _plan!.Anchors.TryGetValue(name, out var at) ? _plan.ToWorld(at) : null;

    internal async GameTask Load(Terrain terrain)
    {
        Terrain = terrain;
        await Build(terrain);
        if (g.Terrain == terrain) await Appear();
    }

    /// <summary>
    /// The engine prepares a mesh for drawing when it first becomes visible. From afar, where nobody sees it, the place
    /// therefore appears one mesh per frame. Close by it appears at once: then the picture is dark or has been cut anyway.
    /// </summary>
    private async GameTask Appear()
    {
        if (g.View.Pos.DistanceTo(Origin) < Unseen) return;
        var hidden = Root.FindChildren("*", nameof(GeometryInstance3D), true, false).Cast<GeometryInstance3D>().Where(m => m.Visible).ToList();
        foreach (var m in hidden) m.Visible = false;
        _host.Place(Root, Origin, Quat);
        Root.Visible = true;
        var terrain = Terrain;
        foreach (var m in hidden)
        {
            await Assets.NextFrame();
            if (g.Terrain != terrain) return;
            _host.Place(Root, Origin, Quat);
            m.Visible = true;
        }
    }

    internal void Show()
    {
        Apply();
        _host.Place(Root, Origin, Quat);
        Root.Visible = Ready = true;
    }

    /// <summary>Takes over where the place lies, what is solid and where no rocks may lie.</summary>
    protected void Adopt(SitePlan plan)
    {
        _plan = plan;
        foreach (var part in plan.Solids)
        {
            var collider = new Collider(part.Mesh, plan.Origin, plan.Quat, part.Surface);
            _colliders.Add(collider);
            g.Get<Eva>("eva")?.Colliders.Add(collider);
        }
        if (g.Get<IRocks>("rocks") is not { } rocks) return;
        foreach (var c in plan.Clear) _circles.Add(rocks.Exclude(c.Center, c.Radius));
    }

    /// <summary>Takes everything down. Fields with nodes and materials have to be forgotten by the derived class.</summary>
    public virtual void Clear()
    {
        Ready = Root.Visible = false;
        Terrain = null;
        foreach (var c in _colliders) g.Get<Eva>("eva")?.Colliders.Remove(c);
        foreach (var c in _circles) g.Get<IRocks>("rocks")?.Include(c);
        _colliders.Clear();
        _circles.Clear();
        foreach (var child in Root.GetChildren()) child.Free();
        foreach (var o in _own) o.Dispose();
        _own.Clear();
        foreach (var path in _models) Assets.Release(path);
        _models.Clear();
    }

    protected T Own<T>(T thing) where T : IDisposable
    {
        _own.Add(thing);
        return thing;
    }

    /// <summary>A copy of a model with our materials.</summary>
    protected GameTask<Node3D> Model(string path, Func<string, string?>? own = null)
    {
        _models.Add(path);
        return ModelMaterials.Load(path, own);
    }

    /// <summary>Puts a mesh into the place.</summary>
    protected MeshInstance3D Add(string name, Mesh mesh, bool casts = true)
    {
        var node = new MeshInstance3D { Name = name, Mesh = Own(mesh), CastShadow = casts ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off };
        Root.AddChild(node);
        return node;
    }
}
