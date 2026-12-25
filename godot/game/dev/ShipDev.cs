using System.Runtime.InteropServices;
using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Entities;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Dev;

/// <summary>
/// Test bench for the ship without terrain, sky and post effects. Repeats a scene recorded by tools/shipweb.mjs and saves
/// it in linear light, so that it can be compared with the browser version number by number (dev/compare_hdr.py).
/// godot … res://dev/ship.tscn -- --view landed_sun [--view …] [--web folder] [--out folder] [--quality mittel] [--time 60]
/// With --png 1 the whole picture chain and the real ground are used and the result is a PNG.
/// </summary>
public partial class ShipDev : Node
{
    private GameCore g = null!;
    private RenderHost _host = null!;
    private ShipView _ship = null!;
    private ShaderMaterial _sky = null!;
    private MeshInstance3D _ground = null!;
    private readonly List<string> _views = [];
    private string _web = "/tmp/echolot-b5/web", _out = "/tmp/echolot-b5/godot";
    private Scene? _scene;
    private int _frame, _index = -1, _frames = 40, _time;
    private bool _ready, _png;

    /// <summary>Holds ship and camera where the recording had them.</summary>
    private sealed class Scene(JsonElement e) : IGameSystem
    {
        public string Name => "recording";
        public JsonElement E => e;
        public void Apply(GameCore g)
        {
            var s = g.Ship;
            var ship = e.GetProperty("ship");
            s.Pos = Vec(ship.GetProperty("pos"));
            s.Quat = Quat(ship.GetProperty("quat"));
            s.Vel = Vec(ship.GetProperty("vel"));
            s.Rate = Vec(ship.GetProperty("rate"));
            s.Rcs = Vec(ship.GetProperty("rcs"));
            s.RcsRot = Vec(ship.GetProperty("rcsRot"));
            s.Gear = Num(ship, "gear");
            s.GearTarget = Num(ship, "gearTarget");
            s.Hatch = Num(ship, "hatch");
            s.HatchTarget = Num(ship, "hatchTarget");
            s.ThrMain = Num(ship, "thrMain");
            s.ThrLift = Num(ship, "thrLift");
            s.Throttle = Num(ship, "throttle");
            s.Fuel = Num(ship, "fuel");
            s.Alt = Num(ship, "alt");
            s.RadarAlt = Num(ship, "radarAlt");
            s.Speed = Num(ship, "speed");
            s.VSpeed = Num(ship, "vSpeed");
            s.HSpeed = Num(ship, "hSpeed");
            s.Pressure = Num(ship, "pressure");
            s.HeatFlux = Num(ship, "heatFlux");
            s.HullHeat = Num(ship, "hullHeat");
            s.Lights = ship.GetProperty("lights").GetBoolean();
            s.Landed = ship.GetProperty("landed").GetBoolean();
            s.OutsideTemp = g.World.Ref.Id == "earth" ? 236 : g.World.Ref.TempK;
        }
    }

    /// <summary>Runs after the ship's view: the camera of the recording has the last word.</summary>
    private sealed class Camera(GameCore g, Func<Scene?> scene) : IGameSystem
    {
        public string Name => "recorded camera";
        public void Update(double dt)
        {
            if (scene() is not { } s) return;
            var camera = s.E.GetProperty("camera");
            g.View.Pos = Vec(camera.GetProperty("pos"));
            g.View.Quat = Quat(camera.GetProperty("quat"));
            g.View.Fov = Num(camera, "fov");
            g.View.Near = Num(camera, "near");
        }
    }

    /// <summary>Runs before the ship's view.</summary>
    private sealed class Holder(GameCore g, Func<Scene?> scene) : IGameSystem
    {
        public string Name => "holder";
        public void Update(double dt) => scene()?.Apply(g);
    }

    /// <summary>A sphere through the feet of the ship.</summary>
    private sealed class Ball(double r) : ITerrain
    {
        public double HeightAt(in DVec3 dir) => 0;
        public double Altitude(in DVec3 pos) => pos.Length - r;
        public DVec3 NormalAt(in DVec3 pos, double eps = 1) => pos.Normalized();
        public int Pending => 0;
        public int Drawn => 1;
        public bool NearReady => true;
        public double? SeaLevel => null;
    }

