using System.Security.Cryptography;
using Echolot.Core.Crew.Net;
using Echolot.Core.Game;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>Times in s (TIME in src/crew/session.ts, CREW.md section 7).</summary>
public static class CrewTime
{
    /// <summary>Silent for so long: the label is grey.</summary>
    public const double Grey = 3;
    /// <summary>Missing in the room for so long: lost.</summary>
    public const double Gone = 8;
    public const double Silent = 20;
    public const double Loading = 60;
    /// <summary>Without any input for so long: away; before that the question.</summary>
    public const double Away = 90, Ask = 75;
    /// <summary>A new host only listens at first.</summary>
    public const double Grace = 1;
    /// <summary>Decisions that only somebody else knows count for so long.</summary>
    public const double Known = 10;
    public const double Drift = 4;
    /// <summary>The slot of somebody lost is free for everyone then.</summary>
    public const double Free = 60;
    /// <summary>Nobody catches up for longer, even if there is nothing to decide at the moment.</summary>
    public const double Fast = 40;
    /// <summary>So long the pilot may keep quiet about where the ship is.</summary>
    public const double Ship = 5;
}

/// <summary>
/// Port of src/crew/session.ts: slots, roster, numbers of host and seat, away, lost, change of host (CREW.md section 7), sending and
/// receiving (3.4), order of the stages (3.5). It has no tables of its own: <see cref="CrewSystem"/> asks it every frame.
/// </summary>
public sealed partial class Session
{
    /// <summary>Highest jump of the host number one believes: whoever claims more only wants to use up the numbers.</summary>
    private const int Leap = 64;
    internal const string KeyName = "echolot.crew.key";

    /// <summary>Another player as the connection shows them.</summary>
    internal sealed class Peer(string id, double last)
    {
        public readonly string Id = id;
        public System.Text.Json.Nodes.JsonObject? Data;
        public double At = -1;
        /// <summary>Time of the last new packet, and number of packets.</summary>
        public double Last = last;
        public int N;
        /// <summary>In the room now; otherwise missing for so long.</summary>
        public bool Here;
        public double Gone;
        public bool Fresh, Same, HasVersion;
        public Hello? Hello;
        public Roster? Claim;
        public Claims? M;
        /// <summary>Last event heard, −1 = none yet.</summary>
        public int Seq = -1;
        /// <summary>Moments of the last bad packets.</summary>
        public readonly List<double> Bad = [];
        /// <summary>Nobody listens until then.</summary>
        public double Mute;
        public double Wait;
        public bool Lost;
        public double Since;
        /// <summary>Lost only because the own line is down.</summary>
        public bool Still;
        /// <summary>The others know that this one is aboard.</summary>
        public bool Told;
        public readonly Track<Figure> Track = new();
        public List<MachinePacket>? O;
        public Figure? Shown;
        public readonly CrewBody Body = new();
    }

    private sealed record Waiting(int I, int J, int Token, GameTask<(int I, int J)?> Task);

    private readonly GameCore g;
    private readonly JoinOptions _options;
    private readonly Clock _clock;
    private readonly Keys _keys;
    private readonly CoopSaves _saves;
    private readonly Func<double> _wall;

    private double _t, _was, _nowWas;
    private readonly OrderedDictionary<string, Peer> _peers = [];
    private List<Member> _members = [], _spareMembers = [], _spareActive = [];
    private List<Member> _active = [];
    private string? _hostId;
    private string _prevHost = "";
    /// <summary>From then on the new host decides.</summary>
    private double _hostAt;
    /// <summary>Highest host number that was heard.</summary>
    private long _top;
    private bool _seated;
    /// <summary>Goes on alone because the line is down.</summary>
    private bool _iso;
    /// <summary>Has followed or led somebody else for a while: decisions may differ.</summary>
    private bool _split;
    private bool _bye;
    private double _yields, _knownTill, _alone, _noHost, _unseated;

