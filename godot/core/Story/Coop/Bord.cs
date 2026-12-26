using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.World;

namespace Echolot.Core.Story.Coop;

/// <summary>
/// Port of src/story/crew/bord.ts: what the story settles on the side with several players (CREW.md 3.5, 5.4, 7.3): keeping
/// pace with the host, an accident as the others see it, the countdown to the launch, suggested courses, the vote on a cruise.
/// Exists only if there is a crew.
/// </summary>
public sealed partial class Bord
{
    /// <summary>For so many seconds the countdown is announced only once.</summary>
    private const double SayAgain = 400;

    /// <summary>What a stage needs the ship for.</summary>
    private static readonly HashSet<string> Flying = ["travel", "land", "fly", "liftoff", "align", "alt", "thrust"];

    /// <summary>What the ship has to come closer to: another one, and the time begins anew.</summary>
    private readonly record struct Way(string? Step, string? Stage, string Goal, string Body, int? Pilot);

    private readonly StorySystem s;
    private readonly GameCore g;
    private double _late, _said = -1e9, _told = -1e9, _fetch, _empty, _navT, _best = 1e99;
    private bool _wasDown, _faded, _counting, _offered;
    private double? _shown;
    private readonly Dictionary<int, (double Body, double Place)> _wishes = [];
    private TravelTarget? _navKey;
    private int _ballot = -1, _asked = -1;
    private Way? _way;

    public Bord(StorySystem story)
    {
        s = story;
        g = story.G;
        g.Events.On<Scanned>("scanned", p =>
        {
            if (g.Crew is not null && Array.Exists(Measured, m => m.Id == p.Id)) _finds[p.Id] = 0;
        });
        g.Events.On<PostEvent>("post", p =>
        {
            if (g.Crew is not null && s.Done && !_applying && FreePosts.Worlds.Contains(p.Id) && p.Kind is "placed" or "taken") _posts[p.Id] = p.Kind == "placed";
        });
    }

    /// <summary>The stage entered last (<see cref="Run.No"/>), −1 = none yet.</summary>
    public int Run { get; set; } = -1;
    /// <summary>Waits at the gate for the host right now.</summary>
    public bool Gating { get; set; }
    /// <summary>
    /// The story waits for the ship, and it does not come closer: seconds. After 75 s LOT offers the controls to one of the
    /// others in turn; from 90 s on the silence of the pilot means yes (Seats).
    /// </summary>
    public double Stuck { get; private set; }

    /// <summary>The pilot has lost the ship: waiting in the stages stands still until they fly again.</summary>
    public bool Down => g.Crew is { } crew && (crew.At.Rescue || (!crew.Pilot && crew.Feed(Feeds.Ship)?.Crashed == true));

    public void Update(double dt)
    {
        if (g.Crew is not { } crew) return;
        g.Input.Team = true;
        if (dt <= 0) return;
        Drift(dt, crew);
        Crash(crew);
        Launch(dt, crew);
        Course(dt, crew);
        CruiseVote(crew);
        Seat(dt, crew);
        Stall(dt, crew);
        Share(dt, crew);
        Build(dt, crew);
    }

    /// <summary>The host is further (or somewhere else): follow after 4 s.</summary>
    private void Drift(double dt, ICrew crew)
    {
        var off = !crew.Host && !Gating && Run >= 0 && crew.At.No != Run && !Down;
        // A call of our own has delayed the line of the story: let it finish instead of fading to black.
        _late = off ? _late + dt * (s.Radio.Current is not null ? 0.25 : 1) : 0;
        if (_late <= 4) return;
        _late = 0;
        s.Follow();
    }

    /// <summary>Fade and call for everybody who did not sit at the controls.</summary>
    private void Crash(ICrew crew)
    {
        var down = Down;
        var now = down || s.Recovering;
        if (now == _wasDown) return;
        _wasDown = now;
        if (down && !s.Recovering)
        {
            s.Cue("crash");
            g.Pipeline.Hurt = 1;
            _ = s.Fade(0, 0.35);
            _faded = true;
        }
        else if (!now && _faded)
        {
            _faded = false;
            g.Pipeline.Hurt = 0;
            _ = s.Fade(1, 1.2);
            if (crew.Host) s.Radio.Shout("bark_crash");
        }
    }

