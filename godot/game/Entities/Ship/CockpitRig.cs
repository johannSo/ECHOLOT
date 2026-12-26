using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Ship;

/// <summary>
/// Port of CockpitRig in src/entities/cockpitScreens.ts: light in the cabin (windows, flood lights, screens, lettering),
/// lit buttons, stick, throttle, and the plumb bob on its string. Shaders: cockpit_*.gdshader; buttons use the standard one.
/// </summary>
public sealed class CockpitRig
{
    public const int Lamps = 5;
    /// <summary>Order of <see cref="Lamp"/>.</summary>
    private static readonly string[] LampNames = ["btn_gear", "btn_lights", "btn_cruise", "btn_caution", "btn_master"];
    private static readonly HashSet<string> WallMaterials = ["panel", "blanket", "canvas", "paint", "quilt"];
    private static readonly StringName Turn = "cpTurn", Place = "cpPlace", Sun = "cpSun", Flood = "cpFlood", Screen = "cpScreen", Legend = "cpLegend", Bounce = "cpBounce", SkyLight = "cpSky",
        SunMirror = "cpSunMirror", Heat = "cgHeat", Picture = "uPicture";
    private static readonly DVec3 FloodColor = new(1, 0.87, 0.72), LegendColor = new(1, 0.66, 0.36), ScreenColor = new(0.55, 0.72, 0.85), HeatColor = new(1, 0.42, 0.16);

    /// <summary>Panes: direction outwards and size, for the light they let in all together.</summary>
    private static readonly (DVec3 Out, double Size)[] Panes =
    [
        (new(-0.848, 0.421, -0.323), 0.62), (new(-0.558, 0.509, -0.655), 0.58), (new(0, 0.551, -0.835), 0.98),
        (new(0.558, 0.509, -0.655), 0.58), (new(0.848, 0.421, -0.323), 0.62), (new(0, 0.995, -0.103), 0.69),
    ];

    /// <summary>
    /// Strength of flood light, glow of the screens and lit lettering on the walls. The browser version computes them but never
    /// hands them to its shader (they are called cpFlood there and cpFlood0 in the shader), so its walls get none of it and
    /// all reference pictures were taken that way. 1 = as it was meant.
    /// </summary>
    private const double WallLights = 0;

    /// <summary>A parameter shared by several materials that is only handed over when it changes.</summary>
    private sealed class Shared(StringName name, params ShaderMaterial[] materials)
    {
        private Vector3 _last = new(float.NaN, 0, 0);

        public void Set(in DVec3 value)
        {
            var v = value.ToGodot();
            if (v == _last) return;
            _last = v;
            foreach (var m in materials) m.SetShaderParameter(name, v);
        }
    }

    /// <summary>The same light for the people in the cabin and their seats (person() of the browser version), who do get flood light and screens.</summary>
    private sealed class PersonLight(ShaderMaterial[] materials)
    {
        public readonly ShaderMaterial[] Materials = materials;
        public readonly Shared Place = new(CockpitRig.Place, materials), Sun = new(CockpitRig.Sun, materials), Flood = new(CockpitRig.Flood, materials),
            Screen = new(CockpitRig.Screen, materials), Bounce = new(CockpitRig.Bounce, materials), Sky = new(SkyLight, materials);
        public Quaternion Turned;
    }

    private readonly ShaderMaterial[] _walls;
    private readonly List<PersonLight> _people = [];
    private Quaternion _turn;
    private readonly Shared _place, _sun, _flood, _screen, _legend, _bounce, _sky, _heat;
    private readonly Glow _floodLamps;
    private readonly Glow[] _buttons = new Glow[Lamps], _screens = new Glow[6];
    private readonly Node3D _stick, _throttle, _plumb;
    private DVec3 _stickAt, _bob = new(0, -1, 0), _bobV;
    private double _throttleAt, _day = -1;

    /// <summary>Lit buttons 0…1: gear, lights, cruise, caution, master.</summary>
    public readonly double[] Lamp = new double[Lamps];
    /// <summary>Brightness of the flood lights, the lettering and the buttons.</summary>
    public double FloodLevel = 0.08, LegendLevel = 0.22, LampLevel = 0.55;

    /// <summary>What glows on the suits in here by itself, as a share of its value outside.</summary>
    public double ScreenShare { get; private set; } = 1;

    /// <summary>Lights materials of the crew (crew_cabin_*.gdshader) like the cabin.</summary>
    public void AddPerson(IEnumerable<ShaderMaterial> materials) => _people.Add(new PersonLight([.. materials]));
    public void RemovePerson(IReadOnlyList<ShaderMaterial> materials) => _people.RemoveAll(p => p.Materials.Contains(materials[0]));

    /// <summary>Shader for a material name of cockpit.glb.</summary>
    public static string? ShaderFor(string material) => WallMaterials.Contains(material) ? "cockpit_wall"
        : material == "glass" ? "cockpit_glass"
        : null;

