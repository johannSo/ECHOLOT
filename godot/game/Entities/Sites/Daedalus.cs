using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Core.World.Sites;
using Echolot.Game.Entities.Ship;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Scenery;

/// <summary>
/// Port of src/entities/sites/daedalus.ts, the part that draws: cabin with the rack of the receiver, field of dipoles,
/// wire antenna, wall and old tracks. What is calculated is in <see cref="DaedalusPlan"/>.
/// </summary>
public sealed class Daedalus(GameCore game, RenderHost host) : SiteBase(game, host, "daedalus")
{
    private const string Station = "props/daedalus_station.glb", Dipole = "props/dipole_antenna.glb";
    /// <summary>Dipoles are drawn in groups of 3 x 3, so that groups outside the picture or a shadow map are left out.</summary>
    private const int DipolesPerSide = 6, DipolesPerGroup = 3;
    private static readonly StringName Rack = "uRack", RowX = "uStationX", RowY = "uStationY", RowZ = "uStationZ";

    /// <summary>One of the small lamps: strength at time t, as a share of the reference luminance.</summary>
    private readonly record struct Led(Glow Glow, double Strength, bool NeedsCore, Func<double, double> At);

    /// <summary>0 closed, 1 open, 2 the core is taken. Survives unloading.</summary>
    private int _state;
    private readonly List<Led> _leds = [];
    private Node3D? _station, _core, _door;
    private Animation? _opening;
    private double _doorTime, _doorShown = -1;
    private ShaderMaterial? _rackLight;
    private Glow? _tube;
    private double _lit = -1;

    /// <summary>Everything made on the thread.</summary>
    private sealed record Parts(DaedalusPlan Plan, ArrayMesh StationCables, ArrayMesh[] Cables, ArrayMesh Masts, ArrayMesh Wires, ArrayMesh WireShadows, ArrayMesh Insulators, ArrayMesh Wall,
        ArrayMesh[] Tracks, ImageTexture TrackColor, ImageTexture TrackNormal, ImageTexture Wrinkles);

    private static Parts Make(HeightField shared, Place place)
    {
        using var model = new GlbFile(Assets.Bytes(Station));
        var plan = new DaedalusPlan(place, shared.Fork(), model);
        return new Parts(plan,
            plan.StationCables.ToGodot(tangents: true), [.. plan.Cables.Split().Select(c => c.ToGodot())], plan.Masts.ToGodot(),
            plan.Wires.ToGodot(), plan.Wires.ToGodot(), plan.Insulators.ToGodot(),
            plan.Wall.Mesh.ToGodot(custom0: plan.Wall.Grain, custom1: plan.Wall.Look), [.. plan.Tracks.Select(t => t.Mesh.ToGodot(custom0: t.Across))],
            ImageTexture.CreateFromImage(Assets.ReadImage("props/rover_tracks_c.webp")), ImageTexture.CreateFromImage(Assets.ReadImage("props/rover_tracks_n.webp")),
            ImageTexture.CreateFromImage(Wrinkles()));
    }

