using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Core.World.Sites;
using Echolot.Game.Entities.Ship;
using Echolot.Game.Render;
using Echolot.Game.Render.Creatures;
using Godot;

namespace Echolot.Game.Entities.Scenery;

/// <summary>
/// Port of src/entities/sites/triton_feld.ts, the part that draws: a lake of clear nitrogen ice on Triton with the choir of
/// light below it and Neptune mirrored in it, floes at its shore, and the knocker. What is calculated is in
/// <see cref="TritonFeldPlan"/> and <see cref="TritonFeldLife"/>.
/// </summary>
public sealed class TritonFeld(GameCore game, RenderHost host) : SiteBase(game, host, "triton_feld")
{
    private const string Knocker = "props/knocker.glb";
    /// <summary>Order of the choir among transparent things.</summary>
    private const int ChoirOrder = 3;
    /// <summary>The shader has room for so many blocks with a wreath of frost.</summary>
    private const int Wreaths = 12;
    private static readonly StringName Hit = "uHit", Soft = "uSoft", Neptune = "uNep", NeptuneColor = "uNepCol", Haze = "uHz";

    /// <summary>A clip of the knocker, set by hand: it has one track, and a player would only cost time.</summary>
    private sealed class Clip(Animation animation, Node3D node)
    {
        private readonly bool _turns = animation.TrackGetType(0) == Animation.TrackType.Rotation3D;
        private readonly Transform3D _rest = node.Transform;
        private double? _shown;

        /// <param name="time">Seconds, null = at rest.</param>
        public void Show(double? time)
        {
            if (time == _shown) return;
            _shown = time;
            if (time is not { } t) node.Transform = _rest;
            else if (_turns) node.Quaternion = animation.RotationTrackInterpolate(0, t);
            else node.Position = animation.PositionTrackInterpolate(0, t);
        }
    }

    private readonly TritonFeldLife _life = new(game);
    private TritonFeldPlan? _plan;
    private TriChoir? _choir;
    private TriChoirView? _view;
    private ShaderMaterial? _ice;
    private Node3D? _knocker;
    private Clip? _hammer, _switch;
    private Glow? _indicator;

    /// <summary>Everything made on the thread.</summary>
    private sealed record Parts(TritonFeldPlan Plan, ArrayMesh Ice, ArrayMesh Blocks, TriChoir Choir, TriChoirView.Parts ChoirParts);

    private static Parts Make(HeightField shared, Place place, DVec3 neptune)
    {
        using var knocker = new GlbFile(Assets.Bytes(Knocker));
        var plan = new TritonFeldPlan(place, shared.Fork(), knocker, neptune);
        var choir = plan.MakeChoir();
        return new Parts(plan, plan.Ice.ToGodot(), plan.Blocks.Mesh.ToGodot(custom0: plan.Blocks.Edges), choir, TriChoirView.Parts.Of(choir));
    }

    /// <summary>Draws every kind of material of this place once, with points of the same make-up.</summary>
    internal static async GameTask Prepare(RenderHost host)
    {
        var knocker = await ModelMaterials.Load(Knocker);
        knocker.FindChild("collider_knocker", true, false)?.Free();
        await WarmUp.Draw(host, knocker, WarmUp.Sample("site_clear_ice", uvs: false, normals: false), WarmUp.Sample("site_ice", custom: 1, uvs: false, casts: true),
            WarmUp.Sample("choir_far", uvs: false, normals: false, many: true), WarmUp.Sample("choir_near", custom: 2, uvs: false, normals: false, many: true));
        Assets.Release(Knocker);
    }

    protected override async GameTask Build(Terrain terrain)
    {
        // Loading of the files starts now and goes on beside the calculation.
        var knocker = Model(Knocker);
        var waves = Assets.Texture("surface/clear_deep_ice_normal.webp", flip: true);
        var snow = Assets.Texture("surface/snow_nitrogen_albedo.webp", srgb: true, flip: true);
        var relief = Assets.Texture("surface/snow_nitrogen_normal.webp", flip: true);
        var neptune = g.World.BodyPos("neptune");
        var parts = await Assets.Run(() => Make(terrain.Tree.Field, Place, neptune));
        Adopt(parts.Plan);
        _choir = Own(parts.Choir);
        _view = Own(new TriChoirView(parts.Choir, parts.ChoirParts, ChoirOrder));
        _view.Node.Position = parts.Plan.Offset.ToGodot();
        Root.AddChild(_view.Node);
        AddLake(parts, Own(await waves), Own(await snow), Own(await relief));
        await Assets.NextFrame();
        AddKnocker(await knocker, parts.Plan);
        await Assets.NextFrame();
        // Meanwhile somewhere else: the loader takes everything down again.
        if (g.Terrain != terrain) return;
        AddIce("Floes", parts.Blocks, IceMaterial(terrain, TritonFeldPlan.BlockLook));
        _plan = parts.Plan;
        _life.Start();
    }

