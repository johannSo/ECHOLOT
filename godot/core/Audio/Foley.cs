using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Audio;

/// <summary>
/// Port of src/audio/foley.ts: everything that sounds in the world, and only on the way on which it can sound there. Outside in
/// the vacuum nothing carries but ground, boots and suit. Lasting sounds follow the readings of ship, suit and capsule (this
/// file), single ones come from chance (Foley.Chance) and from events (Foley.Events).
/// </summary>
public sealed partial class Foley(GameCore game, IAudioEngine engine, GameEar ear, Rng rng)
{
    private const double Bar = AudioManifest.BarSeconds;
    private const double Open = MediumPaths.Open;
    /// <summary>s between two settings of the lasting sounds.</summary>
    private const double Every = 0.05;

    /// <summary>A creature that is heard from nearby.</summary>
    private sealed record Creature(string Site, string Anchor, string Body, double Range)
    {
        /// <summary>How close, 0…1.</summary>
        public double Near;
    }

    private readonly GameCore g = game;
    private readonly IAudioEngine e = engine;
    private readonly Creature _fans = new("damascus", "fans", "enceladus", 30), _film = new("ligeia", "film", "titan", 45), _floater = new("jupiter_wolken", "schweber", "jupiter", 1500);

    private double _powerTo = 1, _powerRate = 0.6;
    private Medium _medium = Medium.Menu;
    /// <summary>How dense the air outside is, in twelve steps; -1 = not yet known.</summary>
    private double _airStep = -1;
    private double _wait;
    private string? _wind;
    private double _gustT, _gust = 0.5, _gustTo = 0.5;
    private double _slowT;
    private bool _diving, _rising, _scanning;
    private double _effort;
    /// <summary>s until the power is back.</summary>
    private double _dead;

    /// <summary>Electric power on board, 0…1.</summary>
    public double Power { get; private set; } = 1;
    /// <summary>The beam is charging at an opponent, 0…1: the searching noise steps back.</summary>
    public double Charging { get; set; }
    /// <summary>Noise of a carrier tone, 0…1; -1 = the Listener plays heartbeats.</summary>
    public double Hiss { get; set; } = -1;
    /// <summary>Choir of light below the ice of Triton, 0…1.</summary>
    public double Choir { get; set; }

    private double Random(double a, double b) => a + rng.Next() * (b - a);

    private void Set(string id, double gain, double rate = 1, double lowpass = Open, string? key = null) =>
        e.Loop(id, key).Set(new LoopSettings { Gain = gain, Rate = rate, Lowpass = lowpass });

    /// <summary>A single sound.</summary>
    public IShot One(string id, double gain = 1, double rate = 1, double lowpass = Open, double pan = 0, double? at = null, Category? bus = null) =>
        e.Play(id, new PlayOptions { Gain = gain, Rate = rate, Lowpass = lowpass, Pan = pan, At = at, Bus = bus });

    /// <summary>
    /// Air pressure in Pa. The readings of the ship stand still while the player is outside, and after loading they are old: out
    /// there it comes straight from the atmosphere.
    /// </summary>
    public double Pressure
    {
        get
        {
            if (!ear.Outside) return g.Ship.Pressure;
            var body = g.World.Ref;
            if (body.Atmo is not { } air) return 0;
            return g.Atmos is { } here && here.Body.Id == body.Id ? here.Pressure(g.Ship.Alt) : air.P0;
        }
    }

    private bool Submerged => ear.Diving || _diving;

    private void FollowMedium()
    {
        var p = Pressure;
        Medium m;
        if (g.Mode is "menu" or "boot") m = Medium.Menu;
        else if (ear.Outside) m = p > 100 ? Medium.SuitAir : Medium.SuitVacuum;
        else if (Submerged) m = Medium.Water;
        else if (ear.Chase && g.Mode != "cruise") m = p > 150 ? Medium.ChaseAir : Medium.ChaseVacuum;
        else m = Medium.Cabin;
        // Dense air carries more, and higher sounds. The air of Mars (6 hPa of CO₂) is quiet and swallows everything above 1 to 2 kHz; very dense air becomes dull again.
        var k = MathX.Round(MathX.Saturate((Math.Log10(Math.Max(p, 1)) - 1.7) / 3.3) * 12) / 12;
        var airy = m is Medium.SuitAir or Medium.ChaseAir;
        if (m == _medium && (!airy || k == _airStep)) return;
        _airStep = k;
        OutsideAir? air = airy ? new OutsideAir(0.3 + 0.7 * k, p > 1e6 ? 3400 : p > 1.2e5 ? 5400 : 500 * Math.Pow(18, k)) : null;
        var before = _medium;
        _medium = m;
        e.SetMedium(m, before == Medium.Menu ? 1.5 : m == Medium.Water || before == Medium.Water ? 2 : 0.7, air);
    }