    // Stage
    private int _entered, _inI = -1, _inJ = -1, _tk = -1;
    private bool _begun, _loading, _joining;

    // Me
    private Who? _wish;
    private bool _ready;
    private string _name;
    /// <summary>Key for the next return: stays secret, the others only see its mark.</summary>
    private string _key;
    /// <summary>Key from last time; it is shown only to get the slot back, after that the new one counts.</summary>
    private string? _proof;
    private bool _prove;
    private string _mark;
    /// <summary>The key before this one: another host may know me only by it.</summary>
    private string? _past;
    private string _pastMark = "";
    /// <summary>
    /// Stored key when I opened this ship: perhaps the game was only started again and my crew has long been flying. The new one is
    /// stored only when somebody comes aboard.
    /// </summary>
    private readonly string? _first;
    private bool _kept;
    private string _why = "kicked";

    internal Session(GameCore game, ILink link, JoinOptions options, Clock clock, Keys keys)
    {
        g = game;
        Link = link;
        _options = options;
        _clock = clock;
        _keys = keys;
        _saves = new CoopSaves(game.Storage);
        _wall = options.Wall ?? TimeOfDay;
        Lead = options.Open;
        _name = Check.CleanName(options.Name) ?? "?";
        _key = options.Key ?? NewKey();
        _proof = options.Open ? null : options.Key ?? LoadKey();
        _mark = Marks.MarkOf(_key);
        for (var i = 0; i < _signals.Length; i++) _signals[i] = [];
        My = Blank(0, link.Me, true, _name);
        My.Lang = Loc.Lang;
        if (options.Open)
        {
            _seated = true;
            _hostId = _prevHost = link.Me;
            Roster = Roster with { Epoch = 1, Peers = [link.Me, null, null, null], Pilot = 0, Seat = 1, Marks = [_mark, null, null, null] };
            _top = 1;
            clock.Lead();
            _proof = options.Key;
            if (options.Key is null) _first = LoadKey();
        }
        Sync();
        Lobby = new CrewLobby(this, options.Code);
        link.OnEnd(Ended);
    }

    internal static double TimeOfDay() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    internal ILink Link { get; }
    internal CoopSaves Saves => _saves;
    /// <summary>Own slot, 0 to 3.</summary>
    public int Me { get; private set; }
    /// <summary>I decide: my packets carry r, s, z and so on.</summary>
    public bool Lead { get; private set; }
    /// <summary>A change is always a new object.</summary>
    internal Roster Roster { get; private set; } = new(0, new string?[4], new Who?[4], null, 0, false, false, false, new string?[4], []);
    public MemberList Members => new(_members);
    public ILobby Lobby { get; }
    public Member My { get; }
    /// <summary>
    /// Stage of the host. The mask belongs to the one entered here, so that rank and number do not jump in the middle of a scene.
    /// </summary>
    public Run Run { get; private set; } = new() { Mask = 1 };
    /// <summary>Newest state of the host.</summary>
    internal StagePacket? Truth { get; private set; }
    public bool Fast { get; set; }
    /// <summary>How often this computer had to catch up because it was behind (tests).</summary>
    internal int Repairs { get; private set; }
    public CrewSave Book { get; } = Cards.NewBook();
    /// <summary>Id of the journey, empty before it begins.</summary>
    internal string Id { get; private set; } = "";
    /// <summary>Not part of the crew any more: removed, or the connection has ended.</summary>
    public bool Out { get; private set; }
    /// <summary>Mission of the save game that is being loaded: the host knows the own stage only afterwards.</summary>
    public string? Loads { get; private set; }

    internal double Time => _t;
    internal long Top => _top;
    internal string? HostId => _hostId;
    internal int Entered => _entered;
    internal bool Begun => _begun;
    internal bool Loading => _loading;
    internal int GatesWaiting => _gates.Count;
    internal Dictionary<string, Func<double[], bool>> Guards { get; } = [];

    // ---------- Lobby ----------

    internal bool Seated => _seated;

