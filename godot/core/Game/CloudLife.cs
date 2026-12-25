using Echolot.Core.Creatures;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Game;

/// <summary>
/// Port of src/entities/cloudlife.ts: life and weather in the worlds of clouds. Threads along the dark streaks of Venus, the
/// herd of Jupiter (scene "jupiter_wolken", <see cref="FloaterHerd"/>), gusts where the clouds are dense, a warning of the
/// pressure outside at the lowest height.
/// </summary>
/// <remarks>The picture (CloudLifeView) makes the creatures and draws them; <see cref="Threads"/> and the herd are null while there are none.</remarks>
public sealed class CloudLife : IGameSystem
{
    /// <summary>A common multiple of the widths 26 and 7 of the boxes of threads and droplets.</summary>
    private const double Wrap = 182;
    private const string Pressure = "AUSSENDRUCK";

    private readonly GameCore g;
    private readonly Func<FilamentOptions, GameTask<Filaments>> _makeThreads;
    private readonly RetryPause _retry = new();
    private readonly CreatureContext _context = new();
    private bool _busy;
    private DVec3 _flow, _last;
    private string? _lastRef;

    public string Name => "cloudlife";
    /// <summary>Threads near the eye, 0…1.</summary>
    public double ThreadsHere { get; private set; }
    /// <summary>Strength of the gusts and load of the pressure, 0…1.</summary>
    public double Gust { get; private set; }
    public double Stress { get; private set; }
    public FloaterHerd Jupiter { get; }

    /// <summary>The threads, or null.</summary>
    public Filaments? Threads { get; private set; }
    public bool ThreadsVisible { get; private set; }
    /// <summary>Where the object of the threads is, relative to the camera, and its orientation.</summary>
    public DVec3 ThreadsAt { get; private set; }
    public DQuat ThreadsTurn { get; private set; } = DQuat.Identity;
    /// <summary>Haze between eye and threads.</summary>
    public CreatureMedium Haze { get; } = new();

    internal DVec3 Flow => _flow;
    internal CreatureContext Context => _context;

    /// <param name="g">The game.</param>
    /// <param name="makeThreads">Makes the threads of Venus and all that draws them; null = only the numbers.</param>
    /// <param name="makeHerd">The same for the floaters.</param>
    public CloudLife(GameCore g, Func<FilamentOptions, GameTask<Filaments>>? makeThreads = null, Func<FloaterOptions, GameTask<Floaters>>? makeHerd = null)
    {
        this.g = g;
        _makeThreads = makeThreads ?? (o => GameTask.FromResult(new Filaments(o)));
        Jupiter = new FloaterHerd(g, makeHerd ?? (o => GameTask.FromResult(new Floaters(o))));
    }

    /// <summary>For the story, through Clouds.Scene.</summary>
    public ISite? Scene(string id) => id == FloaterHerd.Id ? Jupiter : null;

    private Clouds? Clouds => g.Get<Clouds>("clouds");

    public GameTask Init()
    {
        g.Get<Scan>("scan")?.Add(new ScanPoint
        {
            Id = "schwebfaden",
            Label = () => Loc.L("Fäden im Dunst", "Threads in the haze"),
            Log = "leben_schwebfaden",
            Life = true,
            Radius = 9,
            Range = () => 60,
            Enabled = () => ThreadsHere > 0.45,
            Pos = () => ThreadsHere > 0.45 ? new DVec3(0, 0, -14).Rotate(g.View.Quat) + g.View.Pos : null,
        });
        return GameTask.Completed;
    }

    public void OnRef(string from, string to)
    {
        DropThreads();
        Jupiter.Leave();
        ThreadsHere = 0;
    }

    public void Update(double dt)
    {
        if (dt <= 0) return;
        var body = g.World.Ref;
        if (body.Id == "venus") Venus(dt);
        if (body.Id == "jupiter") Jupiter.Update(dt);
        if (g.Mode == "flight" && !g.Ship.Landed && (body.Id == "venus" || body.Kind == "gas")) Weather(dt);
        else Gust = Stress = 0;
    }

    // ---------- Gusts and pressure ----------

    private void Weather(double dt)
    {
        var s = g.Ship;
        var body = g.World.Ref;
        var venus = body.Id == "venus";
        var floor = Flight.FloorAlt(body);
        var deep = venus ? MathX.Smoothstep(49600, 47300, s.Alt) : MathX.Smoothstep(floor + 9000, floor + 1000, s.Alt);
        // Clear air has gusts, too: the convective layer of Venus from 48 to 60 km, on Jupiter below the tops of the clouds.
        var air = venus ? 0.55 * MathX.Smoothstep(64000, 57000, s.Alt) : 0.3 * MathX.Smoothstep(16000, 2000, s.Alt);
        var want = MathX.Saturate(Math.Max((Clouds?.Here ?? 0) * 1.15, air)) * (0.3 + 0.7 * Math.Min(1, s.Speed / 190));
        Gust = MathX.Damp(Gust, want, want > Gust ? 1.6 : 0.7, dt);
        Stress = MathX.Damp(Stress, deep, 1.5, dt);
        var t = g.Time;
        var lull = 0.45 + 0.55 * MathX.Saturate(0.5 + 0.9 * Math.Sin(t * 0.31 + 1.7 * Math.Sin(t * 0.13)));
        var k = Gust * lull + Stress * 0.35;
        if (k > 0.02) Rock(t, k, dt);
        if (Stress > 0.12 && !s.Warnings.Contains(Pressure)) s.Warnings.Add(Pressure);
    }

