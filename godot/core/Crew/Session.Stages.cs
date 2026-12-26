using Echolot.Core.Game;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

// The player at this computer, and the order of the stages (CREW.md 3.5).
public sealed partial class Session
{
    /// <summary>Decisions of the stage before, and since when they are kept.</summary>
    internal Dictionary<string, Rec>? Old { get; set; }
    private double _oldAt;
    private List<Waiting> _gates = [];
    private double _fastAt, _jdSeen;

    private readonly CrewBody _own = new();
    private bool _wasAir, _hidden, _asked, _flew;
    private double _menuT;

    /// <summary>The window is minimised (document.hidden in the browser version).</summary>
    internal void SetHidden(bool hidden) => _hidden = hidden;

    // ---------- Me ----------

    private void Self(double d)
    {
        var m = My;
        var story = Story;
        m.Name = _name;
        m.Ready = _ready;
        m.Body = NetBody.Read(g, _own, d) ? _own : null;
        m.O2 = g.Get<Eva>("eva")?.O2 ?? 1;
        m.Level = g.Get<Receiver>("receiver")?.Level ?? 0;
        m.Menu = g.Ui is { MenuOpen: true };
        m.Hidden = _hidden;
        m.Carry = NetBody.Carried(story?.Carry.Held);
        m.Loading = _loading;
        m.Gap = 0;
        m.Lost = false;
        if (m.Body is not null)
        {
            if (m.Station != Station.Down) m.Station = Station.None;
        }
        else if (Pilot)
        {
            m.Station = Station.Pilot;
        }
        else if (m.Station is Station.Pilot or Station.Down)
        {
            m.Station = Station.None;
        }
        // At the sensor heads they set the view themselves.
        if (m.Body is null && m.Station is Station.Pilot or Station.None && g.Get<Flight>("flight") is { } flight)
        {
            m.AimYaw = flight.Head.Yaw;
            m.AimPitch = flight.Head.Pitch;
        }
        Noise(m, d);
        Idle(m, story, d);
        TakeOver();
    }

    /// <summary>Walking, running, landing; fades within 1.5 s.</summary>
    private void Noise(Member m, double d)
    {
        var b = m.Body;
        var ground = b is { State: EvaState.Ground };
        var speed = ground && !b!.Dive ? b.Vel.Length : 0;
        var loud = _wasAir && ground ? 1 : speed > 2 ? 0.7 : speed > 0.3 ? 0.35 : 0;
        _wasAir = b is { Dive: false, State: EvaState.Air };
        m.Noise = b is null ? 0 : Math.Max(loud, m.Noise - d / 1.5);
    }

    private void Idle(Member m, StorySystem? story, double d)
    {
        if (g.Input.Active) m.Idle = 0;
        else m.Idle += d;
        _menuT = m.Menu ? _menuT + d : 0;
        var calm = Run.Quiet || g.Crew is { Quiet: true } || story is { Cine: true } or { Choosing: true };
        if (calm) m.Idle = Math.Min(m.Idle, 45);
        m.Away = _begun && (calm ? m.Hidden || _menuT > 5 : m.Idle >= CrewTime.Away);
        var ask = _begun && !m.Away && m.Idle >= CrewTime.Ask;
        if (ask == _asked) return;
        _asked = ask;
        if (g.Crew?.Ui is not { } ui) return;
        if (ask) _ = ui.Offer(new Offer("da", Loc.L("Noch da?", "Still there?"), "interact", CrewTime.Away - CrewTime.Ask));
        else ui.Withdraw("da");
    }

    /// <summary>I have the pilot's seat now: the ship goes on from where the old pilot had it.</summary>
    private void TakeOver()
    {
        var pilot = Pilot;
        if (pilot && !_flew)
        {
            if (_begun && !_loading) NetBody.TakeShip(g, _shipTrack, _clock.Now());
            Signal(Crew.Signal.Seat, null);
            _mine.Cruise = _got.Cruise ?? _mine.Cruise;
            _shipTrack.Clear();
            Emit("seat", Me, false);
        }
        _flew = pilot;
    }

    // ---------- Casting off ----------

