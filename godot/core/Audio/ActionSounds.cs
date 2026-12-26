using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Audio;

/// <summary>
/// Port of src/audio/action.ts: fight, building, thrills. Hangs on events and on the state of the systems, which never call a sound
/// themselves. What stands in the world is heard in two ways: through ground and boots (dull, everywhere, but only while one
/// stands) and through the air where there is some (thin and dull on Mars, dense and clear on Titan; the medium of the engine
/// sets level and cut-off). Beam and counter sound in the helmet. ActionSounds.Events holds the events.
/// </summary>
public sealed partial class ActionSounds(GameCore game, IAudioEngine engine, Foley foley, GameEar ear, Rng rng)
{
    private const double Open = MediumPaths.Open;

    private readonly GameCore g = game;
    private readonly IAudioEngine e = engine;
    private readonly HashSet<string> _loaded = [];
    private readonly List<IShot> _open = [], _hit = [], _fall = [];
    private double _hitT = -1e9, _jamT = -1e9, _fellT = -1e9;
    private double _clickT, _creakT = 3, _groupT;
    private double _progress, _chargeT = -1e9;
    private double _drive, _tone, _gust, _contact = 1;
    private bool _rolling;
    private DVec3 _machine;
    /// <summary>Distance (m) and direction (-1…1) of what was asked last, see <see cref="Bearing"/>.</summary>
    private double _d = 6, _pan;

    /// <summary>The beam is charging right now, 0…1: the searching noise steps back.</summary>
    public double Charge { get; private set; }

    /// <summary>A fight that is running, 0…1, for the music.</summary>
    public double Heat => Math.Min(1, ear.Heat);

    /// <summary>Noise of the Listener on a carrier tone: everything far away, silence at the best place.</summary>
    public double Hiss => Math.Pow(1 - MathX.Saturate(_tone), 0.75);

    private double Random(double a, double b) => a + rng.Next() * (b - a);

    // ---------- Place ----------

    /// <summary>Direction and distance of a true point from the ear.</summary>
    private void Bearing(DVec3? p)
    {
        if (p is not { } point)
        {
            _d = 6;
            _pan = 0.001;
            return;
        }
        var to = point - g.View.Pos;
        _d = to.Length;
        _pan = 0.8 * to.Dot(DVec3.UnitX.Rotate(g.View.Quat)) / Math.Max(_d, 1.5);
        if (_pan == 0 || double.IsNaN(_pan)) _pan = 0.001;
    }

    /// <summary>How sound from a place reaches the ear.</summary>
    /// <param name="Delay">s until it begins there.</param>
    /// <param name="From">Where to begin in the file, s.</param>
    /// <param name="Ground">Share of the way through the ground, and Air through the air.</param>
    internal readonly record struct Way(double Rate = 1, double Delay = 0, double From = 0, double Ground = 1, double Air = 1)
    {
        public Way() : this(1) { }
    }

    /// <summary>Speed of sound outside in m/s.</summary>
    private double SpeedOfSound => g.World.Ref.Id switch { "mars" => 240, "titan" => 194, "venus" => 410, _ => 340 };

    private double GroundCut => 900 / (1 + _d / 45);
    private double AirCut(double pressure) => pressure > 5e4 ? 14000 / (1 + _d / 70) : 2600 / (1 + _d / 14);

    /// <summary>A sound at a place.</summary>
    /// <param name="reach">Distance in m at which it has fallen to one half.</param>
    /// <param name="into">Remembers what is playing instead of what was in it.</param>
    internal void World(string id, DVec3? pos, double gain, double reach, Way way, List<IShot>? into = null)
    {
        into?.Clear();
        Bearing(pos);
        var p = foley.Pressure;
        var k = gain / (1 + Math.Pow(_d / reach, 1.5));
        var now = e.Now + way.Delay;
        if (way.Ground > 0) Play(k * way.Ground, GroundCut, Category.Ground, now);
        if (p > 100 && way.Air > 0) Play(k * way.Air, AirCut(p), Category.Air, now + _d / SpeedOfSound);

        void Play(double level, double lowpass, Category bus, double at)
        {
            var shot = e.Play(id, new PlayOptions { Gain = level, Rate = way.Rate, From = way.From, Pan = _pan, Lowpass = lowpass, Bus = bus, At = at });
            into?.Add(shot);
        }
    }