    private static Member? PilotOf(ICrew crew)
    {
        foreach (var m in crew.Members) if (m.Station == Station.Pilot && !m.Lost) return m;
        return null;
    }

    // ---------- Countdown to the launch ----------

    private void Launch(double dt, ICrew crew)
    {
        var ship = g.Ship;
        var eva = g.Get<IEva>("eva");
        var aboard = g.Mode == "flight" && eva?.Active != true;
        // Active players who still stand outside.
        var outside = 0;
        var deep = false;
        foreach (var m in crew.Active)
        {
            if (m.Body is { Dive: false }) outside++;
            else if (m.Body is not null) deep = true;
        }
        var wait = crew.Pilot && aboard && ship.Landed && !deep && outside > 0;
        Ask(crew, aboard, deep, wait);
        if (crew.Host) Count(crew, outside);

        var left = crew.At.Launch - crew.Now();
        double? seconds = left is { } l ? Math.Max(0, Math.Ceiling(l)) : null;
        if (seconds != _shown)
        {
            _shown = seconds;
            crew.Ui.Count(seconds);
        }
        if (left < 5 && g.Get<Machines>("machines") is { } machines)
        {
            foreach (var x in machines.List) if (x.Awake && !x.Off && crew.Brawl.Owns(x.Id)) machines.Sleep(x.Id);
        }
        // Whoever is still outside sits inside in a moment; likewise if the ship lifts off without them.
        _fetch -= dt;
        if (eva is not { Active: true, Busy: false } || g.Mode != "eva" || _fetch > 0) return;
        // Without a countdown only if the ship is gone.
        if (!(left <= 0) && (ship.Landed || ship.Alt <= 3 || crew.Feed(Feeds.Ship) is null)) return;
        _fetch = 1;
        _ = eva.Enter();
    }

    /// <summary>What SPACE does at the controls while somebody is not on board.</summary>
    private void Ask(ICrew crew, bool aboard, bool deep, bool wait)
    {
        var input = g.Input;
        var flight = g.Get<Flight>("flight");
        var landed = crew.Pilot && aboard && g.Ship.Landed;
        if (landed && deep)
        {
            // As long as somebody dives the ship stays: they could not get back on board.
            input.Mute.Add("up");
            if (input.Raw("up") > 0.1 && flight?.Locked != true && g.Time - _told > 6)
            {
                _told = g.Time;
                g.Ui?.Notify(Loc.L("Erst müssen alle an Bord sein.", "Everyone has to be on board first."));
            }
        }
        else if (wait)
        {
            // Lifting off only when all are there: SPACE begins the countdown.
            input.Mute.Add("up");
            if (!_counting && g.Ui?.MenuOpen != true && flight?.Locked != true && input.Raw("up") > 0.1)
            {
                _counting = true;
                crew.Signal(Signal.Launch, 1);
            }
        }
        else if (input.Mute.Remove("up") && _counting && landed)
        {
            flight?.LiftOff();
        }
        if (!_counting || wait) return;
        _counting = false;
        crew.Signal(Signal.Launch, null);
    }

    /// <summary>The host leads the countdown.</summary>
    private void Count(ICrew crew, int outside)
    {
        var asks = PilotOf(crew) is { } pilot && crew.Signals(Signal.Launch).ContainsKey(pilot.Slot);
        if (crew.At.Launch is not { } launch)
        {
            if (!asks || !g.Ship.Landed || outside == 0) return;
            crew.SetLaunch(crew.Now() + 10);
            if (g.Time - _said <= SayAgain) return;
            _said = g.Time;
            s.Radio.Shout("bark_c_launch");
        }
        else if (outside == 0 || !g.Ship.Landed || (!asks && crew.Now() < launch - 1))
        {
            crew.SetLaunch(null);
        }
    }