    /// <param name="dt">0 in the pause.</param>
    /// <param name="ambience">0…1</param>
    public void Update(double dt, double ambience)
    {
        if (!e.Running) return;
        FollowMedium();
        if (dt <= 0) return;
        Power += MathX.Sign(_powerTo - Power) * Math.Min(Math.Abs(_powerTo - Power), dt * _powerRate);
        _dead = Math.Max(0, _dead - dt);
        Chance(dt, ambience);
        _wait -= dt;
        if (_wait > 0) return;
        var step = Every - _wait;
        _wait = Every;
        Loops(step, ambience);
    }

    private void Loops(double dt, double ambience)
    {
        var on = g.Mode is not ("menu" or "boot");
        var sub = on && Submerged;
        var ship = on && !sub ? 1.0 : 0;
        var p = Pressure;
        var density = MathX.Saturate((Math.Log10(Math.Max(p, 1)) - 1.5) / 3.5);
        Cabin(ship, ambience);
        Engines(ship, density);
        Air(dt, on && !sub, ship, p, density);
        Suit(dt, on, ambience);
        Capsule(sub, ambience);
        Creatures(dt);
        Listener(on, ambience);
    }

    /// <summary>Ventilation, electronics, pumps.</summary>
    private void Cabin(double ship, double ambience)
    {
        var power = Power * (_dead > 0 ? 0 : 1);
        var seat = ship * (ear.Outside ? 0 : 1) * power;
        Set("cabin_loop", seat * (0.75 + 0.25 * ambience) * ambience, 0.8 + 0.2 * power);
        Set("avionics_loop", seat * 0.8 * ambience, 0.7 + 0.3 * power);
        Set("pump_loop", seat * ambience * (0.45 + 0.55 * MathX.Smoothstep(-0.2, 0.5, Math.Sin(e.Now * 0.11) + 0.4 * Math.Sin(e.Now * 0.047))));
    }

    /// <summary>Through the structure, and in air also as thunder from outside.</summary>
    private void Engines(double ship, double density)
    {
        var s = g.Ship;
        var main = ship * MathX.Saturate(s.ThrMain);
        var lift = ship * MathX.Saturate(s.ThrLift);
        var both = Math.Max(main, lift * 0.7);
        Set("engine_main_loop", main > 0.01 ? 0.3 + 1.05 * Math.Pow(main, 0.7) : 0, 0.82 + 0.28 * main, 420 + 9000 * main * main);
        Set("engine_lift_loop", lift > 0.01 ? 0.3 + 0.9 * Math.Pow(lift, 0.7) : 0, 0.88 + 0.2 * lift, 600 + 7000 * lift);
        Set("engine_atmo_loop", both * density * 0.8, 0.85 + 0.2 * both);
        var way = ear.CruiseProgress;
        var cruise = ear.Cruising ? MathX.Saturate(way * 12) * MathX.Saturate((1 - way) * 9) : 0;
        Set("cruise_loop", ship * cruise * 0.62, 0.9 + 0.12 * cruise);
    }

    /// <summary>Loop of the wind of a world, and how strong it is at rest.</summary>
    private static (string Id, double Calm)? Wind(string body) => body switch
    {
        "mars" => ("wind_mars_loop", 0.65),
        "titan" => ("wind_titan_loop", 0.34),
        "venus" => ("wind_venus_loop", 0.45),
        "earth" => ("wind_titan_loop", 0.3),
        "jupiter" => ("wind_jupiter_loop", 0.5),
        "saturn" => ("wind_jupiter_loop", 0.45),
        "uranus" => ("wind_jupiter_loop", 0.4),
        "neptune" => ("wind_jupiter_loop", 0.55),
        _ => null,
    };

