using Echolot.Core.Audio;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Crew;

/// <summary>Numbers of the small repairs (FIX in src/crew/repair.ts), in s.</summary>
public static class RepairRules
{
    /// <summary>After that it works again by itself.</summary>
    public const double Self = 25;
    /// <summary>So exactly the beat has to be met.</summary>
    public const double Beat = 0.35;
    /// <summary>Hold at least so long: a tap does not count.</summary>
    public const double Hold = 0.6;
    /// <summary>So much sooner the power comes back.</summary>
    public const double Sooner = 1;
    /// <summary>Shows for a moment that it is fixed.</summary>
    public const double Glad = 0.7;
    /// <summary>From this rate of descent on something rattles after the landing, m/s.</summary>
    public const double Hard = 4.5;
}

/// <summary>
/// Port of src/crew/repair.ts: small repairs (CREW.md 5.8). Hold F, a mark runs along a line in time with the heartbeat, let go on
/// the beat. Everybody does their own and judges it themselves; only the result goes to the others as an event.
/// </summary>
/// <remarks>
/// The picture (box and veil of src/crew/ui/repair.css) reads <see cref="Shown"/>, <see cref="Title"/>, <see cref="How"/>,
/// <see cref="Holding"/>, <see cref="Fixed"/>, <see cref="Place"/>, <see cref="ZoneFrom"/> and <see cref="ZoneTo"/>, and for the veil over the whole picture
/// <see cref="Kind"/> and <see cref="Veil"/>. The texts are fixed ones, so they may be asked for in every frame.
/// </remarks>
public sealed class Repair(GameCore g) : IRepair
{
    private readonly GameCore g = g;
    /// <summary>Rates of descent of the last moments: the landing itself reports the speed after the legs have given way.</summary>
    private readonly Queue<(double T, double V)> _sinking = [];
    private double _left, _held, _glad, _rattle, _tap;
    /// <summary>Nothing else needs F now; F belongs to me; it has been let go since.</summary>
    private bool _free, _took, _armed;
    /// <summary>Seconds since the crash, null = none.</summary>
    private double? _broke;

    public string Name => "repair";

    /// <summary>What is broken for me; null = nothing.</summary>
    public RepairKind? Kind { get; private set; }
    public bool Busy => Kind is not null;
    /// <summary>How often it worked and how often it was beside the beat.</summary>
    public int Done { get; private set; }
    public int Missed { get; private set; }

    // ---------- For the picture ----------

    /// <summary>The box with the line is to be seen.</summary>
    public bool Shown => Busy && (_free || Fixed) && g.Mode is "flight" or "cruise" or "eva" or "dive" or "cinematic";
    /// <summary>It has worked: shown for a moment, without a sentence below.</summary>
    public bool Fixed => _glad > 0;
    /// <summary>The key is held: the mark lights up.</summary>
    public bool Holding => _held > 0;
    /// <summary>Place of the mark on the line, 0…1; the beat is in the middle. It stays where it was while there is nothing to do.</summary>
    public double Place { get; private set; } = 0.5;
    /// <summary>Beginning and end of the zone in which letting go counts, on the same line.</summary>
    public static double ZoneFrom => 0.5 - RepairRules.Beat / Rhythm.Period;
    public static double ZoneTo => 0.5 + RepairRules.Beat / Rhythm.Period;
    /// <summary>Strength of the veil over the picture, 0…1: ice (<see cref="RepairKind.Eis"/>) or bad reception (<see cref="RepairKind.Blitz"/>). It fades over 0.6 s.</summary>
    public double Veil => Fixed ? 0 : Kind switch
    {
        RepairKind.Eis => Math.Min(1, _left / 4),
        RepairKind.Blitz => 1,
        _ => 0,
    };

    public string Title => Fixed ? Loc.L("Sitzt", "Fixed") : Kind switch
    {
        RepairKind.Blitz => Loc.L("Dein Bild flackert", "Your picture is flickering"),
        RepairKind.Eis => Loc.L("Eis auf deiner Scheibe", "Ice on your window"),
        RepairKind.Landung => Loc.L("Etwas klappert", "Something is rattling"),
        RepairKind.Crash => Loc.L("Eine Klappe hat sich gelöst", "A panel has come loose"),
        _ => "",
    };

    /// <summary>With the key in front, separated by two spaces as in all hints.</summary>
    public string How
    {
        get
        {
            if (Fixed) return "";
            if (Holding) return Loc.L("beim Schlag loslassen", "let go on the beat");
            return g.Input.OnPad
                ? Loc.L("A  halten, beim Schlag loslassen", "A  hold, let go on the beat")
                : Loc.L("F  halten, beim Schlag loslassen", "F  hold, let go on the beat");
        }
    }

    // ---------- What breaks ----------

    private ICrew Crew => g.Crew!;
    private IStoryGoal? Story => g.Get<IStoryGoal>("story");
    private bool Aboard => g.Mode is "flight" or "cruise";

    public GameTask Init()
    {
        g.Events.On<Touchdown>("touchdown", p =>
        {
            var v = p.V;
            foreach (var x in _sinking) v = Math.Max(v, x.V);
            _sinking.Clear();
            if (v > RepairRules.Hard) Break(RepairKind.Landung);
        });
        g.Events.On("crash", _ =>
        {
            if (Crew.Pilot) Crew.Event(EventKind.Crash);
        });
        Crew.OnEvent((_, kind, v) =>
        {
            if (kind == EventKind.Crash) _broke = 0;
            if (kind == EventKind.Repair && v.Length > 0 && v[0] == (int)RepairKind.Blitz) g.Get<IJolts>("jolts")?.Sooner(RepairRules.Sooner);
        });
        return GameTask.Completed;
    }