    // ---------- The controls ----------

    private void Stall(double dt, ICrew crew)
    {
        // What the stage wants, not the own work beside it.
        var goal = (s.Ctx as CrewCtx)?.Asks ?? s.Goal;
        var fly = s.Running && Flying.Contains(goal.Kind);
        var rest = !fly || crew.Active.Count < 2 || g.Mode != "flight" || crew.Fast || crew.At.Quiet || crew.At.Rescue || crew.At.Launch is not null
            || s.Cine || s.Radio.Busy;
        if (!fly || g.Mode == "cruise") _way = null;
        var pilot = PilotOf(crew);
        // Whoever has only just taken over gets their time.
        var way = new Way(s.Step, s.Stage?.Id, goal.Kind, g.World.Ref.Id, pilot?.Slot);
        var d = goal.Pos?.Invoke()?.DistanceTo(g.Ship.Pos) ?? 1e98;
        if (way != _way)
        {
            _way = fly && g.Mode != "cruise" ? way : null;
            _best = 1e99;
            Stuck = 0;
        }
        if (d < _best * 0.98)
        {
            _best = d;
            Stuck = 0;
        }
        else if (!rest)
        {
            Stuck += dt * Pace(crew);
        }
        Propose(crew, pilot);
    }

    /// <summary>With somebody still outside wait twice as long, but not for ever; if the ship stands still, really nobody flies.</summary>
    private double Pace(ICrew crew)
    {
        foreach (var m in crew.Active) if (m.Body is not null) return 0.5;
        return g.Ship.Landed || g.Ship.Speed < 3 ? 1.6 : 1;
    }

    /// <summary>Offers the controls to those who could take them, one after the other.</summary>
    private void Propose(ICrew crew, Member? pilot)
    {
        var count = 0;
        foreach (var m in crew.Active) if (Can(m)) count++;
        var n = Stuck < 75 || count == 0 ? -1 : (int)Math.Floor((Stuck - 75) / 25);
        var mine = false;
        if (n >= 0)
        {
            var k = n % count;
            foreach (var m in crew.Active) if (Can(m) && k-- == 0) mine = m.Me;
        }
        if (!mine)
        {
            if (_asked < 0) return;
            _asked = -1;
            crew.Ui.Withdraw("steuer");
            return;
        }
        if (_asked == n) return;
        _asked = n;
        _ = OfferControls(crew, pilot);

        static bool Can(Member m) => m.Station != Station.Pilot && m.Body is null && !m.Away && !m.Menu;
    }

    // Not a function within Propose: what it uses would be allocated there in every frame.
    private static async GameTask OfferControls(ICrew crew, Member? pilot)
    {
        var text = pilot is null ? FreeSeat : Loc.L($"{pilot.Name} fliegt gerade nicht. Übernehmen", $"{pilot.Name} isn't flying right now. Take over");
        if (!await crew.Ui.Offer(new Offer("steuer", text, "1", 20)) || crew.Pilot) return;
        if (pilot is null) crew.TakeSeat();
        else crew.Seats.Wish();
    }

    private static string FreeSeat => Loc.L("Der Pilotensitz ist frei. Übernehmen", "The pilot's seat is free. Take it");

    /// <summary>Nobody at the controls although somebody is on board: after 20 s the seat is offered.</summary>
    private void Seat(double dt, ICrew crew)
    {
        var open = g.Ship.Landed && PilotOf(crew) is null && g.Mode == "flight" && crew.My.Body is null && !crew.Pilot;
        if (open && crew.Active.Count == 1)
        {
            // Alone: without a detour.
            crew.TakeSeat();
            return;
        }
        _empty = open ? _empty + dt : 0;
        if (_empty == 0)
        {
            if (!_offered) return;
            _offered = false;
            crew.Ui.Withdraw("seat");
            return;
        }
        if (_empty <= 20 || _offered) return;
        _offered = true;
        _ = OfferSeat(crew);
    }