    internal void Rename(string name) => _name = My.Name = Check.CleanName(name) ?? _name;

    internal void Pick(Who? who)
    {
        if (who is not null && Roster.Started && Roster.Whos[Me] is not null) return;
        _wish = who;
        if (!Lead) return;
        Assign();
        Sync();
    }

    internal void SetReady(bool on) => _ready = My.Ready = on;

    internal void Lock(bool on)
    {
        if (Lead) Roster = Roster with { Locked = on };
    }

    internal void Room(bool on)
    {
        if (Lead) Roster = Roster with { SameRoom = on };
    }

    // ---------- Information ----------

    /// <summary>Slot of the host, null = none at the moment.</summary>
    public int? HostSlot => _hostId is null ? null : SlotOf(_hostId);

    /// <summary>I am the host and have listened to what the old one decided last.</summary>
    public bool Host => Lead && _t >= _hostAt;

    public bool Pilot => Roster.Pilot == Me && _seated;

    /// <summary>
    /// If nobody sits at the controls (all outside, the pilot gone), the host says where the ship is: otherwise nobody who joins would
    /// know it.
    /// </summary>
    private bool Keeper => Pilot || (Lead && Roster.Pilot is null && _begun && _entered > 0);

    /// <summary>Who counts: there, awake, with a card. Nobody? Then the host. A changed list is a new object.</summary>
    public MemberList Active
    {
        get
        {
            var list = _spareActive;
            list.Clear();
            foreach (var m in _members)
            {
                if (m.Away || m.Lost || (m.Me ? _joining : PeerOf(m)?.Shown?.Loading == true)) continue;
                if (!Roster.Started || m.Picked) list.Add(m);
            }
            if (list.Count == 0) foreach (var m in _members) if (m.Peer == _hostId) list.Add(m);
            if (Same(list, _active)) return new MemberList(_active);
            _active = list;
            _spareActive = [];
            return new MemberList(list);
        }
    }