    private static double Num(JsonElement e, string name) => e.GetProperty(name).GetDouble();
    private static DVec3 Vec(JsonElement e) => new(e[0].GetDouble(), e[1].GetDouble(), e[2].GetDouble());
    private static DQuat Quat(JsonElement e) => new(e[0].GetDouble(), e[1].GetDouble(), e[2].GetDouble(), e[3].GetDouble());

    public override void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        for (var i = 0; i + 1 < args.Length; i += 2)
        {
            if (args[i] == "--view") _views.AddRange(args[i + 1].Split(','));
            if (args[i] == "--web") _web = args[i + 1];
            if (args[i] == "--out") _out = args[i + 1];
            if (args[i] == "--lang") Loc.Lang = Loc.Parse(args[i + 1], Lang.De);
            if (args[i] == "--png") _png = args[i + 1] == "1";
            if (args[i] == "--time") _time = args[i + 1].ToInt();
            if (args[i] == "--frames") _frames = args[i + 1].ToInt();
        }
        System.IO.Directory.CreateDirectory(_out);
        g = new GameCore(new MemoryStorage(), 1) { Warn = (text, e) => GD.PushError($"{text}: {e}") };
        g.Settings.DynamicRes = false;
        if (_png)
        {
            _host = Main.BuildPicture(this, g);
        }
        else
        {
            _host = new RenderHost { Name = "World" };
            AddChild(_host);
            _host.Setup(g);
            _host.Add(new AirChoice(g));
            _host.Add(new SunShadows(g, _host));
        }
        _sky = new ShaderMaterial { Shader = GD.Load<Shader>("res://dev/env_sky.gdshader") };
        // Without the picture chain: the scene itself in linear light.
        if (!_png) foreach (var child in _host.GetChildren()) if (child is WorldEnvironment world) world.Compositor = null;
        var environment = _host.Environment;
        if (environment.Sky is null)
        {
            environment.Sky = new Sky { SkyMaterial = _sky, RadianceSize = Sky.RadianceSizeEnum.Size64, ProcessMode = Sky.ProcessModeEnum.Quality };
            environment.AmbientLightSource = Godot.Environment.AmbientSource.Sky;
            environment.ReflectedLightSource = Godot.Environment.ReflectionSource.Sky;
        }
        GetWindow().Borderless = true;
        GetWindow().Size = new Vector2I(1280, 720);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        GetViewport().UseHdr2D = !_png;
        _ground = new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(400, 400) }, MaterialOverride = ModelMaterials.Plain(0x6a6660, 0, 1), Visible = false };
        _host.AddChild(_ground);
        g.Add(new Flight(g) { Locked = true });
        g.Add(new Holder(g, () => _scene));
        _ship = g.Add(new ShipView(g, _host));
        g.Add(new Camera(g, () => _scene));
        g.Add(new Receiver(g));
        Start();
    }

    private async void Start()
    {
        await g.Init();
        _ready = true;
        Next();
    }

    private void Next()
    {
        if (++_index >= _views.Count)
        {
            _ready = false;
            _host.Close();
            GetTree().Quit();
            return;
        }
        _frame = 0;
        var text = System.IO.File.ReadAllText($"{_web}/{_views[_index]}.json");
        var e = JsonDocument.Parse(text).RootElement;
        _scene = new Scene(e);
        g.SetRef(e.GetProperty("body").GetString()!);
        g.World.Jd = Num(e, "jd");
        g.World.Update(0);
        g.SetMode(e.GetProperty("mode").GetString()!);
        g.Get<Flight>("flight")!.Cam = e.GetProperty("ship").GetProperty("cam").GetString()!;
        _scene.Apply(g);
        var landable = g.World.Ref.Landable && g.Ship.RadarAlt < 100;
        _ground.Visible = landable;
        if (_png)
        {
            _ground.Visible = false;
        }
        else
        {
            g.SurfaceId = landable ? g.World.Ref.Id : null;
            g.Terrain = landable ? new Ball(g.Ship.Pos.Length - 3 - g.Ship.RadarAlt) : null;
        }
        _ship.Power(Num(e.GetProperty("sv"), "power"));
        g.Step(1 / 30.0);
        _ship.Settle(4);
        // Without the picture chain nobody measures: the exposure is the recorded one.
        var picture = e.GetProperty("pipeline");
        g.Pipeline.Exposure = Num(e.GetProperty("exposure"), "value");
        g.Pipeline.ExposureBias = Num(picture, "exposureBias");
        g.Pipeline.SceneGain = Num(picture, "sceneGain");
        g.Pipeline.ResetExposure = false;
    }

    public override void _Process(double delta)
    {
        if (!_ready)
        {
            // Loading finishes on threads; its results arrive with the frames.
            g.Tasks.Run();
            return;
        }
        g.Step(1 / 30.0);
        var light = g.Light;
        _sky.SetShaderParameter("uPlanetCos", (float)light.PlanetCos);
        _sky.SetShaderParameter("uSky", light.AmbientSky.ToGodot());
        _sky.SetShaderParameter("uGround", light.AmbientGround.ToGodot());
        _sky.SetShaderParameter("uOverhead", light.Up.ToGodot());
        _sky.SetShaderParameter("uToSun", light.SunDir.ToGodot());
        _sky.SetShaderParameter("uSunlight", light.Sun.ToGodot());
        if (_ground.Visible)
        {
            var up = g.Ship.Pos.Normalized();
            _host.Place(_ground, up * (g.Ship.Pos.Length - 3 - g.Ship.RadarAlt), DQuat.FromUnitVectors(DVec3.UnitY, up));
        }
        // Ground, rocks and shadows first; then time runs.
        if (_png && _frame == 0 && !(_host.AllReady && (!g.World.Ref.Landable || g.SurfaceReady))) return;
        if (_png && _frame == 0) _ship.Settle();
        if (++_frame == _frames) Save();
    }

    /// <summary>GPU time of the scene with and without the ship (median), and time of the ship's own code.</summary>
    private async Task Times()
    {
        var viewport = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(viewport, true);
        var clock = new System.Diagnostics.Stopwatch();
        var frames = 0;
        // The card changes its clock with the load. Short blocks in turn see the same clocks; the fastest block of each kind counts.
        double with = double.MaxValue, without = double.MaxValue;
        for (var round = 0; round < 6; round++)
        {
            with = Math.Min(with, await Block(true));
            without = Math.Min(without, await Block(false));
        }
        GD.Print($"{_views[_index]}: GPU {with:0.000} ms with the ship, {without:0.000} ms without, ship {with - without:0.000} ms; processor {clock.Elapsed.TotalMicroseconds / frames:0} µs per frame");

        async Task<double> Block(bool shown)
        {
            var all = new List<double>();
            for (var i = -15; i < _time; i++)
            {
                g.Step(1 / 60.0);
                if (shown)
                {
                    clock.Start();
                    _ship.Update(1 / 60.0);
                    _ship.Late(1 / 60.0);
                    clock.Stop();
                    frames++;
                }
                _ship.Ext.Root.Visible &= shown;
                _ship.Cockpit.Root.Visible &= shown;
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                if (i >= 0) all.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(viewport));
            }
            all.Sort();
            return all[all.Count / 2];
        }
    }

    private async void Save()
    {
        _ready = false;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var picture = GetViewport().GetTexture().GetImage();
        if (_png)
        {
            picture.SavePng($"{_out}/{_views[_index]}.png");
            GD.Print($"{_views[_index]}: saved, exposure {g.Pipeline.Exposure:0.000}");
            _ready = true;
            Next();
            return;
        }
        picture.Convert(Image.Format.Rgbah);
        System.IO.File.WriteAllBytes($"{_out}/{_views[_index]}.rgba16f", picture.GetData());
        var info = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame);
        var triangles = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame);
        GD.Print($"{_views[_index]}: {picture.GetWidth()} x {picture.GetHeight()}, {info} draw calls, {triangles} triangles");
        if (_time > 0) await Times();
        _ready = true;
        Next();
    }
}