    /// <summary>Draws every kind of material of this place once, with points of the same make-up.</summary>
    internal static async GameTask Prepare(RenderHost host)
    {
        var station = await ModelMaterials.Load(Station, OwnShader);
        var dipole = await ModelMaterials.Load(Dipole);
        var relief = await BootPrints.Relief();
        ((Node)station.FindChild("collider_station", true, false)).Free();
        var triangle = new MeshData();
        for (var i = 0; i < 3; i++) triangle.Add(new DVec3(i & 1, i >> 1, 0), DVec3.UnitZ, i & 1, i >> 1);
        triangle.Indices.AddRange([0, 1, 2]);
        List<float> four = [.. new float[12]];
        Node3D Sample(ShaderMaterial material, bool grain = false, bool look = false, bool onlyShadow = false) => new MeshInstance3D
        {
            Mesh = triangle.ToGodot(material, custom0: grain ? four : null, custom1: look ? four : null),
            CastShadow = onlyShadow ? GeometryInstance3D.ShadowCastingSetting.ShadowsOnly : GeometryInstance3D.ShadowCastingSetting.On,
        };
        ShaderMaterial Of(string shader) => new() { Shader = ModelMaterials.Shader(shader) };
        var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = ((MeshInstance3D)dipole.FindChild("dipole", true, false)).Mesh, InstanceCount = 1 };
        multi.SetInstanceTransform(0, Transform3D.Identity);
        dipole.Free();
        using var prints = new BootPrints("Sample", 1, relief);
        prints.SetCount(1, 1);
        await WarmUp.Draw(host, station, new MultiMeshInstance3D { Multimesh = multi }, prints.Node, Sample(ModelMaterials.Plain(0xffffff, 0, 1)), Sample(Of("site_wire")),
            Sample(Of("shadow_caster"), onlyShadow: true), Sample(Of("site_ruts"), grain: true), Sample(Of("site_ground"), grain: true, look: true), Sample(Of("site_ground_low"), grain: true, look: true));
        Assets.Release(Station);
        Assets.Release(Dipole);
    }

    private static string? OwnShader(string material) => material switch { "daedalus" => "daedalus_foil", "cabinet" => "daedalus_rack", _ => null };

    protected override async GameTask Build(Terrain terrain)
    {
        // Loading of the files starts now and goes on beside the calculation.
        var station = Model(Station, OwnShader);
        var dipole = Model(Dipole);
        var relief = BootPrints.Relief();
        var parts = await Assets.Run(() => Make(terrain.Tree.Field, Place));
        Adopt(parts.Plan);
        // One piece per frame: every new material costs the engine time.
        AddStation(await station, parts);
        await Assets.NextFrame();
        AddField(await dipole, parts);
        var soles = await relief;
        await Assets.NextFrame();
        // Meanwhile somewhere else: the loader takes everything down again.
        if (g.Terrain != terrain) return;
        AddGround(terrain, parts, soles);
    }

    private void AddStation(Node3D station, Parts parts)
    {
        _station = station;
        station.Position = parts.Plan.Station.ToGodot();
        Root.AddChild(station);
        T Node<T>(string name) where T : Node => station.FindChild(name, true, false) as T ?? throw new InvalidDataException($"{Station} lacks {name}");
        Node<Node3D>("collider_station").Free();
        _core = Node<Node3D>("core");
        _door = Node<Node3D>("cabinet_door");
        // The only clip turns the door. It is set by hand, a player would only cost time.
        var player = Node<AnimationPlayer>("AnimationPlayer");
        _opening = player.GetAnimation("cabinet_open");
        player.Free();

        var cables = Node<MeshInstance3D>("cables");
        var material = cables.Mesh.SurfaceGetMaterial(0);
        cables.Mesh = Own(parts.StationCables);
        cables.Mesh.SurfaceSetMaterial(0, material);
        cables.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;

        ModelMaterials.Find(station, "daedalus")[0].SetShaderParameter("uWrinkles", Own(parts.Wrinkles));
        _rackLight = ModelMaterials.Find(station, "cabinet")[0];
        AddLed(Node<MeshInstance3D>("status_led"), new Vector3(1, 0.42f, 0.12f), 1.6, true, t => t % 2.4 < 0.16 ? 1 : 0.02);
        AddLed(Node<MeshInstance3D>("door_led"), new Vector3(1, 0.42f, 0.12f), 1.2, true, t => t % 1.2 < 0.6 ? 1 : 0.1);
        AddLed(Node<MeshInstance3D>("core_glow"), new Vector3(0.25f, 1, 0.55f), 1.5, false, t => 0.75 + 0.25 * Math.Sin(t * 2.6));

        var glow = Own(ModelMaterials.Plain(0x141210, 0, 1));
        var light = Color.Color8(0xff, 0xe2, 0xb8).SrgbToLinear();
        _tube = new Glow(glow, new Vector3(light.R, light.G, light.B));
        station.AddChild(new MeshInstance3D
        {
            Name = "RackLight", Mesh = Own(new BoxMesh { Size = new Vector3(0.7f, 0.012f, 0.02f), Material = glow }), Position = new Vector3(0, 1.8f, 1.84f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    private void AddLed(MeshInstance3D node, Vector3 color, double strength, bool needsCore, Func<double, double> at)
    {
        var own = Own((ShaderMaterial)node.GetActiveMaterial(0).Duplicate());
        node.MaterialOverride = own;
        node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        _leds.Add(new Led(new Glow(own, color), strength, needsCore, at));
    }

    private void AddField(Node3D dipole, Parts parts)
    {
        var mesh = ((MeshInstance3D)dipole.FindChild("dipole", true, false)).Mesh;
        const int groups = DipolesPerSide / DipolesPerGroup;
        for (var group = 0; group < groups * groups; group++)
        {
            var multi = Own(new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = DipolesPerGroup * DipolesPerGroup });
            for (var i = 0; i < multi.InstanceCount; i++)
            {
                int column = group % groups * DipolesPerGroup + i % DipolesPerGroup, row = group / groups * DipolesPerGroup + i / DipolesPerGroup;
                var (pos, turn) = parts.Plan.Dipoles[row * DipolesPerSide + column];
                multi.SetInstanceTransform(i, new Transform3D(turn.ToGodotBasis(), pos.ToGodot()));
            }
            Root.AddChild(new MultiMeshInstance3D { Name = "Dipoles" + group, Multimesh = multi });
        }
        dipole.Free();

        var rubber = Own(ModelMaterials.Plain(0x8b8477, 0, 0.85));
        for (var i = 0; i < parts.Cables.Length; i++) Add("Cables" + i, parts.Cables[i]).MaterialOverride = rubber;
        Add("Masts", parts.Masts).MaterialOverride = Own(ModelMaterials.Plain(0x7d7d7b, 0.55, 0.6));
        Add("Insulators", parts.Insulators).MaterialOverride = Own(ModelMaterials.Plain(0xd9d4c8, 0, 0.35));
        var wire = Own(ModelMaterials.Plain(0xb4845c, 0.6, 0.6));
        wire.Shader = ModelMaterials.Shader("site_wire");
        parts.Wires.SurfaceSetMaterial(0, wire);
        Add("Wires", parts.Wires, casts: false);
        // Transparent things cast no shadow in Godot. In the coarse maps the wires are thinner than a texel.
        var caster = Own(new ShaderMaterial { Shader = ModelMaterials.Shader("shadow_caster") });
        caster.SetShaderParameter("uCast", new Vector2(0, 100));
        parts.WireShadows.SurfaceSetMaterial(0, caster);
        Add("WireShadows", parts.WireShadows).CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
    }

    private void AddGround(Terrain terrain, Parts parts, ImageTexture relief)
    {
        var wall = terrain.Materials.Make(GroundKind.Patch, parts.Plan.Wall.Face);
        Own(new Undo(() => terrain.Materials.Drop(wall)));
        parts.Wall.SurfaceSetMaterial(0, wall);
        Add("Wall", parts.Wall, casts: false);

        Own(parts.TrackColor);
        Own(parts.TrackNormal);
        for (var i = 0; i < parts.Tracks.Length; i++)
        {
            var material = Own(new ShaderMaterial { Shader = ModelMaterials.Shader("site_ruts"), RenderPriority = 5 });
            material.SetShaderParameter("uC", parts.TrackColor);
            material.SetShaderParameter("uN", parts.TrackNormal);
            material.SetShaderParameter("uStrength", (float)parts.Plan.Tracks[i].Strength);
            material.SetShaderParameter("uLunar", (float)terrain.Look.Lunar);
            parts.Tracks[i].SurfaceSetMaterial(0, material);
            Add("Tracks" + i, parts.Tracks[i], casts: false);
        }

        var prints = Own(new BootPrints("OldPrints", parts.Plan.OldPrints.Count, relief));
        prints.SetGround(terrain.Look, g.Get<Footprints>("footprints")?.ChurnColor ?? new DVec3(0.44, 0.435, 0.43));
        var reach = 0f;
        for (var i = 0; i < parts.Plan.OldPrints.Count; i++)
        {
            var p = parts.Plan.OldPrints[i];
            var row = prints.Rows.Row(i);
            (row[0], row[1], row[2], row[3]) = ((float)p.Pos.X, (float)p.Pos.Y, (float)p.Pos.Z, (float)p.Side);
            (row[4], row[5], row[6], row[7]) = ((float)p.Dir.X, (float)p.Dir.Y, (float)p.Dir.Z, (float)p.Strength);
            (row[8], row[9], row[10], row[11]) = ((float)p.Normal.X, (float)p.Normal.Y, (float)p.Normal.Z, -1000);
            row[12] = (float)p.Random;
            reach = Math.Max(reach, (float)p.Pos.Length);
        }
        prints.Rows.Upload();
        prints.SetCount(parts.Plan.OldPrints.Count, reach + 2);
        Root.AddChild(prints.Node);
    }

    private sealed class Undo(Action action) : IDisposable
    {
        public void Dispose() => action();
    }

    public override void Clear()
    {
        _leds.Clear();
        _station = _core = _door = null;
        _opening = null;
        _rackLight = null;
        _tube = null;
        _doorShown = _lit = -1;
        base.Clear();
    }

    // ---------- Story ----------

    public override object? Call(string api, params object?[] args)
    {
        switch (api)
        {
            case "openRack":
                Open();
                break;
            case "takeCore":
                Open();
                _state = 2;
                if (_core is not null) _core.Visible = false;
                break;
            case "state":
                _state = System.Convert.ToInt32(args[0]);
                Apply();
                break;
        }
        return null;
    }

    private void Open()
    {
        if (_state >= 1) return;
        _state = 1;
        _doorTime = 0;
    }

    protected override void Apply()
    {
        if (_opening is null) return;
        _core!.Visible = _state < 2;
        _doorTime = _state == 0 ? 0 : _opening.Length;
        TurnDoor();
    }

    private void TurnDoor()
    {
        if (_doorTime == _doorShown) return;
        _doorShown = _doorTime;
        _door!.Quaternion = _opening!.RotationTrackInterpolate(0, _doorTime);
    }

    // ---------- Frame ----------

    public override void Update(double dt)
    {
        if (_state > 0) _doorTime = Math.Min(_opening!.Length, _doorTime + dt);
        TurnDoor();
    }

    public override void Late(double dt)
    {
        var luminance = g.Pipeline.RefLum;
        var open = _state > 0 ? _doorTime / _opening!.Length : 0;
        var light = luminance * (_state switch { 0 => 0, 1 => 0.1, _ => 0.06 }) * MathX.Smoothstep(0.1, 0.9, open);
        if (light != _lit)
        {
            _lit = light;
            _rackLight!.SetShaderParameter(Rack, (float)light);
            _tube!.Set(light * 6);
        }
        if (light > 0) PlaceRackLight();
        foreach (var led in _leds) led.Glow.Set(led.NeedsCore && _state >= 2 ? 0 : led.Strength * luminance * led.At(g.Time));
    }

    private void PlaceRackLight()
    {
        var t = _station!.GlobalTransform.AffineInverse();
        var material = _rackLight!.GetRid();
        RenderingServer.MaterialSetParam(material, RowX, Row(0));
        RenderingServer.MaterialSetParam(material, RowY, Row(1));
        RenderingServer.MaterialSetParam(material, RowZ, Row(2));

        Vector4 Row(int i) => new(t.Basis.X[i], t.Basis.Y[i], t.Basis.Z[i], t.Origin[i]);
    }

    // ---------- Foil ----------

    /// <summary>
    /// Crumpled foil as a map of slopes that repeats: the lower hull of shifted paraboloids in three sizes (slightly curved
    /// mirrors with sharp creases between them), and long folds that bend at the creases.
    /// </summary>
    private static Image Wrinkles()
    {
        const int size = 384;
        var rng = new Rng(5);
        (int N, double Curve, double Tilt, double Offset, double Weight)[] kinds = [(5, 0.26, 0.7, 0.55, 0.55), (11, 0.32, 0.7, 0.5, 0.36), (23, 0.4, 0.5, 0.3, 0.12)];
        var points = new (double X, double Y, double Sx, double Sy, double H)[kinds.Length][];
        for (var l = 0; l < kinds.Length; l++)
        {
            var (n, _, tilt, offset, _) = kinds[l];
            points[l] = new (double, double, double, double, double)[n * n];
            for (var i = 0; i < n * n; i++)
            {
                double angle = rng.Next() * 6.283, m = (0.2 + 0.8 * rng.Next()) * tilt;
                double x = 0.5 + (rng.Next() - 0.5) * 0.95, y = 0.5 + (rng.Next() - 0.5) * 0.95, h = rng.Next();
                points[l][i] = (x, y, Math.Cos(angle) * m, Math.Sin(angle) * m, h * h * offset);
            }
        }
        var pixels = new byte[size * size * 2];
        Span<double> hull = stackalloc double[3];
        for (var py = 0; py < size; py++)
        {
            for (var px = 0; px < size; px++)
            {
                double x = (double)px / size, y = (double)py / size, gx = 0, gy = 0;
                for (var l = 0; l < kinds.Length; l++)
                {
                    var (n, curve, _, _, weight) = kinds[l];
                    double u = x * n, v = y * n, best = 1e9, bx = 0, by = 0;
                    int iu = (int)u, iv = (int)v;
                    for (var j = -2; j <= 2; j++)
                    {
                        for (var i = -2; i <= 2; i++)
                        {
                            ref readonly var q = ref points[l][(iv + j + n) % n * n + (iu + i + n) % n];
                            double dx = u - iu - i - q.X, dy = v - iv - j - q.Y, h = q.H + q.Sx * dx + q.Sy * dy + curve * (dx * dx + dy * dy);
                            if (h >= best) continue;
                            best = h;
                            bx = q.Sx + 2 * curve * dx;
                            by = q.Sy + 2 * curve * dy;
                        }
                    }
                    hull[l] = best;
                    gx += bx * weight;
                    gy += by * weight;
                }
                Fold(1, 3, 0.2, 1.1 * hull[0] + 0.25 * hull[1], 1, 1, 0.3);
                Fold(-3, 1, 0.55, 0.3 * hull[1] - hull[0], 1, -1, 0.26);
                var o = (py * size + px) * 2;
                pixels[o] = (byte)(127.5 + 127.5 * MathX.Clamp(gx, -1, 1));
                pixels[o + 1] = (byte)(127.5 + 127.5 * MathX.Clamp(gy, -1, 1));

                void Fold(double kx, double ky, double phase, double h, double mx, double my, double k)
                {
                    double t = kx * x + ky * y + phase + h, f = t - Math.Floor(t);
                    // Edge over two texels, otherwise there are steps
                    var e = Math.Min(Math.Min(f, Math.Abs(f - 0.5)), 1 - f) * size / 6;
                    var s = (f < 0.5 ? k : -k) * Math.Min(1, e) * MathX.Saturate(Math.Sin(6.2831853 * (my * x - mx * y) + phase * 9) + 0.35) / MathX.Hypot(kx, ky);
                    gx += s * kx;
                    gy += s * ky;
                }
            }
        }
        var image = Image.CreateFromData(size, size, false, Image.Format.Rg8, pixels);
        image.GenerateMipmaps();
        return image;
    }
}