    private void World(string id, DVec3? pos, double gain, double reach) => World(id, pos, gain, reach, new Way());

    private static void Cut(List<IShot> shots, double fade = 0.12)
    {
        foreach (var shot in shots) shot.Stop(fade);
        shots.Clear();
    }

    private void Loop(string id, double gain, double rate = 1, double lowpass = Open, double t = 0.25) =>
        e.Loop(id).Set(new LoopSettings { Gain = gain, Rate = rate, Lowpass = lowpass, T = t });

    /// <summary>A lasting sound with a direction.</summary>
    private void Loop(string id, string key, Category bus, double gain, double rate, double lowpass) =>
        e.Loop(id, key, new LoopOptions { Bus = bus, Pan = true }).Set(new LoopSettings { Gain = gain, Rate = rate, Lowpass = lowpass, Pan = _pan, T = 0.25 });

    // ---------- Lasting sounds ----------

    /// <summary>Once per frame: soles on the ground, and the Geiger counter.</summary>
    public void Frame(double dt)
    {
        var outside = ear.Outside;
        var contact = (outside ? ear.FootHeight > 0.03 : !g.Ship.Landed) ? 0 : 1;
        if (contact != _contact)
        {
            _contact = contact;
            e.SetContact(contact);
        }
        // Distances by chance as in real decay, planned a little ahead
        var rate = ear.Geiger;
        if (!(rate > 0) || dt <= 0)
        {
            _clickT = 0;
            return;
        }
        if (_clickT < e.Now) _clickT = e.Now + Pause(rate);
        for (var i = 0; i < 6 && _clickT < e.Now + 0.05; i++)
        {
            foley.One("geiger", (outside ? 0.75 : 0.45) * Random(0.6, 1), Random(0.96, 1.05), Open, 0.25, _clickT);
            _clickT += Math.Max(0.012, Pause(rate));
        }
        if (_clickT > e.Now + 1.5 / rate + 3) _clickT = 0;
    }

    private double Pause(double rate) => -Math.Log(1 - rng.Next()) / rate;

    /// <summary>Twenty times a second.</summary>
    public void Update(double dt, double ambience)
    {
        _groupT -= dt;
        if (_groupT <= 0)
        {
            _groupT = 1;
            LoadGroups();
        }
        Drive(dt);
        Beam();
        Carrier(ambience);
        Storm(dt);
        if (_fall.Count > 0 && e.Now - _fellT > 6) Cut(_fall, 0.5);
    }

    /// <summary>Loads what may be heard soon.</summary>
    private void LoadGroups()
    {
        var outside = ear.Outside;
        var body = g.World.Ref.Id;
        if (outside || ear.Machine is not null) Need("machine");
        if (outside) Need("build");
        if (body == "jupiter" && g.Mode == "flight") Need("bolt");
        if (ear.IceAround) Need("ice");
        if (body == "titan") Need("storm");
    }

    private void Need(string group)
    {
        if (!e.Running || !_loaded.Add(group)) return;
        _ = e.Preload(group);
    }

