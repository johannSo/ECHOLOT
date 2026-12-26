using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Core.World.Sites;
using Echolot.Game.Render;
using Echolot.Game.Render.Creatures;
using Godot;

namespace Echolot.Game.Entities.Scenery;

/// <summary>
/// Port of src/entities/sites/ligeia.ts, the part that draws: a sea of methane as smooth as a mirror at a flat shore of
/// pebbles of ice, with the film drifters on it. What is calculated is in <see cref="LigeiaPlan"/> and <see cref="LigeiaLife"/>.
/// </summary>
public sealed class Ligeia(GameCore game, RenderHost host) : SiteBase(game, host, "ligeia")
{
    private const string Cobbles = "props/titan_cobbles.glb";
    /// <summary>Order among transparent things.</summary>
    private const int SeaOrder = 7, FilmOrder = 8;
    private static readonly StringName Seconds = "uT", Beat = "uBeat", Film = "uF", WindName = "uWd";

    private readonly LigeiaLife _life = new(game);
    private LigeiaPlan? _plan;
    private TitanFilm? _film;
    private TitanFilmView? _view;
    private SkyPicture? _sky;
    private ShaderMaterial? _sea;

    /// <summary>Everything made on the thread.</summary>
    private sealed record Parts(LigeiaPlan Plan, ArrayMesh Sea, ArrayMesh[] Pebbles, TitanFilm Film, ArrayMesh Sheet, SkyPicture Sky);

    private static Parts Make(HeightField shared, Place place, DVec3 sun, DVec3 light)
    {
        using var pebbles = new GlbFile(Assets.Bytes(Cobbles));
        var plan = new LigeiaPlan(place, shared.Fork(), pebbles);
        var sea = plan.Sea.Mesh;
        foreach (var depth in plan.Sea.Depth) sea.Uvs.AddRange([depth, 0]);   // the shader reads the depth in UV.x
        var film = new TitanFilm(LigeiaPlan.FilmOptions);
        var sky = new SkyPicture(new SkyMap(new Atmosphere(Bodies.Get(place.Body))), plan.Origin, plan.Quat, sun, light);
        return new Parts(plan, sea.ToGodot(), [.. plan.Pebbles.Select(t => t.Rock.Mesh.ToGodot(custom0: t.Rock.Ground))], film, CreatureArt.Mesh(film.Sheet), sky);
    }

    /// <summary>Draws every kind of material of this place once, with points of the same make-up.</summary>
    internal static GameTask Prepare(RenderHost host) => WarmUp.Draw(host,
        WarmUp.Sample("methane", normals: false), WarmUp.Sample("site_rock", custom: 1, casts: true), WarmUp.Sample("titan_film", uvs: false, many: true));

    protected override async GameTask Build(Terrain terrain)
    {
        // Loading of the files starts now and goes on beside the calculation.
        var stones = RockPictures.Load(Cobbles, (string?)null);
        var pictures = TitanFilmView.Pictures();
        var (sun, light) = (g.World.SunDir, g.Light.SunRaw);
        var parts = await Assets.Run(() => Make(terrain.Tree.Field, Place, sun, light));
        Adopt(parts.Plan);
        _sky = Own(parts.Sky);
        AddSea(parts);
        var stone = (await stones)[0][0];
        // Meanwhile somewhere else: the loader takes everything down again.
        if (g.Terrain != terrain) return;
        AddRocks("Pebbles", parts.Plan.Pebbles, parts.Pebbles, RockMaterial(terrain, "site_rock", LigeiaPlan.PebbleLook, stone));
        await Assets.NextFrame();
        _film = Own(parts.Film);
        _view = Own(new TitanFilmView(parts.Film, parts.Sheet, await pictures, FilmOrder));
        Root.AddChild(_view.Node);
        _plan = parts.Plan;
        _life.Start(_plan);
    }

    private void AddSea(Parts parts)
    {
        _sea = Own(new ShaderMaterial { Shader = ModelMaterials.Shader("methane"), RenderPriority = SeaOrder });
        _sea.SetShaderParameter("uSw", Array.ConvertAll(LigeiaPlan.Swell, s => new Vector4((float)s.DirX, (float)s.DirZ, (float)s.Length, (float)s.Amp)));
        _sea.SetShaderParameter("uSp", Array.ConvertAll(LigeiaPlan.Swell, s => (float)s.Speed));
        _sea.SetShaderParameter("uSt", Array.ConvertAll(LigeiaPlan.StormWaves, w => new Vector4((float)w.Angle, (float)w.Length, (float)w.Height, (float)w.Speed)));
        _sea.SetShaderParameter(Film, new Vector3((float)LigeiaPlan.FilmX, (float)LigeiaPlan.FilmZ, 0));
        parts.Sky.Apply(_sea);
        Add("LigeiaMare", parts.Sea, casts: false).MaterialOverride = _sea;
    }

    public override void Clear()
    {
        _life.Clear();
        _plan = null;
        _film = null;
        _view = null;
        _sky = null;
        _sea = null;
        base.Clear();
    }

    /// <summary>free(pos, r): is the place within r free of large blocks? measure(on): film and methane ripple with the beat.</summary>
    public override object? Call(string api, params object?[] args)
    {
        switch (api)
        {
            case "free":
                return _plan?.Free((DVec3)args[0]!, System.Convert.ToDouble(args[1]));
            case "measure":
                _life.Measures = args is [true, ..];
                break;
        }
        return null;
    }

    protected override void Apply() { }

    public override void Late(double dt)
    {
        _sky!.Update(g.World.SunDir, g.Light.SunRaw);
        var front = g.Get<Storm>("storm")?.Look is { } storm ? new GustFront(storm.W, storm.Ahead, storm.Strength) : new GustFront(DVec3.UnitX, 1e4, 0);
        _life.Late(dt, _plan!, _film!, front);

        var sea = _sea!.GetRid();
        RenderingServer.MaterialSetParam(sea, Seconds, (float)_life.Context.Time);
        RenderingServer.MaterialSetParam(sea, Beat, (float)_life.Phase);
        RenderingServer.MaterialSetParam(sea, Film, new Vector3((float)LigeiaPlan.FilmX, (float)LigeiaPlan.FilmZ, (float)_life.Ripples));
        RenderingServer.MaterialSetParam(sea, WindName, new Vector2((float)_life.Wind.X, (float)_life.Wind.Z));

        var node = _view!.Node;
        node.Visible = _life.FilmVisible;
        node.Position = new Vector3((float)LigeiaPlan.FilmX, (float)_life.FilmY, (float)LigeiaPlan.FilmZ);
        if (_life.FilmVisible) _view.Update(_sky.At(_life.Azimuth, 0.9), _sky.At(_life.Azimuth, 0.05));
    }
}