    internal void CastOff(CastOff how, string? id)
    {
        if (!Lead || Roster.Started) return;
        var file = how == Crew.CastOff.Crew ? _saves.Load(id) : null;
        var save = how == Crew.CastOff.Solo ? _saves.SoloCopy() : file?.Save;
        if (how != Crew.CastOff.New && save is null)
        {
            g.Warn($"No save game to cast off with: {how}", null);
            return;
        }
        Assign();
        var r = Roster;
        var whos = (Who?[])r.Whos.Clone();
        if (Array.IndexOf(whos, Who.Mika) < 0) whos[Me] = Who.Mika;
        for (var s = 0; s < 4; s++)
        {
            if (r.Peers[s] is null || whos[s] is not null) continue;
            foreach (var who in CrewTables.Everybody)
            {
                if (Array.IndexOf(whos, who) >= 0) continue;
                whos[s] = who;
                break;
            }
        }
        var mika = Array.IndexOf(whos, Who.Mika);
        // Loaded: at first only the host knows the ship, Mika takes over after loading.
        var pilot = save is not null ? Me : mika;
        _seatFor = pilot == mika ? null : mika;
        Roster = r with { Whos = whos, Started = true, Pilot = pilot, Seat = r.Pilot == pilot ? r.Seat : Next(r.Seat) };
        _fled = "";
        _wish = whos[Me];
        Sync();
        Id = file?.Id ?? Cards.NewId();
        Book.Who = null;
        Book.Names.Clear();
        Book.Hands.Clear();
        Book.Shared.Clear();
        if (file?.Save.Crew is { } book) Cards.TakeBook(Book, book);
        _begun = true;
        _truthAt = _t;
        foreach (var m in _members) _seenStart.Add(m.Peer);
        if (save is not null) _ = Load(save);
        else Story?.NewGame();
    }

    private async GameTask Load(SaveFile save)
    {
        Loads = save.Done ? "free" : save.Step;
        _loading = true;
        try
        {
            if (Story is { } story) await story.ContinueGame(save);
        }
        catch (Exception e)
        {
            g.Warn("Getting in", e);
        }
        finally
        {
            _loading = false;
        }
    }

    private bool Soon(StagePacket t) => !_joined && t is { No: <= 1, I: 0, J: 0 };

    /// <summary>Member: the host has cast off, and everything needed is there.</summary>
    private void Begin()
    {
        if (_begun || !Roster.Started || !My.Picked || Truth is not { } t || (_card is null && !Lead)) return;
        var soon = Soon(t);
        // Where the ship is, the pilot says, or the host while nobody is at the controls; the own one still stands untouched above the Earth.
        if (!soon && (_card is null || _lastU is null)) return;
        if (Id.Length == 0) Id = Cards.NewId();
        _joining = _joined;
        _begun = true;
        foreach (var m in _members) _seenStart.Add(m.Peer);
        _entered = -1;
        if (soon) Story?.NewGame();
        else _ = GetIn(Cards.SaveOf(_card!, t, _lastU!));
    }

    private async GameTask GetIn(SaveFile save)
    {
        await Load(save);
        _joining = false;
    }

    // ---------- Stages ----------

    /// <summary>Before every stage: the host begins it, all others wait for them and get theirs.</summary>
    internal GameTask<(int I, int J)?> Gate(int i, int j)
    {
        var task = new GameTask<(int I, int J)?>();
        _gates.Add(new Waiting(i, j, Story?.Token ?? 0, task));
        Serve();
        return task;
    }

