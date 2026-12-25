using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Game;

/// <summary>
/// Port of the class CloudSystem in src/render/clouds.ts without its shaders: which world has clouds as a volume right now,
/// how dense they are at the camera, the light on ship and figures inside them, brightness of the picture near worlds of
/// clouds. Clouds.Lightning.cs has the flashes, <see cref="CloudNumbers"/> what the shaders get, <see cref="CloudField"/> the density.
/// </summary>
/// <remarks>The picture (CloudStage) draws while <see cref="Enabled"/>.</remarks>
public sealed partial class Clouds : IClouds
{
    /// <summary>Particles near the camera.</summary>
    public const int FlurryCount = 700;

    private readonly GameCore g;
    private readonly Func<GameTask<CloudTiles>>? _load;
    private readonly Func<double> _seconds;
    private readonly RetryPause _retry = new();
    private bool _loading, _biased;
    private DVec3 _sun, _sky, _up = DVec3.UnitY, _east = DVec3.UnitX, _north = DVec3.UnitZ;

    public string Name => "clouds";
    /// <summary>The volume is drawn in this frame.</summary>
    public bool Enabled { get; private set; }
    /// <summary>Body with a volume, or null.</summary>
    public string? Id { get; private set; }
    /// <summary>How much of the volume is there, 0…1.</summary>
    public double Fade { get; private set; }
    /// <summary>Density at the camera, 0…1.</summary>
    public double Here { get; private set; }
    /// <summary>Range of sight in m.</summary>
    public double Visibility { get; private set; } = 1e6;
    /// <summary>How deep the camera is in a dark streak of Venus, 0…1.</summary>
    public double StreakHere { get; private set; }
    /// <summary>Distance in m at which transparent things without a depth of their own count, for the haze in front of them.</summary>
    public double OverlayZ { get; set; } = 40;
    /// <summary>The camera is above all clouds.</summary>
    public bool AboveAll { get; private set; } = true;
    /// <summary>Height of the camera above the ellipsoid in m.</summary>
    public double Altitude { get; private set; }

    /// <summary>uSunC and uSky: light on the clouds.</summary>
    public DVec3 Sun => _sun;
    public DVec3 Sky => _sky;
    /// <summary>uUp, uE1, uN1: axes at the camera.</summary>
    public DVec3 Up => _up;
    public DVec3 East => _east;
    public DVec3 North => _north;
    /// <summary>The past pictures are worth nothing: another world, or the clouds were left.</summary>
    public bool Fresh { get; set; } = true;

    /// <summary>Density at any place, clearing for the herd, drift of the cells.</summary>
    public CloudField Field { get; } = new();
    public Flurry Flurry { get; } = new();
    public IVenusStreaks Streaks => Field.Streaks;

    /// <param name="g">The game.</param>
    /// <param name="load">Loads the pictures of structure for the processor; null = never any clouds.</param>
    /// <param name="seconds">uTime of the shaders; null = the time of the game.</param>
    public Clouds(GameCore g, Func<GameTask<CloudTiles>>? load = null, Func<double>? seconds = null)
    {
        this.g = g;
        _load = load;
        _seconds = seconds ?? (() => g.Time);
    }

    /// <summary>The scene in the clouds of Jupiter belongs to the system "cloudlife".</summary>
    public ISite? Scene(string id) => g.Get<CloudLife>("cloudlife")?.Scene(id);

    public void OnRef(string from, string to) => Fresh = true;

    /// <summary>Density 0…1 (share of the full extinction) at a true position on the reference body.</summary>
    public double Density(in DVec3 p)
    {
        Field.Seconds = _seconds();
        return Field.Density(p, g.World.Ref);
    }

    public void Late(double dt)
    {
        var body = g.World.Ref;
        var look = CloudLooks.Find(body.Id);
        var p = g.World.Camera;
        var altitude = look is null ? 1e12 : p.Length - g.EllipsoidRadius(p);
        Enabled = false;
        Id = null;
        Here = 0;
        StreakHere = 0;
        Visibility = 1e6;
        Flurry.Hide();
        Tone(body, look, altitude, dt);
        if (look is null || altitude > look.In1)
        {
            Fresh = true;
            Fade = 0;
            if (look is not null && altitude < 3e6) Load();
            return;
        }
        if (Field.Tiles is null)
        {
            Load();
            return;
        }
        if (g.Get<IGas>("gas")?.View(body.Id) is not { HasMap: true } globe) return;

        Id = body.Id;
        Enabled = true;
        Altitude = altitude;
        AboveAll = altitude > look.Top;
        globe.HideGlobe = !AboveAll;
        Fade = 1 - MathX.Smoothstep(look.In0, look.In1, altitude);
        Field.Wind += dt * 14;
        var light = g.Light;
        _sun = light.Sun;
        _sky = light.AmbientSky;
        Axes(p, body);
        var mu = _up.Dot(light.SunDir);
        if (body.Id != "venus") Moonlight(mu);
        Lightning(dt, mu, light.SunRaw.X, body.Id);
        if (altitude >= look.Top + 2e4) return;

        Here = Density(p);
        Visibility = 3.9 / (look.Ext * Here + look.Haze);
        if (body.Id == "venus") LightInVenus(p, look, altitude, mu);
        else LightInGas(p, body, look, mu);
        DVec3 colour = body.Id switch
        {
            "venus" => new(1, 0.9, 0.66),
            "neptune" or "uranus" => new(0.85, 0.96, 1),
            _ => new(1, 0.97, 0.92),
        };
        Flurry.Update(g, p, Here * MathX.Smoothstep(0, 0.1, Here), 0.34 * (light.Sun.X + light.AmbientSky.X) / Math.PI, DVec3.Zero, dt, colour);
    }