    public CockpitRig(Node3D root, CockpitScreens screens)
    {
        _walls = [.. WallMaterials.Select(name => ModelMaterials.Find(root, name)[0])];
        foreach (var wall in _walls) wall.SetShaderParameter(SunMirror, wall.ResourceName == "canvas" ? 0.3f : 1f);
        var glass = ModelMaterials.Find(root, "glass")[0];
        _place = new Shared(Place, _walls);
        _sun = new Shared(Sun, _walls);
        _flood = new Shared(Flood, _walls);
        _screen = new Shared(Screen, _walls);
        _legend = new Shared(Legend, _walls);
        _bounce = new Shared(Bounce, _walls);
        _sky = new Shared(SkyLight, [.. _walls, glass]);
        _heat = new Shared(Heat, glass);
        _floodLamps = new Glow(ModelMaterials.Find(root, "flood_lamps")[0]);
        for (var i = 0; i < Lamps; i++) _buttons[i] = new Glow(ModelMaterials.Find(root, LampNames[i])[0]);

        foreach (var node in root.FindChildren("*", nameof(MeshInstance3D), true, false))
        {
            var mesh = (MeshInstance3D)node;
            var name = mesh.Name.ToString();
            var casts = !(name.StartsWith("glass") || name.StartsWith("screen") || name.StartsWith("btn") || name.StartsWith("flood") || name.StartsWith("cabin_detail"));
            // Walls have one side, and three.js casts shadows with the back of things: the sun must not shine through them.
            mesh.CastShadow = casts ? GeometryInstance3D.ShadowCastingSetting.DoubleSided : GeometryInstance3D.ShadowCastingSetting.Off;
            if (!name.StartsWith("screen_")) continue;
            var i = name[^1] - '0';
            var display = new ShaderMaterial { ResourceName = name, Shader = ModelMaterials.Shader("cockpit_screen") };
            var dark = new Color("050607").SrgbToLinear();
            display.SetShaderParameter(ModelMaterials.Color, new Vector4(dark.R, dark.G, dark.B, 1));
            display.SetShaderParameter(ModelMaterials.Roughness, 0.14f);
            display.SetShaderParameter(Picture, screens.Picture(i));
            mesh.MaterialOverride = display;
            _screens[i] = new Glow(display);
        }
        _stick = (Node3D)root.FindChild("stick", true, false);
        _throttle = (Node3D)root.FindChild("throttle", true, false);
        _plumb = (Node3D)root.FindChild("plumb", true, false);
    }

    /// <summary>Moving parts and light; call in Late when the ship has its place.</summary>
    /// <param name="g">Game with the light of this frame.</param>
    /// <param name="dt">Seconds.</param>
    /// <param name="place">Origin of the cabin relative to the camera.</param>
    /// <param name="eye">Exposure the eye is used to, see <see cref="EyeMatch"/>.</param>
    /// <param name="power">Power on board, 0…1.</param>
    /// <param name="heat">Glow of the air outside, 0…1.</param>
    /// <param name="felt">Acceleration in ship axes, m/s².</param>
    /// <param name="stick">Deflection −1…1: pitch, yaw, roll.</param>
    /// <param name="throttle">0…1.</param>
    public void Update(GameCore g, double dt, in DVec3 place, in EyeMatch eye, double power, double heat, in DVec3 felt, in DVec3 stick, double throttle)
    {
        var light = g.Light;
        var toShip = g.Ship.Quat.Inverse();
        // A quaternion and not a matrix: handing over a matrix allocates in C#.
        _place.Set(place);
        var turn = toShip.ToGodot();
        if (turn != _turn)
        {
            _turn = turn;
            foreach (var wall in _walls) wall.SetShaderParameter(Turn, new Vector4(turn.X, turn.Y, turn.Z, turn.W));
        }
        var sun = light.SunDir.Rotate(toShip);
        _sun.Set(sun);

        // Sunlight scattered back inside, the same from everywhere
        double open = 0;
        foreach (var (outwards, size) in Panes) open += Math.Max(0, outwards.Dot(sun)) * size;
        var L = g.Pipeline.RefLum;
        var bounce = light.Sun * (0.075 * open);
        var sky = SurroundingLight.Irradiance(light, new DVec3(0, 0.55, -0.83).Rotate(g.Ship.Quat).Normalized());
        _bounce.Set(bounce + new DVec3(0.5, 0.19, 0.06) * (heat * L));
        _sky.Set(sky);
        _heat.Set(HeatColor * (heat * L * 2));

        // Without sun at the ship the displays are slightly dimmer.
        const double nightDim = 0.85, brightness = 0.6;
        var c = light.Sun;
        var bright = MathX.Clamp(((c.X * 0.2126 + c.Y * 0.7152 + c.Z * 0.0722) / Math.Max(1e-9, L) - 0.1) / 0.9, 0, 1);
        _day = _day < 0 ? bright : _day + (bright - _day) * (1 - Math.Exp(-dt * 0.8));
        var dim = nightDim + (1 - nightDim) * _day;
        _flood.Set(FloodColor * (WallLights * FloodLevel * eye.Luminance(0.01)));
        _floodLamps.Set(FloodColor * (FloodLevel * 0.13 * eye.Luminance(1)));
        _legend.Set(LegendColor * (WallLights * LegendLevel * eye.Luminance(0.4)));
        _screen.Set(ScreenColor * (WallLights * brightness * dim * 0.32 * MathX.Clamp(power * 1.2, 0, 1) * eye.Luminance(1)));
        if (_people.Count > 0)
        {
            ScreenShare = eye.Luminance(1) / Math.Max(L, 1e-6);
            var flood = FloodColor * (FloodLevel * eye.Luminance(0.01));
            var screens = ScreenColor * (brightness * dim * 0.32 * MathX.Clamp(power * 1.2, 0, 1) * eye.Luminance(1));
            foreach (var p in _people) Light(p, place, turn, sun, flood, screens, bounce, sky);
        }
        foreach (var display in _screens) display.Set(power > 0 ? dim * brightness * eye.Luminance(4) : 0);
        for (var i = 0; i < Lamps; i++) _buttons[i].Set(Lamp[i] * LampLevel * dim * eye.Luminance(1));

        var e = 1 - Math.Exp(-dt * 14);
        _stickAt = _stickAt.Lerp(new DVec3(MathX.Clamp(stick.X, -1, 1), MathX.Clamp(stick.Y, -1, 1), MathX.Clamp(stick.Z, -1, 1)), e);
        _stick.Quaternion = DQuat.FromEuler(-_stickAt.X * 0.26, -_stickAt.Y * 0.3, -_stickAt.Z * 0.26).ToGodot();
        _throttleAt += (throttle - _throttleAt) * e;
        _throttle.Quaternion = DQuat.FromAxisAngle(DVec3.UnitX, -0.42 * _throttleAt + 0.1).ToGodot();
        Swing(dt, felt);
    }