    private void AddLake(Parts parts, Texture2D waves, Texture2D snow, Texture2D relief)
    {
        var plan = parts.Plan;
        _ice = Own(new ShaderMaterial { Shader = ModelMaterials.Shader("site_clear_ice") });
        _ice.SetShaderParameter("uNr", waves);
        _ice.SetShaderParameter("uSnA", snow);
        _ice.SetShaderParameter("uSnN", relief);
        _ice.SetShaderParameter("uOff", plan.Offset.ToGodot());
        _ice.SetShaderParameter("uLake", TritonFeldPlan.Lake.ToGodot());
        var wreaths = new Vector4[Wreaths];
        Array.Fill(wreaths, new Vector4(0, 0, 1, 0));
        for (var i = 0; i < plan.BlocksOnIce.Length; i++) wreaths[i] = new Vector4((float)plan.BlocksOnIce[i].X, (float)plan.BlocksOnIce[i].Y, (float)plan.BlocksOnIce[i].Z, 1);
        _ice.SetShaderParameter("uBl", wreaths);
        _ice.SetShaderParameter("uKol", Array.ConvertAll(plan.Colonies, c => new Vector4((float)c.X, (float)c.Z, (float)c.Radius, (float)c.Strength)));
        _view!.Join(_ice);
        Add("ClearIce", parts.Ice, casts: false).MaterialOverride = _ice;
    }

    private void AddKnocker(Node3D knocker, TritonFeldPlan plan)
    {
        T Node<T>(string name) where T : Node => knocker.FindChild(name, true, false) as T ?? throw new InvalidDataException($"{Knocker} lacks {name}");
        knocker.Transform = new Transform3D(plan.KnockerTurn.ToGodotBasis(), plan.KnockerPos.ToGodot());
        Root.AddChild(knocker);
        Node<Node3D>("collider_knocker").Free();
        var player = Node<AnimationPlayer>("AnimationPlayer");
        _hammer = new Clip(player.GetAnimation("knock"), Node<Node3D>("hammer"));
        _switch = new Clip(player.GetAnimation("switch_on"), Node<Node3D>("switch"));
        player.Free();
        var lamp = Node<MeshInstance3D>("indicator");
        var own = Own((ShaderMaterial)lamp.GetActiveMaterial(0).Duplicate());
        lamp.MaterialOverride = own;
        _indicator = new Glow(own, new Vector3(1, 0.46f, 0.14f));
        _knocker = knocker;
    }

    public override void Clear()
    {
        _life.End();
        _plan = null;
        _choir = null;
        _view = null;
        _ice = null;
        _knocker = null;
        _hammer = _switch = null;
        _indicator = null;
        base.Clear();
    }

    /// <summary>
    /// mood("calm" | "silent" | "answer"), wave(): a front of light runs to the horizon, knocker(on): it beats, packKnocker():
    /// it stops and is taken away.
    /// </summary>
    public override object? Call(string api, params object?[] args)
    {
        switch (api)
        {
            case "mood":
                _life.SetMood((string)args[0]! switch { "silent" => CreatureMood.Silent, "answer" => CreatureMood.Answer, _ => CreatureMood.Calm });
                break;
            case "wave":
                _life.Wave();
                break;
            case "knocker":
                _life.Knocker(args is not [false, ..]);
                break;
            case "packKnocker":
                _life.PackKnocker();
                break;
        }
        return null;
    }

    protected override void Apply() => ShowKnocker();

    private void ShowKnocker()
    {
        _knocker!.Visible = _life.KnockerVisible;
        _hammer!.Show(_life.KnockClip);
        _switch!.Show(_life.SwitchClip);
    }

    public override void Update(double dt)
    {
        _life.Update(dt, Anchor("klopfer") ?? default);
        ShowKnocker();
    }

    public override void Late(double dt)
    {
        _life.Late(dt, _plan!, _choir!);
        _view!.Update(_life.Eye);
        var ice = _ice!.GetRid();
        var (x, z) = TritonFeldPlan.KnockerAt;
        RenderingServer.MaterialSetParam(ice, Hit, new Vector4((float)x, (float)z, (float)_life.Hit, 1));
        RenderingServer.MaterialSetParam(ice, Soft, (float)_life.Soft);
        var way = _life.NeptuneDir;
        RenderingServer.MaterialSetParam(ice, Neptune, new Vector4((float)way.X, (float)way.Y, (float)way.Z, (float)_life.NeptuneRadius));
        RenderingServer.MaterialSetParam(ice, NeptuneColor, _life.NeptuneColor.ToGodot());
        RenderingServer.MaterialSetParam(ice, Haze, _life.Haze.ToGodot());
        _indicator!.Set(_life.Indicator);
    }
}