    private static bool Same(List<Member> a, IReadOnlyList<Member> b)
    {
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++) if (!ReferenceEquals(a[i], b[i])) return false;
        return true;
    }

    private int ActiveMask()
    {
        var mask = 0;
        foreach (var m in Active) mask |= 1 << m.Slot;
        return mask;
    }

    private Peer? PeerOf(Member m) => _peers.GetValueOrDefault(m.Peer);

    private int? SlotOf(string id) => Array.IndexOf(Roster.Peers, id) is >= 0 and var i ? i : null;

    private Member? MemberAt(int? slot)
    {
        foreach (var m in _members) if (m.Slot == slot) return m;
        return null;
    }

    public Figure? FigureOf(int slot) => MemberAt(slot) is { Me: false } m ? PeerOf(m)?.Shown : null;

    private void Emit(string kind, int slot, bool? free = null, LinkEnd? why = null) => g.Events.Emit("crew", new CrewEvent(kind, slot, free, why));

    private void Note(string text, string kind = "info") => g.Ui?.Notify(text, kind);

    private StorySystem? Story => g.Get<StorySystem>("story");

    /// <summary>Version of somebody in the room whose game is another one.</summary>
    internal VersionInfo? Stranger
    {
        get
        {
            foreach (var p in _peers.Values) if (p.Here && p.HasVersion && !p.Same) return Check.Version(p.Data);
            return null;
        }
    }

    internal Refusal? Refused
    {
        get
        {
            var r = Roster;
            var ban = Array.IndexOf(r.Banned, _mark) >= 0 || (_proof is not null && Array.IndexOf(r.Banned, Marks.MarkOf(_proof)) >= 0);
            if (Out) return _why == "lost" ? Refusal.Gone : ban ? Refusal.Removed : Refusal.Locked;
            if (_seated) return null;
            foreach (var p in _peers.Values) if (p.Here && p.HasVersion && !p.Same) return Refusal.Version;
            var u = _unseated;
            var host = _hostId is null ? null : _peers.GetValueOrDefault(_hostId);
            if (host is null) return u > 8 ? Refusal.Gone : null;
            if (u < 2) return null;
            if (ban) return Refusal.Removed;
            if (r.Locked) return Refusal.Locked;
            if (_t - host.Last > CrewTime.Grey) return u > 6.5 ? Refusal.Asleep : null;
            return Array.IndexOf(r.Peers, null) < 0 && u > 6.5 ? Refusal.Full : null;
        }
    }

    private void Ended(LinkEnd why)
    {
        if (_bye) return;
        Out = true;
        _why = why == LinkEnd.Lost ? "lost" : "refused";
        Emit("end", Me, why: why);
        if (!_begun) return;
        GoIso();
        Note(Loc.L(
            "Die Verbindung ist beendet. Du fliegst allein weiter. Eure Reise ist auf jedem Computer gespeichert: Jeder von euch kann mit ihr ein neues Schiff bereitstellen.",
            "The connection has ended. You fly on alone. Your journey is saved on every computer: any of you can start a new ship with it."), "warn");
    }

    // ---------- Frame ----------

    public void Update()
    {
        var now = _clock.Local;
        var d = Math.Min(0.5, Math.Max(0, now - _was));
        _was = now;
        _t += d;
        // The clock of the host has fallen back: old states would lie in the future and hide every new one.
        var c = _clock.Now();
        if (c < _nowWas - 0.5)
        {
            _shipTrack.Clear();
            foreach (var p in _peers.Values) p.Track.Clear();
        }
        _nowWas = c;
        if (!Out)
        {
            Read(d);
            PickHost(d);
            if (_hostId is not null && _peers.GetValueOrDefault(_hostId) is { Fresh: true } host) Take(host, true);
            foreach (var p in _peers.Values) if (p.Fresh) Take(p, false);
        }
        People(d);
        if (Lead) Rule(d);
        Sync();
        Self(d);
        Share();
        Flow(d);
        Others();
        Farewell(d);
    }

    // ---------- Key for coming back ----------

    private static string NewKey()
    {
        var bytes = RandomNumberGenerator.GetBytes(12);
        return Marks.Word(Array.ConvertAll(bytes, b => (int)b));
    }

    private static bool GoodKey(string? key)
    {
        if (key?.Length != 12) return false;
        foreach (var c in key) if (!char.IsAsciiLetterOrDigit(c)) return false;
        return true;
    }

    private string? LoadKey()
    {
        if (Link.Kind == "loop") return null;
        try
        {
            return g.Storage.Get(KeyName) is { } key && GoodKey(key) ? key : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void KeepKey()
    {
        _kept = true;
        if (_options.Key is null && Link.Kind != "loop") SaveGame.TrySet(g.Storage, KeyName, _key);
    }

    /// <summary>Got a slot: from now on the new key counts, the one shown is used up.</summary>
    private void Settled()
    {
        KeepKey();
        if (_proof is not null)
        {
            _past = _proof;
            _pastMark = Marks.MarkOf(_past);
        }
        _proof = _options.Key;
        _prove = false;
    }

    /// <summary>The own ship, just opened (or the one I followed), gives way to another: there I prove myself with the key from before.</summary>
    private void Regain()
    {
        if (_options.Key is not null) return;
        _proof = _first ?? _past;
        _prove = false;
    }

    /// <summary>Shows the old key as soon as it is clear that no other game on this computer is using it.</summary>
    private void Reveal()
    {
        if (_proof is null || _prove || _unseated < 0.3 || _hostId is null) return;
        var mark = Marks.MarkOf(_proof);
        Peer? other = null;
        foreach (var p in _peers.Values)
        {
            if (!p.Here || p.Hello?.Mark != mark || _t - p.Last >= 1.5) continue;
            other = p;
            break;
        }
        if (other is { N: > 4 } && _unseated > 1) _proof = null;
        else if (other is null || (other.N < 2 && _unseated > 1.2)) _prove = true;
    }
}