    private static void Light(PersonLight p, in DVec3 place, Quaternion turn, in DVec3 sun, in DVec3 flood, in DVec3 screens, in DVec3 bounce, in DVec3 sky)
    {
        p.Place.Set(place);
        p.Sun.Set(sun);
        p.Flood.Set(flood);
        p.Screen.Set(screens);
        p.Bounce.Set(bounce);
        p.Sky.Set(sky);
        if (turn == p.Turned) return;
        p.Turned = turn;
        foreach (var m in p.Materials) m.SetShaderParameter(Turn, new Vector4(turn.X, turn.Y, turn.Z, turn.W));
    }

    /// <summary>For cuts: the bob comes to rest, daylight is taken afresh.</summary>
    public void Settle(double dt, in DVec3 felt)
    {
        _day = -1;
        Swing(dt, felt);
    }

    /// <summary>Plumb bob: a pendulum in the acceleration one feels. Weightless it drifts slowly.</summary>
    private void Swing(double dt, in DVec3 felt)
    {
        const double length = 0.21;
        var n = Math.Min(6, (int)Math.Ceiling(dt / 0.012));
        var h = Math.Min(dt, 0.08) / Math.Max(1, n);
        for (var i = 0; i < n; i++)
        {
            var a = (-felt).ClampLength(0, 40).AddScaled(new DVec3(0, -1, 0), 0.02) / length;
            a = a.AddScaled(_bob, -a.Dot(_bob));
            _bobV = _bobV.AddScaled(a, h) * Math.Exp(-h * 0.55);
            _bob = _bob.AddScaled(_bobV, h).Normalized();
            _bobV = _bobV.AddScaled(_bob, -_bobV.Dot(_bob));
            // Not through panes and frame
            if (_bob.Y > -0.45)
            {
                _bobV.Y *= -0.3;
                _bob.Y = -0.45;
                _bob = _bob.Normalized();
            }
            if (_bob.Z < -0.62)
            {
                _bobV.Z *= -0.35;
                _bob.Z = -0.62;
                _bob = _bob.Normalized();
            }
        }
        _plumb.Quaternion = DQuat.FromUnitVectors(new DVec3(0, -1, 0), _bob).ToGodot();
    }
}

/// <summary>
/// Links what glows in the cabin to the real exposure of the picture instead of the sun at this place, or it would burn out
/// in the dark (EYE and cpA() in cockpitScreens.ts).
/// </summary>
/// <param name="Exposure">Measured exposure times all gains; 0 = not known yet.</param>
/// <param name="RefLum">PipelineState.RefLum.</param>
public readonly record struct EyeMatch(double Exposure, double RefLum)
{
    /// <summary>Luminance that looks as bright as refLum at the usual daylight exposure, at most limit times refLum.</summary>
    public double Luminance(double limit) => Exposure > 0 ? Math.Min(1 / Exposure, RefLum * limit) : RefLum;
}
