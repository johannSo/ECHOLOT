using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Ship;

/// <summary>What the outside of the ship looks like at the moment; all 0…1 except the temperature.</summary>
public struct ExteriorLook
{
    public double Main, Lift, Lights, HatchLight, Power, Day;
    /// <summary>Wall temperature of the nozzles in K.</summary>
    public double Nozzle;
}

/// <summary>
/// Port of src/entities/ship/exterior.ts: hull of the Kormoran. The fine model close by, the coarse one far away and as the
/// caster of the mechanics' shadows. Seen from the cockpit nothing is drawn, the coarse model only casts shadows.
/// </summary>
public sealed class Exterior
{
    private const double FarFrom = 140, NearFrom = 125, Vanishes = 9000;
    /// <summary>Largest cascade (half its edge in m) that belongs to the cabin: there the hull must not cast.</summary>
    private const float CabinCascade = 5;

    private readonly GameCore g;
    private ShipModel _fine = null!, _coarse = null!;
    private readonly List<MeshInstance3D> _coarseCasters = [];
    private readonly ShaderMaterial _cabinCaster = new() { Shader = ModelMaterials.Shader("shadow_caster") }, _caster = new() { Shader = ModelMaterials.Shader("shadow_caster") };
    private readonly List<Glow> _main = [], _lift = [], _land = [], _nav = [], _cabin = [];
    private readonly Node3D _fixtures = new() { Name = "fixtures" };
    private readonly Node3D[] _stages = new Node3D[3];
    private Node3D _mastTop = null!;
    private SensorHeads? _heads;
    private double _mast;
    private Glow _floodLens = null!, _mastLens = null!;
    private double _capsule, _posedGear = -1, _posedHatch, _posedCapsule;
    private bool _far, _inside;
    private int _shown = -1;
    private readonly double[] _pressed = new double[4];

    public Node3D Root { get; } = new() { Name = "kormoran", Visible = false };
    public bool Ready { get; private set; }
    public Dictionary<string, Port> Ports { get; private set; } = [];
    /// <summary>Doors of the capsule bay, 0…1.</summary>
    public double CapsuleTarget { get; set; }
    public bool Far => _far;

    private readonly List<ShaderMaterial> _skin = [];
    private bool _glows;

    public Exterior(GameCore game)
    {
        g = game;
        _cabinCaster.SetShaderParameter("uCast", new Vector2(CabinCascade, 1e9f));
    }

    /// <remarks>
    /// The browser version shrinks the pictures of the hull below "hoch". Here they are block-compressed: with 4096 pixels
    /// they take no more memory than its shrunk ones, so they stay as they are.
    /// </remarks>
    public async GameTask Load()
    {
        var fine = ModelMaterials.Load("ship/ship.glb", ShaderFor);
        var coarse = ModelMaterials.Load("ship/ship_lod1.glb", ShaderFor);
        _fine = Take(await fine);
        _coarse = Take(await coarse);
        Ports = _fine.Ports();
        foreach (var mesh in _coarse.Meshes) if (Technical(mesh) || Hull(mesh)) _coarseCasters.Add(mesh);
        foreach (var mesh in _fine.Meshes) if (Hull(mesh)) mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.DoubleSided;
        Fixtures();
        Root.AddChild(_fixtures);
        Ready = true;
    }

    /// <summary>Hull and mechanics glow after an entry.</summary>
    private static string? ShaderFor(string material) => material is "hull" or "mech" ? "ship_skin" : null;

    private static bool Hull(Node node) => node.Name.ToString().StartsWith("hull", StringComparison.Ordinal);
    private static bool Technical(Node node) => node.Name.ToString().StartsWith("mech", StringComparison.Ordinal);