    private void Serve()
    {
        if (_gates.Count == 0) return;
        var token = Story?.Token ?? 0;
        for (var n = 0; n < _gates.Count;)
        {
            var x = _gates[n];
            (int, int)? at;
            if (x.Token != token)
            {
                at = null;
            }
            else if (Truth is { } t && t.No != _entered)
            {
                Enter();
                at = (t.I, t.J);
            }
            else if (Host)
            {
                Start(x.I, x.J);
                at = (x.I, x.J);
            }
            else if (Truth is { } same && x.Token != _tk)
            {
                Enter();
                at = (same.I, same.J);
            }
            else if (Truth is { } last && Ahead())
            {
                // The host fell silent just when going on, and only another player still heard it: go along instead of waiting for a new
                // host. If the old one speaks again, their state counts.
                Truth = new StagePacket { No = last.No + 1, I = x.I, J = x.J, Mask = ActiveMask(), Jd = last.Jd };
                _truthAt = _t;
                Enter();
                at = (x.I, x.J);
            }
            else
            {
                n++;
                continue;
            }
            // Before the answer: whoever hears it goes on only later.
            _gates.RemoveAt(n);
            x.Task.Resolve(at);
        }
    }

    /// <summary>The host has been silent for 3 s, and somebody else is already exactly one stage further.</summary>
    private bool Ahead()
    {
        if (Lead || (_hostId is not null && _peers.GetValueOrDefault(_hostId) is { } host && Silent(host) < CrewTime.Grey)) return false;
        foreach (var m in _members)
            if (!m.Me && !m.Lost && m.Gap < CrewTime.Grey && PeerOf(m)?.M?.Run == _entered + 1) return true;
        return false;
    }

    /// <summary>Host: a new stage.</summary>
    private void Start(int i, int j)
    {
        var no = Truth?.No ?? 0;
        Old = Truth is not null && no == _entered && _keys.Done.Count > 0 ? new Dictionary<string, Rec>(_keys.Done) : null;
        _oldAt = _t;
        Truth = new StagePacket { No = no >= Rounds ? 2 : no + 1, I = i, J = j, Mask = ActiveMask(), Jd = g.World.Jd };
        _truthAt = _t;
        _joined = false;
        _card = null;
        Enter();
        CardAt = -1e9;
        SentAt = Math.Min(SentAt, _t - 0.08);
    }

    /// <summary>From here on the number of the stage begins again.</summary>
    private const int Rounds = 1 << 30;

    /// <summary>Enters the stage of the host.</summary>
    private void Enter()
    {
        var t = Truth!;
        _entered = t.No;
        _inI = t.I;
        _inJ = t.J;
        _tk = Story?.Token ?? 0;
        _lag = 0;
        SetRun(t, t.Mask);
        _keys.Reset();
        _keys.Adopt(t.Done, false);
        _known = [];
        _rumors.Clear();
        Guards.Clear();
        HearAll(false);
        // There is nothing to catch up with in free exploration.
        Fast = t.I != Check.Free && (_joined || _t - _truthAt > CrewTime.Drift);
        _fastAt = _t;
        _joined = false;
        if (g.Crew is { } crew) crew.Quiet = false;
        if (_card is not null) UseCard();
    }

    private void Flow(double d)
    {
        Begin();
        if (!Fast) _fastAt = _t;
        else if (_t - _fastAt > CrewTime.Fast || Run.I == Check.Free) Fast = false;
        Serve();
        if (!_begun || _loading || Truth is not { } t || Story is not { } story) return;
        if (t.No == _entered || story.Recovering || _gates.Count > 0)
        {
            _lag = 0;
        }
        else if ((_lag += d) >= CrewTime.Drift * (Lead || _entered < 0 ? 1 : 3))
        {
            // Bord catches up; here only what it does not see: a new host behind the old one, or decided differently alone.
            _lag = -CrewTime.Drift;
            Repairs++;
            story.Follow();
        }
        if (!Lead) Date(t);
    }

    /// <summary>Date of the host, except during a cruise.</summary>
    private void Date(StagePacket t)
    {
        if (t.Jd == _jdSeen || g.Mode == "cruise") return;
        var c = Feed(Feeds.Cruise);
        var now = _clock.Now();
        if (c is not null && now > c.T0 - 1 && now < c.T0 + c.Seconds + 2) return;
        _jdSeen = t.Jd;
        if (Math.Abs(t.Jd - g.World.Jd) * 86400 <= 1.5) return;
        g.World.Jd = t.Jd;
        g.World.Update(0);
    }

    internal void SetLaunch(double? at)
    {
        if (Run.Launch != at) Run = Run with { Launch = at };
    }
}
