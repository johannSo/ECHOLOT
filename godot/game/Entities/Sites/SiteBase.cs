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
/// - Everything it draws has to be drawn once when the game starts, or the picture stops on the way there: a static Prepare
///   with WarmUp.Sample for every shader and make of points, called by Sites.Init.
/// - Rocks: SitePlan.Rocks and OnRock in the plan, <see cref="RockMaterial"/> and <see cref="AddRocks"/> here.
/// - Broken ice: IceMesh and IceLook in the plan, <see cref="IceMaterial"/> and <see cref="AddIce"/> here.
/// - Own(…) frees something when the place is taken down. Models from Model(…) are given back by themselves.
/// - Call answers the methods of docs/STORY_HOOKS.md; they may be called before the place is built.
/// </remarks>
public abstract class SiteBase : ISite
{
    /// <summary>From this distance on a place is smaller than a few pixels, in m.</summary>
    private const double Unseen = 8000;
    private static readonly StringName CastWithin = "uCastWithin", CastBeyond = "uCastBeyond";

    protected readonly GameCore g;
    protected RenderHost Host { get; }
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
    /// <summary>How open the sky is at the player, 0…1; caves close it.</summary>
    public virtual double Indoor => 1;
    public DVec3 Origin => _plan?.Origin ?? DVec3.Zero;
    public DQuat Quat => _plan?.Quat ?? DQuat.Identity;

    protected SiteBase(GameCore game, RenderHost host, string placeId)
    {
        g = game;
        Host = host;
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
        Host.Place(Root, Origin, Quat);
        Root.Visible = true;
        var terrain = Terrain;
        foreach (var m in hidden)
        {
            await Assets.NextFrame();
            if (g.Terrain != terrain) return;
            Host.Place(Root, Origin, Quat);
            m.Visible = true;
        }
    }

    internal void Show()
    {
        Apply();
        Host.Place(Root, Origin, Quat);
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

    /// <summary>Whether one of the obstacles of the plan is there; all are at first.</summary>
    protected void SetSolid(SolidPart part, bool on)
    {
        var i = _plan?.Solids.IndexOf(part) ?? -1;
        if (i < 0 || g.Get<Eva>("eva") is not { } eva) return;
        eva.Colliders.Remove(_colliders[i]);
        if (on) eva.Colliders.Add(_colliders[i]);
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

    /// <summary>Material for rocks of this place (rockMaterial in common.ts).</summary>
    /// <param name="terrain">Gives colour and look of the ground.</param>
    /// <param name="shader">One of site_rock*.gdshader.</param>
    /// <param name="look">Between the pictures and the ground.</param>
    /// <param name="pictures">Of the model.</param>
    protected ShaderMaterial RockMaterial(Terrain terrain, string shader, SiteRockLook look, RockPictures pictures)
    {
        var made = Own(new ShaderMaterial { Shader = ModelMaterials.Shader(shader) });
        terrain.Materials.ApplyLook(made);
        GroundMaterials.Set(made, look.Uniforms(terrain.Look));
        made.SetShaderParameter("uTintA", terrain.Look.TintA.ToGodot());
        made.SetShaderParameter("uTintB", terrain.Look.TintB.ToGodot());
        made.SetShaderParameter("uCol", pictures.Color);
        made.SetShaderParameter("uNor", pictures.Normal);
        if (pictures.Orm is { } orm) made.SetShaderParameter("uOrm", orm);
        return made;
    }

    /// <summary>The tiles of loose rocks from SitePlan.Rocks. Small ones cast shadows only into the finer maps.</summary>
    /// <param name="name">Of the nodes.</param>
    /// <param name="tiles">From the plan.</param>
    /// <param name="meshes">The same as meshes of the engine, made on the thread.</param>
    /// <param name="material">For all of them.</param>
    protected void AddRocks(string name, IReadOnlyList<RockTile> tiles, ArrayMesh[] meshes, ShaderMaterial material)
    {
        for (var i = 0; i < meshes.Length; i++)
        {
            var node = Add(name + i, meshes[i]);
            node.MaterialOverride = material;
            node.SetInstanceShaderParameter(CastWithin, (float)tiles[i].CastsWithin);
        }
    }

    /// <summary>Material for broken ice (iceMaterial in icekit.ts).</summary>
    protected ShaderMaterial IceMaterial(Terrain terrain, IceLook look)
    {
        var made = GrainMaterial(terrain, "site_ice");
        GroundMaterials.Set(made, look.Uniforms());
        return made;
    }

    /// <summary>A material with a shader of its own that uses the grain of the ground and the size of a pixel.</summary>
    protected ShaderMaterial GrainMaterial(Terrain terrain, string shader)
    {
        var made = new ShaderMaterial { Shader = ModelMaterials.Shader(shader) };
        terrain.Materials.ApplyGrain(made);
        terrain.Materials.Follow(made);
        Own(new Undo(() =>
        {
            terrain.Materials.Unfollow(made);
            made.Dispose();
        }));
        return made;
    }

    /// <summary>Blocks of ice (IceMesh.Mesh with its Edges, made on the thread).</summary>
    /// <param name="name">Of the node.</param>
    /// <param name="mesh">The blocks.</param>
    /// <param name="material">From <see cref="IceMaterial"/>.</param>
    /// <param name="casts">Casts shadows.</param>
    /// <param name="beyond">Only into shadow maps with at least this half width in m: what is far away is not in the finer ones.</param>
    protected void AddIce(string name, ArrayMesh mesh, ShaderMaterial material, bool casts = true, double beyond = 0)
    {
        var node = Add(name, mesh, casts);
        node.MaterialOverride = material;
        if (beyond > 0) node.SetInstanceShaderParameter(CastBeyond, (float)beyond);
    }

    /// <summary>Puts a mesh into the place.</summary>
    protected MeshInstance3D Add(string name, Mesh mesh, bool casts = true)
    {
        var node = new MeshInstance3D { Name = name, Mesh = Own(mesh), CastShadow = casts ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off };
        Root.AddChild(node);
        return node;
    }

    /// <summary>For Own: something to be done when the place is taken down.</summary>
    protected sealed class Undo(Action action) : IDisposable
    {
        public void Dispose() => action();
    }
}