    private static double Sway(double t, double a, double b) => Math.Sin(t * a + b) + 0.6 * Math.Sin(t * a * 2.17 + b * 1.7);

    private void Rock(double t, double k, double dt)
    {
        var s = g.Ship;
        if (g.Get<Flight>("flight") is { } flight) flight.Shake = Math.Max(flight.Shake, k * 0.34);
        s.Rate.X += Sway(t, 1.9, 0.4) * 0.05 * k * dt;
        s.Rate.Z += Sway(t, 1.5, 2.1) * 0.075 * k * dt;
        s.Rate.Y += Sway(t, 1.1, 4.2) * 0.03 * k * dt;
        s.Vel = s.Vel.AddScaled(s.Pos.Normalized(), Sway(t, 0.9, 1.1) * 2.4 * k * dt);
    }

    // ---------- Venus ----------

    private void Venus(double dt)
    {
        var clouds = Clouds;
        var alt = g.Altitude(g.View.Pos);
        var near = clouds is { Enabled: true } && alt < 75e3;
        if (near && Threads is null && !_busy && _retry.Due) _ = LoadThreads();
        if (Threads is not null && alt > 130e3) DropThreads();
        // Outside the streaks only a few threads drift.
        var want = near ? MathX.Smoothstep(0.02, 0.5, clouds!.StreakHere) * 0.94 + 0.05 * MathX.Smoothstep(1800, 700, Math.Abs(alt - 53200)) : 0;
        ThreadsHere = Threads is null ? 0 : MathX.Damp(ThreadsHere, want, 1.1, dt);
    }

    private async GameTask LoadThreads()
    {
        _busy = true;
        try
        {
            var made = await _makeThreads(new FilamentOptions
            {
                Count = g.Settings.Quality == "niedrig" ? 800 : 1700, Box = 26, Tangles = 28, Droplets = 700, Wind = new DVec3(0.7, 0.05, 0.25),
            });
            if (g.World.Ref.Id != "venus")
            {
                made.Dispose();
                return;
            }
            made.Amount = 0;
            _retry.Ok();
            Threads = made;
        }
        catch (Exception e)
        {
            _retry.Fail();
            g.Warn("Schwebfäden", e);
        }
        finally
        {
            _busy = false;
        }
    }

    private void DropThreads()
    {
        Threads?.Dispose();
        Threads = null;
        ThreadsVisible = false;
    }

    public void Late(double dt)
    {
        if (Clouds is not { } clouds) return;
        clouds.OverlayZ = 40;
        if (g.World.Ref.Id == "jupiter") Jupiter.Late(dt);
        if (Threads is not { } threads) return;
        ThreadsVisible = ThreadsHere > 0.01;
        if (!ThreadsVisible)
        {
            _lastRef = null;
            return;
        }
        Drift(dt);
        var inside = g.Mode == "flight" && g.Get<Flight>("flight")?.Cam == "cockpit";
        threads.Amount = ThreadsHere;
        threads.Near = inside ? 4.4 : 0.35;
        threads.DropletsVisible = !inside;
        clouds.OverlayZ = 9;
        DVec3 sun = g.Light.Sun, sky = g.Light.AmbientSky;
        var k = 1 - 0.45 * clouds.StreakHere;
        Haze.Extinction = new DVec3(0.035, 0.035, 0.035);
        Haze.Inscatter = new DVec3(0.27 * sky.X + 0.04 * sun.X, (0.25 * sky.Y + 0.04 * sun.Y) * k, (0.22 * sky.Z + 0.035 * sun.Z) * k * k);
        _context.Fill(g, ThreadsAt, ThreadsTurn);
        threads.Update(dt, _context);
    }

    /// <summary>The apparent flow has a limit: at travelling speed the threads would only be a flicker.</summary>
    private void Drift(double dt)
    {
        var camera = g.World.Camera;
        var turn = CloudFrame.At(camera);
        if (_lastRef != g.World.Ref.Id)
        {
            _last = camera;
            _lastRef = g.World.Ref.Id;
        }
        if (dt > 0)
        {
            var velocity = (camera - _last) / dt;
            var v = velocity.Length;
            velocity = v > 1e4 ? DVec3.Zero : velocity * (1 / (1 + v / 22));
            _flow = _flow.AddScaled(velocity.Rotate(turn.Inverse()), dt);
            _flow = new DVec3(Wrapped(_flow.X), Wrapped(_flow.Y), Wrapped(_flow.Z));
        }
        _last = camera;
        ThreadsTurn = turn;
        ThreadsAt = -_flow.Rotate(turn);
    }

    private static double Wrapped(double x) => x - Wrap * Math.Floor(x / Wrap);
}

/// <summary>Axes at a place: y up, x to the east (frame in src/entities/cloudlife.ts).</summary>
public static class CloudFrame
{
    public static DQuat At(in DVec3 p)
    {
        var up = p.Normalized();
        var east = new DVec3(up.Z, 0, -up.X);
        if (east.LengthSq < 1e-6) east = DVec3.UnitX;
        east = east.Normalized();
        return DQuat.FromBasis(east, up, east.Cross(up));
    }
}