    /// <summary>A prospector on its way: gear and six wheels, through ground and air.</summary>
    private void Drive(double dt)
    {
        double want = 0;
        var machine = ear.Machine;
        if (machine is { Drives: true } m) want = m.V is { } v ? MathX.Smoothstep(0.02, 0.9, Math.Abs(v)) * 0.85 + Math.Min(0.35, Math.Abs(m.Turn) * 0.5) : 1;
        _drive = MathX.Damp(_drive, Math.Min(1, want), want > _drive ? 6 : 9, dt);
        if (_drive < 0.004) _drive = 0;
        if (_drive > 0 && machine is not null) _machine = machine.Value.Pos;
        if (_drive <= 0 && !_rolling) return;
        _rolling = _drive > 0;
        Bearing(_machine);
        var p = foley.Pressure;
        double k = _drive / (1 + Math.Pow(_d / 9, 1.5)), rate = 0.72 + 0.32 * _drive;
        Loop("schuerfer_drive_loop", "drive_ground", Category.Ground, k * 1.5, rate, GroundCut);
        Loop("schuerfer_drive_loop", "drive_air", Category.Air, p > 100 ? k * 1.1 : 0, rate, AirCut(p));
    }

    /// <summary>The beam on an opponent: rises with the progress and is silent as soon as nothing grows any more.</summary>
    private void Beam()
    {
        var on = ear.Beaming;
        var progress = on ? ear.BeamProgress : 0;
        if (on && progress > _progress + 1e-4) _chargeT = e.Now;
        _progress = progress;
        Charge = on && e.Now - _chargeT < 0.16 ? 0.25 + 0.75 * MathX.Saturate(progress) : 0;
        Loop("beam_hit_loop", Charge > 0 ? 0.35 + 0.75 * progress : 0, 0.75 * Math.Pow(2, 1.35 * progress), 1400 + 9000 * progress, Charge > 0 ? 0.1 : 0.06);
    }

    /// <summary>Carrier tone: above, the tone wins; the noise only goes at the very end, as in an FM receiver (foley).</summary>
    private void Carrier(double ambience)
    {
        _tone = ear.Tone && g.Mode != "menu" ? ear.Level : 0;
        var speech = e.IsVoicePlaying ? 0.45 : 1;
        // Slow, uneven fading, nothing that sounds like a beat
        var fading = 1 - 0.4 * (1 - _tone) * (0.5 + 0.25 * Math.Sin(e.Now * 1.45) + 0.25 * Math.Sin(e.Now * 2.31 + 1));
        var loud = _tone * _tone;
        Loop("carrier_loop", _tone > 0.01 ? 1.25 * (0.05 + 0.95 * loud) * fading * speech * (0.4 + 0.6 * ambience) : 0, 1, 520 + 5500 * loud, 0.12);
    }

    /// <summary>Gust front: first a distant, dull rolling, then it breaks in.</summary>
    private void Storm(double dt)
    {
        var phase = ear.StormPhase;
        var blowing = ear.Gust;
        var near = phase == "zieht auf" ? 0.1 + 0.4 * MathX.Saturate((ear.StormHeat - 0.18) * 2) : 0;
        var want = phase is null || (phase == "aus" && !(blowing > 0.01)) ? 0 : Math.Max(near, blowing);
        _gust = MathX.Damp(_gust, want, 3, dt);
        if (_gust < 0.004) _gust = 0;
        var here = phase == "da" || blowing > near;
        Loop("gust_loop", _gust * 1.35, 0.86 + 0.26 * _gust, here ? 1200 + 9000 * _gust : 260 + 900 * near);
        if (_gust <= 0.25 || !here || ear.Anchors.Count == 0 || ear.MastFallen) return;
        _creakT -= dt * (0.6 + _gust);
        if (_creakT > 0) return;
        _creakT = ear.AnchorMissing ? Random(1.6, 3) : Random(4, 7);
        World("mast_creak", MastPlace, 0.35 + 0.6 * _gust, 16, new Way { Rate = Random(0.9, 1.12) });
    }

    /// <summary>Where the mast is heard: at its foot, or at the first anchor.</summary>
    private DVec3? MastPlace => ear.Mast.LengthSq > 1 ? ear.Mast : ear.Anchors.Count > 0 ? ear.Anchors[0] : null;
}