    private static async GameTask OfferSeat(ICrew crew)
    {
        if (await crew.Ui.Offer(new Offer("seat", FreeSeat, "1", 20))) crew.TakeSeat();
    }

    // ---------- Course ----------

    /// <summary>Whoever does not fly suggests. Always false: no cruise has begun.</summary>
    public bool Suggest(TravelTarget t)
    {
        var allowed = s.CanTravel(t.Body, t.Place);
        if (!allowed.Ok)
        {
            if (allowed.Reason is not null) g.Ui?.Notify(allowed.Reason, "warn");
            return false;
        }
        var body = CrewCtx.IndexOf(t.Body);
        if (body < 0) return false;
        var place = 0;
        for (var i = 0; i < Places.All.Count; i++) if (Places.All[i].Id == t.Place) place = i + 1;
        g.Crew?.Signal(Signal.Course, body, place);
        g.Ui?.Notify(Loc.L($"Vorgeschlagen: {Bodies.Get(t.Body).Name}", $"Suggested: {Bodies.Get(t.Body).Name}"));
        return false;
    }

    private void Course(double dt, ICrew crew)
    {
        var wishes = crew.Signals(Signal.Course);
        var nav = s.Nav;
        if (nav != _navKey)
        {
            _navKey = nav;
            _navT = 0;
        }
        else if (g.Mode != "cruise")
        {
            _navT += dt;
        }
        if (g.Mode == "cruise" && wishes.ContainsKey(crew.Me)) crew.Signal(Signal.Course, null);
        foreach (var m in crew.Members)
        {
            if (!wishes.TryGetValue(m.Slot, out var v))
            {
                _wishes.Remove(m.Slot);
                continue;
            }
            // The numbers come from another player.
            if (v.Length == 0 || CrewCtx.BodyAt(v[0]) is not { } id) continue;
            var number = v.Length > 1 ? v[1] : 0;
            var place = number >= 1 && number <= Places.All.Count && double.IsInteger(number) ? Places.All[(int)number - 1] : null;
            if (number != 0 && place?.Body != id) continue;
            if (!_wishes.TryGetValue(m.Slot, out var known) || known != (v[0], number))
            {
                _wishes[m.Slot] = (v[0], number);
                if (!m.Me) g.Ui?.Notify(Loc.L($"{m.Name} schlägt vor: {place?.Name ?? Bodies.Get(id).Name}", $"{m.Name} suggests: {place?.Name ?? StorySystem.InText(id)}"));
            }
            // The pilot does nothing: after 45 s the wish is enough if it fits the task.
            if (!crew.Pilot || nav is null || g.Mode != "flight" || _navT <= 45 || nav.Body != id) continue;
            if ((place is not null && nav.Place is not null && nav.Place != place.Id) || !s.CanLaunch().Ok) continue;
            _navT = 0;
            s.Travel(nav);
        }
    }

    /// <summary>T on a cruise: more than half of the active players want to cut it short.</summary>
    public void Vote()
    {
        if (g.Crew is { } crew) crew.Signal(Signal.Cruise, crew.Feed(Feeds.Cruise)?.Seq ?? 1);
    }

    private void CruiseVote(ICrew crew)
    {
        if (g.Mode != "cruise" || g.Get<Cruise>("cruise") is not { Active: true } cruise)
        {
            if (_ballot < 0) return;
            _ballot = -1;
            crew.Ui.Vote(null);
            crew.Signal(Signal.Cruise, null);
            return;
        }
        var seq = crew.Feed(Feeds.Cruise)?.Seq ?? 1;
        var votes = crew.Signals(Signal.Cruise);
        var have = 0;
        foreach (var m in crew.Active) if (votes.TryGetValue(m.Slot, out var v) && v.Length > 0 && v[0] == seq) have++;
        var need = (crew.Active.Count >> 1) + 1;
        if (have != Math.Max(0, _ballot))
        {
            _ballot = have;
            crew.Ui.Vote(have > 0 && have < need ? new CrewVote("cruise", have, need, "T") : null);
        }
        if (have >= need && cruise.Progress < 0.93) cruise.Skip();
    }
}