    /// <summary>Near worlds of clouds: the meter aims at a middle grey, but clouds should look almost white.</summary>
    private void Tone(BodyDef body, CloudLook? look, double altitude, double dt)
    {
        var state = g.Pipeline;
        var approach = 1 - Math.Exp(-dt * 2);
        var far = g.World.Camera.Length - body.R;
        if ((look is not null || body.Id == "earth") && far < body.R * 12 && g.Mode != "menu")
        {
            _biased = true;
            var u = look is null ? 0 : MathX.Smoothstep(look.Top, look.In1, altitude);
            var extra = body.Id switch
            {
                "earth" => 0.35 * MathX.Smoothstep(6e4, 2.5e5, far),
                "venus" => 1.05 - 0.3 * u,
                _ => 0.8 + 0.2 * u,
            };
            state.ExposureBias += (1 + extra - state.ExposureBias) * approach;
        }
        else if (_biased)
        {
            state.ExposureBias += (1 - state.ExposureBias) * approach;
            if (Math.Abs(state.ExposureBias - 1) >= 0.01) return;
            state.ExposureBias = 1;
            _biased = false;
        }
    }

    private void Axes(in DVec3 p, BodyDef body)
    {
        _up = new DVec3(p.X, p.Y / ((1 - body.Flat) * (1 - body.Flat)), p.Z).Normalized();
        var east = new DVec3(p.Z, 0, -p.X);
        if (east.LengthSq < 1) east = DVec3.UnitX;
        _east = east.Normalized();
        _north = _up.Cross(_east);
    }

    /// <summary>Night: the glow of the large moons.</summary>
    private void Moonlight(double mu)
    {
        var light = g.Light;
        var n = light.SunRaw.X * 0.0045 * (1 - MathX.Smoothstep(-0.16, 0.1, mu));
        var glow = new DVec3(n * 0.95, n, n * 1.12);
        _sky += glow;
        light.AmbientSky += glow;
        light.AmbientGround += glow;
    }

    /// <summary>The sun inside the clouds of Venus is no more than a glow that turns orange with depth, darker in the streaks.</summary>
    private void LightInVenus(in DVec3 p, CloudLook look, double altitude, double mu)
    {
        var light = g.Light;
        StreakHere = Field.Streaks.Strength(p);
        double E = light.SunRaw.X, above = CloudField.VenusAbove(altitude), flux = 1 / (1 + 0.18 * above);
        double direct = Math.Exp(-above / Math.Max(mu, 0.05) * 0.45), dark = 1 - 0.55 * StreakHere;
        _sun = light.SunRaw * MathX.Smoothstep(-0.1, 0.02, mu);
        light.Sun = new DVec3(E * direct * dark, E * 0.97 * direct * dark, E * 0.9 * direct * dark);
        double green = Math.Exp(-above * 0.013), blue = Math.Exp(-above * 0.036);
        var k = E * flux * MathX.Smoothstep(-0.1, 0.06, mu) * (0.3 + 0.7 * Math.Max(mu, 0)) * dark;
        light.AmbientSky = new DVec3(k, k * 0.86 * green, k * 0.62 * blue);
        light.AmbientGround = new DVec3(k * 0.72, k * 0.56 * green, k * 0.33 * blue);
        Visibility = 3.9 / (look.Ext * Math.Max(Here, 0.03));
    }

    /// <summary>Shadow of the clouds towards the sun, light from all around inside them, light from the clouds below.</summary>
    private void LightInGas(in DVec3 p, BodyDef body, CloudLook look, double mu)
    {
        var light = g.Light;
        double depth = 0, way = 0, step = 1500;
        for (var i = 0; i < 4; i++)
        {
            depth += Density(p.AddScaled(light.SunDir, way + step * 0.5)) * step * look.Ext;
            way += step;
            step *= 2.6;
        }
        var left = Math.Exp(-depth * 0.8);
        var from = Math.Max(mu, 0) * 0.55 + 0.05 * MathX.Smoothstep(-0.1, 0.06, mu);
        var reflected = light.SunRaw * from * new DVec3(body.Albedo[0], body.Albedo[1], body.Albedo[2]);
        light.Sun *= left;
        light.AmbientSky += reflected * (0.35 + 0.9 * (1 - left));
        light.AmbientGround = reflected * 1.1;
    }

    private void Load()
    {
        if (_loading || Field.Tiles is not null || _load is null || !_retry.Due) return;
        _loading = true;
        _ = LoadTiles();
    }

    private async GameTask LoadTiles()
    {
        try
        {
            Field.Tiles = await _load!();
            _retry.Ok();
        }
        catch (Exception e)
        {
            _retry.Fail();
            g.Warn("clouds", e);
        }
        finally
        {
            _loading = false;
        }
    }
}