    /// <summary>Puts a loaded model into the ship and finds the materials that glow.</summary>
    private ShipModel Take(Node3D root)
    {
        var model = new ShipModel(root);
        Root.AddChild(root);
        _skin.AddRange(ModelMaterials.Find(root, "hull"));
        _skin.AddRange(ModelMaterials.Find(root, "mech"));
        foreach (var m in ModelMaterials.Find(root, "light_land")) _land.Add(new Glow(m, new Vector3(1, 0.96f, 0.88f)));
        foreach (var m in ModelMaterials.Find(root, "light_nav")) _nav.Add(new Glow(m));
        foreach (var m in ModelMaterials.Find(root, "interior_glow")) _cabin.Add(new Glow(m));

        // Main and lift engines share one mesh, but do not burn together. Main engines lie behind z = 5.
        if (model.Mesh("engine_glow") is { } nozzles)
        {
            var (behind, before) = MeshTools.SplitAtZ(nozzles.Mesh, model.InShip(nozzles), 5);
            var main = (ShaderMaterial)nozzles.Mesh.SurfaceGetMaterial(0);
            var lift = (ShaderMaterial)main.Duplicate();
            nozzles.Mesh = behind;
            nozzles.SetSurfaceOverrideMaterial(0, main);
            var second = (MeshInstance3D)nozzles.Duplicate();
            second.Mesh = before;
            second.SetSurfaceOverrideMaterial(0, lift);
            nozzles.GetParent().AddChild(second);
            model.Meshes.Add(second);
            _main.Add(new Glow(main));
            _lift.Add(new Glow(lift));
        }
        return model;
    }