    /// <summary>Air at the hull: pressure of the airstream, gusts, glow.</summary>
    private void Air(double dt, bool heard, double ship, double p, double density)
    {
        var s = g.Ship;
        var outside = ear.Outside;
        _gustT -= dt;
        if (_gustT <= 0)
        {
            _gustT = Random(1.5, 6);
            _gustTo = Math.Pow(rng.Next(), 1.6);
        }
        _gust += (_gustTo - _gust) * Math.Min(1, dt * 0.7);
        var wind = Wind(g.World.Ref.Id);
        var v = outside ? 0 : s.Speed;
        var press = MathX.Saturate((Math.Log10(p * v * v + 1) - 5.4) / 4.4);
        var calm = wind is { } w && p > 100 ? w.Calm * density * (0.35 + 0.65 * _gust) : 0;
        if (_wind is not null && _wind != wind?.Id) Set(_wind, 0);
        _wind = wind?.Id;
        if (_wind is not null)
        {
            var gain = heard ? Math.Max(calm, Math.Pow(press, 1.4)) * (outside || s.Landed ? 0.9 : 1) : 0;
            Set(_wind, gain, 0.85 + 0.3 * press + 0.12 * _gust, 900 + 9000 * Math.Max(press, _gust * 0.5));
        }
        var heat = ship * MathX.Smoothstep(0.03, 0.9, s.HullHeat);
        Set("entry_loop", heat * 1.25, 0.8 + 0.35 * heat, 500 + 9000 * heat);
    }

    /// <summary>Fan and breath; the breath follows the effort and becomes short when there is little oxygen.</summary>
    private void Suit(double dt, bool on, double ambience)
    {
        var outside = ear.Outside;
        var worn = outside ? 1.0 : 0;
        var gasping = outside ? MathX.Saturate((0.25 - ear.O2) * 5) : 0;
        var exertion = ear.Exertion;
        _effort += (Math.Max(exertion, gasping) - _effort) * Math.Min(1, dt * (0.25 + 0.5 * exertion));
        var x = MathX.Saturate(_effort);
        var breath = 0.3 + 0.7 * ambience;
        Set("suit_fan_loop", worn * (0.35 + 0.65 * ambience) * ambience);
        Set("breath_calm_loop", worn * breath * Math.Cos(x * 1.45) * 0.8, 0.94 + 0.3 * x);
        Set("breath_exert_loop", worn * breath * Math.Sin(x * 1.45) * 0.85, 0.82 + 0.35 * x);
        var jet = outside ? MathX.Saturate(ear.Jet / 3) : 0;
        Set("geyser_loop", jet * 0.35, 1.5, 1400, "suitjet");
        Set("geyser_loop", on ? MathX.Saturate(ear.Plume * 3) * (outside ? 0.8 : 0.5) : 0, 0.8, outside ? 900 : 700, "plume");
    }

    /// <summary>The capsule below the ice.</summary>
    private void Capsule(bool sub, double ambience)
    {
        var speed = sub ? ear.DiveSpeed : 0;
        var free = sub && ear.InWater;
        var thrust = MathX.Saturate(ear.DiveThrust ?? speed * 0.4);
        Set("underwater_loop", sub ? 0.22 + 0.4 * ambience : 0);
        Set("capsule_motor_loop", free ? (0.06 + 0.8 * thrust) * (0.35 + 0.65 * ambience) : 0, 0.8 + 0.35 * thrust + Math.Min(0.2, speed * 0.04));
        Set("melt_loop", sub && !free && !_rising ? 0.65 : 0);
    }

    private void Creatures(double dt)
    {
        _slowT -= dt;
        if (_slowT <= 0)
        {
            _slowT = 0.25;
            Approach(_fans);
            Approach(_film);
            Approach(_floater);
        }
        Set("fan_shimmer_loop", _fans.Near * 0.8);
        Set("film_resonance_loop", _film.Near * 0.8);
    }

    private void Approach(Creature c)
    {
        c.Near = 0;
        if (g.World.Ref.Id != c.Body || g.Mode == "cruise" || ear.Place(c.Site, c.Anchor) is not { } p) return;
        var d = (p - g.View.Pos).Length / c.Range;
        var near = 1 / (1 + d * d * d);
        c.Near = near < 0.02 ? 0 : near;
    }

    /// <summary>Noise of the Listener, which steps back behind the signal, and the beam.</summary>
    private void Listener(bool on, double ambience)
    {
        var noise = Hiss < 0 ? 0.9 - 0.7 * ear.Level : 0.95 * Hiss;
        Set("rx_loop", on && ear.ListenerOn ? noise * (0.35 + 0.65 * ambience) : 0, 1, 900 + 2200 * ear.Level);
        Set("scan_loop", _scanning && on ? 0.55 * (1 - 0.7 * Charging) : 0);
    }
}