    /// <summary>For everybody on board who does not fly.</summary>
    private void Break(RepairKind kind)
    {
        var me = Crew.My;
        if (me.Station == Station.Pilot || me.Body is not null) return;
        for (var i = 0; i < Crew.Active.Count; i++) if (Crew.Active[i].Me) Begin(kind);
    }

    public void Offer(RepairKind kind, IReadOnlyList<int> slots)
    {
        for (var i = 0; i < slots.Count; i++)
        {
            if (slots[i] != Crew.Me) continue;
            Begin(kind);
            return;
        }
    }

    /// <summary>Never two at once: what is broken now goes first.</summary>
    private void Begin(RepairKind kind)
    {
        if (Busy || Crew.Pilot || Crew.N < 2 || !Aboard) return;
        Kind = kind;
        _left = RepairRules.Self;
        _held = _glad = 0;
        _armed = false;
        _rattle = 0.3;
    }

    // ---------- The beat ----------

    /// <summary>Seconds until the next beat (negative) or since the last one, and how long it has been held already.</summary>
    public RepairMark? Mark
    {
        get
        {
            if (!_free || !Busy) return null;
            var beat = Rhythm.BeatCount(g.Time);
            return new RepairMark((beat - MathX.Round(beat)) * Rhythm.Period, _held);
        }
    }

    /// <summary>Quiet scenes, votes, the ignition and everything else that needs F now go first.</summary>
    private bool Open
    {
        get
        {
            var crew = Crew;
            if (!Busy || _glad > 0 || crew.Quiet || crew.At.Quiet || crew.At.Rescue || crew.At.Launch is not null || crew.Fast) return false;
            var story = Story;
            if (story is { Cine: true } or { Recovering: true } or { Choosing: true } || crew.Ui.Asking is not null || g.Ui?.MenuOpen == true) return false;
            var goal = story?.ActiveGoal;
            if (g.Get<Interact>("interact")?.Current is { } thing && (thing.Id != "ship_exit" || goal?.Kind == "exit")) return false;
            return !(goal is { Kind: "key" or "tap" or "use" } && (goal.Id is null or "interact" || goal.Kind == "use"));
        }
    }

    /// <summary>At the beginning of the frame, before anybody else sees F.</summary>
    public void Keys(double dt)
    {
        var input = g.Input;
        var on = input.Raw("interact") > 0.3;
        if (_took && !on)
        {
            _took = false;
            input.Mute.Remove("interact");
        }
        _free = Open;
        if (!_free)
        {
            _held = 0;
            _armed = false;
            return;
        }
        if (!_armed)
        {
            // Whoever holds F for something else has to let go first.
            _armed = !on;
            return;
        }
        var off = Mark!.Value.Off;
        if (on)
        {
            _took = true;
            input.Mute.Add("interact");
            input.Take("interact");
            _held += dt;
            if (off < 0 || _tap > 0) return;
            _tap = 1.6;
            Crew.Sound.Crew("tap");
            return;
        }
        if (_held == 0) return;
        var enough = _held >= RepairRules.Hold;
        _held = 0;
        if (enough) Judge(off);
    }

    private void Judge(double off)
    {
        if (Math.Abs(off) > RepairRules.Beat)
        {
            Missed++;
            Crew.Sound.Crew("repair_miss");
            return;
        }
        Done++;
        Crew.Sound.Crew("repair_hit");
        Crew.Event(EventKind.Repair, (int)Kind!.Value);
        _left = 0;
        _glad = RepairRules.Glad;
    }

    // ---------- Loop ----------

    public void Update(double dt)
    {
        if (dt <= 0) return;
        var ship = g.Ship;
        if (g.Mode == "flight" && !ship.Landed)
        {
            _sinking.Enqueue((g.Time, -ship.Vel.Dot(ship.Pos.Normalized())));
            while (_sinking.Count > 0 && g.Time - _sinking.Peek().T > 0.35) _sinking.Dequeue();
        }
        if (_broke is not null) AfterCrash(dt);
        _tap -= dt;
        if (Busy) Wear(dt);
        if (Mark is { } mark) Place = 0.5 + mark.Off / Rhythm.Period;
    }

    /// <summary>As soon as the ship stands again.</summary>
    private void AfterCrash(double dt)
    {
        var down = Crew.At.Rescue || Crew.Feed(Feeds.Ship)?.Crashed == true || Story?.Recovering == true;
        _broke += dt;
        if (_broke <= 2 || down) return;
        if (_broke < 40) Break(RepairKind.Crash);
        _broke = null;
    }

    private void Wear(double dt)
    {
        if (!Aboard || Crew.Pilot)
        {
            Kind = null;
            return;
        }
        if (_glad > 0)
        {
            if ((_glad -= dt) <= 0) Kind = null;
            return;
        }
        if ((_left -= dt) <= 0) Kind = null;
        if (Kind is not (RepairKind.Landung or RepairKind.Crash) || (_rattle -= dt) > 0) return;
        _rattle = 0.09 + (g.Rng.Next() < 0.3 ? 0.5 + 0.9 * g.Rng.Next() : 0);
        if (g.Get<Sound>("sound") is { Engine.Running: true } sound && !Crew.Quiet)
            sound.Foley.One("switch", 0.1 + 0.08 * g.Rng.Next(), 0.62 + 0.1 * g.Rng.Next(), 2200, 0.35);
    }
}