    /// <summary>Lamps one can see: two housings on the fins, a mast of three telescopic stages with two panels.</summary>
    private void Fixtures()
    {
        var body = ModelMaterials.Plain(0x3a3c3f, 0.55, 0.55);
        var tube = ModelMaterials.Plain(0xb9bcc0, 0.9, 0.34);
        var floodLens = ModelMaterials.Plain(0x8c9196, 0.1, 0.18);
        var mastLens = ModelMaterials.Plain(0x8c9196, 0.1, 0.18);
        var warm = new Color(0xfff4e2ff).SrgbToLinear();
        _floodLens = new Glow(floodLens, new Vector3(warm.R, warm.G, warm.B));
        _mastLens = new Glow(mastLens, new Vector3(warm.R, warm.G, warm.B));

        // Cylinders of the engine stand along y, these lie along z.
        var lying = new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2), Vector3.Zero);
        var fins = new MeshTools.Builder();
        foreach (var (pos, dir) in ShipLamps.Floods)
        {
            var towards = new Basis(DQuat.FromUnitVectors(DVec3.UnitZ, dir).ToGodot());
            Transform3D At(double along) => new Transform3D(towards, (pos + dir * along).ToGodot()) * lying;
            fins.Add(new CylinderMesh { TopRadius = 0.085f, BottomRadius = 0.065f, Height = 0.17f, RadialSegments = 18, Rings = 1 }, At(0), body);
            fins.Add(new CylinderMesh { TopRadius = 0.098f, BottomRadius = 0.092f, Height = 0.05f, RadialSegments = 18, Rings = 1, CapTop = false, CapBottom = false }, At(0.1), body);
            fins.Add(new CylinderMesh { TopRadius = 0.076f, BottomRadius = 0.076f, Height = 0.012f, RadialSegments = 18, Rings = 1 }, At(0.088), floodLens);
            fins.Add(new BoxMesh { Size = new Vector3(0.05f, 0.16f, 0.07f) }, new Transform3D(Basis.Identity, (pos + new DVec3(0, -0.1, 0.02)).ToGodot()), body);
        }
        _fixtures.AddChild(Fixture(fins.Build()));

        var holder = new Node3D { Transform = new Transform3D(new Basis(DQuat.FromUnitVectors(DVec3.UnitY, ShipLamps.MastAxis).ToGodot()), ShipLamps.MastFoot.ToGodot()) };
        _fixtures.AddChild(holder);
        var foot = new MeshTools.Builder();
        foot.Add(Rod(0.14, 0.1), Up(0), body);
        foot.Add(Rod(0.075, 0.42), Up(0.18), body);
        holder.AddChild(Fixture(foot.Build()));
        Node3D to = holder;
        for (var i = 0; i < 3; i++)
        {
            var stage = new MeshTools.Builder();
            stage.Add(Rod(0.058 - i * 0.013, ShipLamps.MastStage), Up(0.35 - ShipLamps.MastStage / 2), tube);
            stage.Add(Rod(0.066 - i * 0.013, 0.05), Up(0.35), body);
            _stages[i] = new Node3D();
            _stages[i].AddChild(Fixture(stage.Build()));
            to.AddChild(_stages[i]);
            to = _stages[i];
        }
        var head = new MeshTools.Builder();
        for (var side = -1; side <= 1; side += 2)
        {
            head.Add(new BoxMesh { Size = new Vector3(0.24f, 0.15f, 0.06f) }, new Transform3D(Basis.Identity, new Vector3(side * 0.135f, 0, 0)), body);
            head.Add(new BoxMesh { Size = new Vector3(0.215f, 0.125f, 0.012f) }, new Transform3D(Basis.Identity, new Vector3(side * 0.135f, 0, 0.034f)), mastLens);
        }
        var top = Fixture(head.Build());
        top.Name = "head_mast";
        _mastTop = top;
        var toHolder = ToMast;
        top.Transform = new Transform3D(new Basis(DQuat.FromUnitVectors(DVec3.UnitZ, ShipLamps.MastDir.Rotate(toHolder)).ToGodot()), new Vector3(0, 0.42f, 0));
        to.AddChild(top);

        static CylinderMesh Rod(double radius, double height) => new() { TopRadius = (float)radius, BottomRadius = (float)radius, Height = (float)height, RadialSegments = 16, Rings = 1 };
        static Transform3D Up(double y) => new(Basis.Identity, new Vector3(0, (float)y, 0));
        static MeshInstance3D Fixture(ArrayMesh mesh) => new() { Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    /// <summary>From the axes of the ship to those of the mast.</summary>
    private static DQuat ToMast => DQuat.FromUnitVectors(DVec3.UnitY, ShipLamps.MastAxis).Inverse();

    /// <summary>The crew's sensor heads. Never called alone: they are made with the first call.</summary>
    /// <param name="mast">Direction in the axes of the ship; null = nobody sits there, the head rests.</param>
    /// <param name="belly">The same for the belly.</param>
    /// <param name="stern">The same for the stern.</param>
    /// <param name="own">The head whose picture is shown.</param>
    public void Sensors(in DVec3? mast, in DVec3? belly, in DVec3? stern, Head? own)
    {
        if (Ready) (_heads ??= new SensorHeads(_fixtures, _mastTop, ToMast)).Update(mast, belly, stern, own, _mast);
    }

    /// <param name="dt">Seconds since the last frame.</param>
    /// <param name="inside">The camera sits in the cockpit.</param>
    /// <param name="distance">From the camera, in m.</param>
    /// <param name="look">Engines, lamps, daylight.</param>
    /// <param name="stance">Legs.</param>
    /// <param name="lamps">Mast and flood lamps.</param>
    public void Update(double dt, bool inside, double distance, in ExteriorLook look, Suspension stance, ShipLamps lamps)
    {
        if (!Ready) return;
        var s = g.Ship;
        _mast = lamps.Mast;
        _capsule += MathX.Clamp(CapsuleTarget - _capsule, -dt / 2.5, dt / 2.5);
        _inside = inside;
        _far = !inside && distance > (_far ? NearFrom : FarFrom);
        Root.Visible = distance < Vanishes;
        if (!Root.Visible) return;
        Pose(s.Gear, s.Hatch, _capsule, stance);
        Show();

        var height = (float)(ShipLamps.MastStage * 0.96 * MathX.Smoothstep(0, 1, lamps.Mast));
        foreach (var stage in _stages) stage.Position = new Vector3(0, height, 0);

        var L = g.Pipeline.RefLum;
        var E = 0.35 + 0.65 * look.Day;
        _floodLens.Set(L * 16 * E * lamps.Flood);
        _mastLens.Set(L * 16 * E * (lamps.Mast > 0.3 ? look.Lights : 0));
        var main = Fire(look.Main, look.Nozzle) * (L * 2.2 * E);
        var lift = Fire(look.Lift, look.Nozzle * 0.9) * (L * 2.2 * E);
        foreach (var glow in _main) glow.Set(main);
        foreach (var glow in _lift) glow.Set(lift);
        foreach (var glow in _land) glow.Set(L * 14 * E * Math.Max(look.Lights, look.HatchLight * 0.8));
        foreach (var glow in _nav) glow.Set(L * 1.6 * E * look.Power);
        foreach (var glow in _cabin) glow.Set(L * 0.16 * E * look.Power);
    }

    /// <summary>The skin after an entry; the ship has its place in the scene.</summary>
    /// <param name="light">At the hottest point, 0 = cold.</param>
    /// <param name="flow">Where the ship drives into the air, in its own axes.</param>
    public void Glow(in DVec3 light, in DVec3 flow)
    {
        var glows = light.X > 0;
        if (!glows && !_glows) return;
        _glows = glows;
        var toShip = Root.Quaternion.Inverse();
        foreach (var skin in _skin)
        {
            skin.SetShaderParameter(SkinNames.Glow, light.ToGodot());
            skin.SetShaderParameter(SkinNames.Flow, flow.ToGodot());
            skin.SetShaderParameter(SkinNames.Place, Root.Position);
            skin.SetShaderParameter(SkinNames.Turn, toShip);
        }
    }

    private static class SkinNames
    {
        public static readonly StringName Glow = "uGlow", Flow = "uFlow", Place = "uShip", Turn = "uShipTurn";
    }

    /// <summary>Combustion chamber: light of the flame, and a wall that goes on glowing from dark red to orange.</summary>
    private static DVec3 Fire(double thrust, double temperature)
    {
        var hot = MathX.Smoothstep(750, 1500, temperature);
        var w = Math.Pow(thrust, 0.7);
        return new DVec3(0.55 * hot + 5.2 * w, 0.13 * hot * hot + 4.6 * w, 0.02 * hot * hot + 4.9 * w);
    }

    /// <summary>Which model is drawn and which one casts shadows; changes rarely.</summary>
    private void Show()
    {
        var state = _inside ? 0 : _far ? 1 : 2;
        if (state == _shown) return;
        _shown = state;
        _fixtures.Visible = _fine.Root.Visible = state == 2;
        foreach (var mesh in _coarse.Meshes)
        {
            var casts = _coarseCasters.Contains(mesh);
            // Close by the fine hull casts its own shadow, the coarse model only that of the mechanics.
            mesh.Visible = state == 1 || (casts && (state == 0 || Technical(mesh)));
            if (!casts) continue;
            mesh.CastShadow = state == 1 ? GeometryInstance3D.ShadowCastingSetting.DoubleSided : GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
            mesh.MaterialOverride = state switch { 0 => _cabinCaster, 1 => null, _ => _caster };
        }
    }

    private void Pose(double gear, double hatch, double capsule, Suspension stance)
    {
        // Skeletons that nobody sees stay as they are; the coarse one is always needed for shadows.
        var moved = gear != _posedGear || hatch != _posedHatch || capsule != _posedCapsule;
        if (moved)
        {
            (_posedGear, _posedHatch, _posedCapsule) = (gear, hatch, capsule);
            _fine.Pose(gear, hatch, capsule);
            _coarse.Pose(gear, hatch, capsule);
        }
        if (!moved && _pressed.AsSpan().SequenceEqual(stance.Press)) return;
        stance.Press.CopyTo(_pressed, 0);
        _fine.Press(stance.Press, stance.Tilt);
        _coarse.Press(stance.Press, stance.Tilt);
    }

    /// <summary>
    /// Body for collisions from the coarse model in ship axes: gear down, hatch closed, plus the ladder. Only what one can
    /// reach on foot.
    /// </summary>
    public TriBvh Collider()
    {
        _coarse.Pose(1, 0, 0);
        var vertices = new List<float>();
        var indices = new List<int>();
        foreach (var mesh in _coarse.Meshes)
        {
            if (!_coarseCasters.Contains(mesh)) continue;
            var (corners, triangles) = _coarse.Triangles(mesh);
            var first = vertices.Count / 3;
            foreach (var c in corners) vertices.AddRange([c.X, c.Y, c.Z]);
            for (var i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], d = triangles[i + 2];
                if (Math.Min(corners[a].Y, Math.Min(corners[b].Y, corners[d].Y)) < 1.6) indices.AddRange([first + a, first + b, first + d]);
            }
        }
        MeshTools.AddLadder(vertices, indices);
        _posedGear = -1;
        return new TriBvh([.. vertices], [.. indices]);
    }
}
