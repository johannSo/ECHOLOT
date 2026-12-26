using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>The four people a player can be. The order goes over the network.</summary>
public enum Who { Mika, Robin, Kim, Sascha }

/// <summary>What somebody does on board. Down = lies without air. The order goes over the network.</summary>
public enum Station { None, Pilot, Mast, Belly, Stern, Down }

/// <summary>The three sensor heads of the ship.</summary>
public enum Head { Mast, Belly, Stern }

/// <summary>Who has to agree: anybody, all active players, or more than half of them.</summary>
public enum By { Any, All, Most }

/// <summary>Course is a wish on the map: [index in the bodies, index in the places + 1, or 0]. The order goes over the network.</summary>
public enum Signal { Skip, Cruise, Seat, Rot, Ready, Launch, Course }

/// <summary>Ornament or forgivable: a late player may miss them. Repair = kind of the small repair that worked. The order goes over the network.</summary>
public enum EventKind { Ping, Phrase, Power, Help, Air, Sonar, Pulse, Crash, Sight, Repair }

public enum RepairKind { Blitz, Eis, Landung, Crash }

/// <summary>Best thing to do in a fight against a machine: make noise, aim the beam, hold on to it from behind.</summary>
public enum Part { Krach, Strahl, Griff }

public enum FindId { FindErde, FindSonne, FindLuecke, FindJupiter, FindSaturn, FindUranus, FindNeptun }

/// <summary>Why a ship cannot be joined. Asleep = only for now: the host does not answer, later it goes on by itself.</summary>
public enum Refusal { Full, Locked, Version, Gone, Asleep, Removed }

public enum CastOff
{
    /// <summary>A new journey.</summary>
    New,
    /// <summary>A saved journey of a crew.</summary>
    Crew,
    /// <summary>A copy of the own solo journey.</summary>
    Solo,
}

/// <summary>
/// Port of the tables of src/crew/types.ts. Tables whose index goes over the network are only ever extended at the end.
/// </summary>
public static class CrewTables
{
    public const int Proto = 2;
    public const int Max = 4;

    public static readonly IReadOnlyList<Who> Everybody = [Who.Mika, Who.Robin, Who.Kim, Who.Sascha];
    /// <summary>By person, not by slot.</summary>
    public static readonly IReadOnlyList<string> Color = ["#EDE6D6", "#C9875A", "#9DB08A", "#D8C27A"];
    public static readonly IReadOnlyList<string> FullName = ["Mika Arndt", "Robin Falk", "Kim Osei", "Sascha Demir"];
    public static readonly IReadOnlyList<Head> Heads = [Head.Mast, Head.Belly, Head.Stern];

    /// <summary>What can be carried: 0 nothing, 1 power source, 2 antenna, 3 battery.</summary>
    public static readonly IReadOnlyList<string?> Carry = [null, "quelle", "antenne", "batterie"];

    /// <summary>Animations of the figure by index.</summary>
    public static readonly IReadOnlyList<string> Clips =
    [
        "idle", "walk_1g", "walk_mars", "lope_moon", "hop_micro", "jump_start", "air", "land", "turn_left", "turn_right", "interact",
        "kneel_scan_in", "kneel_scan", "kneel_scan_out", "look_down", "look_up", "climb_ladder", "sit",
    ];

    /// <summary>Machines in a packet: id by index. Index 4 is the second machine at the place.</summary>
    public static readonly IReadOnlyList<string> Machines = ["moon", "mars", "callisto", "ganymede", "zwei"];

    /// <summary>Machine phases by index.</summary>
    public static readonly IReadOnlyList<MachinePhase> Phases =
        [MachinePhase.Sleep, MachinePhase.Drive, MachinePhase.Anchor, MachinePhase.Hammer, MachinePhase.Listen, MachinePhase.Off];

    private static readonly string[] WhoIds = ["mika", "robin", "kim", "sascha"];
    private static readonly string[] SignalIds = ["skip", "cruise", "seat", "rot", "ready", "launch", "course"];
    private static readonly string[] FindIds = ["find_erde", "find_sonne", "find_luecke", "find_jupiter", "find_saturn", "find_uranus", "find_neptun"];

    public static string ColorOf(Who who) => Color[(int)who];

    /// <summary>Name in packets and save games: "mika", "robin", "kim", "sascha".</summary>
    public static string Id(this Who who) => WhoIds[(int)who];
    public static string Id(this Signal signal) => SignalIds[(int)signal];
    /// <summary>Name in keys and save games, for example "find_erde".</summary>
    public static string Id(this FindId find) => FindIds[(int)find];

    public static Who? WhoOf(string? id) => Array.IndexOf(WhoIds, id) is >= 0 and var i ? (Who)i : null;
    public static Signal? SignalOf(string? id) => Array.IndexOf(SignalIds, id) is >= 0 and var i ? (Signal)i : null;
    public static FindId? FindOf(string? id) => Array.IndexOf(FindIds, id) is >= 0 and var i ? (FindId)i : null;

    /// <summary>The sensor head of a station, or null.</summary>
    public static Head? HeadOf(Station station) => station switch
    {
        Station.Mast => Head.Mast,
        Station.Belly => Head.Belly,
        Station.Stern => Head.Stern,
        _ => null,
    };

    public static Station StationOf(Head head) => head switch
    {
        Head.Mast => Station.Mast,
        Head.Belly => Station.Belly,
        _ => Station.Stern,
    };

    /// <summary>Name of a head in texts and marks: "mast", "belly", "stern".</summary>
    public static string Id(this Head head) => head switch
    {
        Head.Mast => "mast",
        Head.Belly => "belly",
        _ => "stern",
    };
}

/// <summary>Figure outside, or capsule (Dive), at the moment shown. Places are true; in the dive in its own axes.</summary>
public sealed class CrewBody
{
    public DVec3 Pos, Vel;
    public DVec3 Up = DVec3.UnitY;
    public DVec3 Fwd = new(0, 0, -1), Face = new(0, 0, -1);
    public double Pitch;
    public bool Grounded = true;
    public double FootH;
    public bool Lamp, Visor, Receiver;
    public EvaState State = EvaState.Ground;
    public string? Clip;
    public double ClipT;
    public CrewGait Gait = new() { Right = 0.5, Stride = 1.6 };
    public bool Dive;
}

public struct CrewGait
{
    public double Phase, Right, Lope, Move, Speed, Stride;
}

/// <summary>One player, as this computer knows them. Whoever looks at it changes nothing except where noted.</summary>
public sealed class Member
{
    /// <summary>The own one changes when the host gives this player another slot.</summary>
    public required int Slot { get; set; }
    public string Peer { get; set; } = "";
    public bool Me { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Before <see cref="Picked"/> only a free stand-in, never the same for two.</summary>
    public Who Who { get; set; }
    /// <summary>The card is confirmed by the host.</summary>
    public bool Picked { get; set; }
    public Lang Lang { get; set; }
    public string Color { get; set; } = CrewTables.Color[0];
    public bool Ready { get; set; }
    public bool Loading { get; set; }
    public bool Menu { get; set; }
    public bool Hidden { get; set; }
    /// <summary>Seconds without any input.</summary>
    public double Idle { get; set; }
    public bool Away { get; set; }
    public bool Lost { get; set; }
    /// <summary>Seconds since the last packet; from 3 on the label is grey and the figure stands still.</summary>
    public double Gap { get; set; }
    /// <summary>The own one may be set by the heads (mast, belly, stern).</summary>
    public Station Station { get; set; }
    /// <summary>Null = on board.</summary>
    public CrewBody? Body { get; set; }
    /// <summary>View of the head in the axes of the ship.</summary>
    public double AimYaw { get; set; }
    public double AimPitch { get; set; }
    /// <summary>What the beam points at: 0 nothing, 1 to 6 a piece of ice, 16 and 17 a machine.</summary>
    public int Beam { get; set; }
    /// <summary>Own share there, 0…1.</summary>
    public double Fill { get; set; }
    public double O2 { get; set; } = 1;
    /// <summary>Reception 0…1.</summary>
    public double Level { get; set; }
    public double Noise { get; set; }
    /// <summary>Index in <see cref="CrewTables.Carry"/>.</summary>
    public int Carry { get; set; }
}

/// <summary>Who decided it, and up to six finite numbers.</summary>
public sealed record Rec(int Slot, double[] V);

/// <summary>Numbers by head count (scale.ts).</summary>
/// <param name="Beams">Factor for 1, 2, 3, 4 beams at once.</param>
public sealed record Scale(int Moon, int Mars, int Free, int Ice, double Storm, int Ropes, IReadOnlyList<double> Beams);

/// <summary>The running stage as the host counts it. A changed one is a new object.</summary>
public record Run
{
    /// <summary>Grows with every stage. (Run in the browser version.)</summary>
    public int No { get; init; }
    public int I { get; init; }
    public int J { get; init; }
    /// <summary>Bit mask of the active players when this stage began.</summary>
    public int Mask { get; init; }
    public bool Quiet { get; init; }
    public bool Rescue { get; init; }
    /// <summary>Countdown: moment of the launch (clock of the crew), null = none.</summary>
    public double? Launch { get; init; }
}

/// <summary>What the save game of a crew has in addition (field "crew").</summary>
public sealed class CrewSave
{
    public Who? Who { get; set; }
    public Dictionary<Who, string> Names { get; init; } = [];
    /// <summary>The decision on Triton: "answer" or "listen".</summary>
    public Dictionary<Who, string> Hands { get; init; } = [];
    /// <summary>Ids of letters that were passed on.</summary>
    public List<string> Shared { get; init; } = [];
}

/// <summary>Saved journey of a crew.</summary>
/// <param name="At">Last played, ms since 1970.</param>
/// <param name="Key">Secret key by which the slot is found again.</param>
/// <param name="Save">Its field Crew is never null.</param>
public sealed record CoopFile(string Id, double At, string Key, SaveFile Save);

/// <summary>Saved journey of a crew as the lobby offers it.</summary>
/// <param name="Date">Date in the story.</param>
/// <param name="At">Last played, ms since 1970.</param>
public sealed record Journey(string Id, string Step, string Title, string Date, bool Done, double PlayTime, double At, IReadOnlyList<string> Names);

/// <summary>Before casting off, and on the page "crew" of the menu.</summary>
public interface ILobby
{
    string Code { get; }
    bool Started { get; }
    bool Locked { get; }
    /// <summary>All sit in the same room: personal lines only as subtitles.</summary>
    bool SameRoom { get; }
    /// <summary>Not confirmed by a host yet.</summary>
    bool Waiting { get; }
    /// <summary>Nothing can be saved here, the journey lasts until the game is closed.</summary>
    bool Memory { get; }
    Refusal? Refused { get; }
    void Name(string name);
    /// <summary>Takes a card or puts it back; only valid once Member.Who shows it.</summary>
    void Pick(Who? who);
    void Ready(bool on);
    /// <summary>Host only.</summary>
    void Lock(bool on);
    /// <summary>Host only.</summary>
    void Room(bool on);
    /// <summary>Host only.</summary>
    void Kick(int slot);
    /// <summary>Host only. id = journey from <see cref="Journeys"/>, otherwise the newest.</summary>
    void CastOff(CastOff how, string? id = null);
    /// <summary>Newest journey of a crew on this computer.</summary>
    Journey? Saved();
    /// <summary>All journeys with crews on this computer, the newest first, at most four.</summary>
    IReadOnlyList<Journey> Journeys();
}

/// <summary>What others say about a machine right now.</summary>
/// <param name="At">Time of the packet.</param>
public readonly record struct Rival(int Slot, double At, MachinePacket M);

/// <summary>Contributions to the next packet, by the letter they have there.</summary>
public sealed class FeedKey<T>(string name) where T : class
{
    public string Name => name;
}

/// <summary>What systems exchange through <see cref="ICrew.Put"/> and <see cref="ICrew.Feed"/>.</summary>
public static class Feeds
{
    public static readonly FeedKey<ShipPacket> Ship = new("u");
    public static readonly FeedKey<CruisePacket> Cruise = new("c");
    public static readonly FeedKey<IReadOnlyList<MachinePacket>> Machines = new("o");
    public static readonly FeedKey<SpokenPacket> Spoken = new("l");
    public static readonly FeedKey<StormPacket> Storm = new("storm");
    public static readonly FeedKey<IcePacket> Ice = new("ice");
    public static readonly FeedKey<IReadOnlyList<IcePacketPiece>> Pieces = new("i");
}

/// <summary>Members of a crew, read in every frame: foreach over an interface would allocate its enumerator each time.</summary>
public readonly struct MemberList(List<Member> list) : IReadOnlyList<Member>
{
    public int Count => list.Count;
    public Member this[int index] => list[index];
    public List<Member>.Enumerator GetEnumerator() => list.GetEnumerator();
    IEnumerator<Member> IEnumerable<Member>.GetEnumerator() => list.GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => list.GetEnumerator();
}

/// <summary>Port of the interface Crew in src/crew/types.ts: everything the game knows about its crew. Null in solo play (<see cref="GameCore.Crew"/>).</summary>
public interface ICrew : IGameSystem
{
    /// <summary>Own slot, 0 to 3.</summary>
    int Me { get; }
    bool Host { get; }
    /// <summary>Slot of the host, null = none at the moment.</summary>
    int? Boss { get; }
    /// <summary>This player has the pilot's seat.</summary>
    bool Pilot { get; }
    /// <summary>Number of active players, at least 1.</summary>
    int N { get; }
    MemberList Members { get; }
    MemberList Active { get; }
    Member? Who(Who who);
    Member My { get; }
    ILobby Lobby { get; }
    Run At { get; }
    /// <summary>Countdown to the launch (<see cref="Run.Launch"/>), clock of the crew; null = none. Counts only at the host, which sends it to all.</summary>
    void SetLaunch(double? at);
    Scale Scale { get; }
    /// <summary>Set by the script: no labels, marks, hints.</summary>
    bool Quiet { get; set; }
    /// <summary>Clock of the crew in s, the same everywhere (±40 ms).</summary>
    double Now();
    /// <summary>State shown of somebody else's figure with all its switches; null = none.</summary>
    Figure? Figure(int slot);
    /// <summary>Names, the decision on Triton, letters passed on: part of the crew's save game. What the host enters, all get.</summary>
    CrewSave Book { get; }

    // ---------- Named decisions of a stage ----------

    void Claim(string key, params double[] v);
    void Unclaim(string key);
    /// <summary>Who claims the key now, the first one first.</summary>
    IReadOnlyList<int> Claims(string key);
    /// <summary>Numbers of this claim, null = none.</summary>
    double[]? Said(string key, int slot);
    /// <summary>Rule fulfilled? Then the first one with their numbers, otherwise null; the host decides with it.</summary>
    Rec? Met(string key, By by = By.Any);
    Rec? Rec(string key);
    /// <summary>Numbers that only one player knows after a change of host count only if ok thinks them possible. Valid for this stage.</summary>
    void Guard(string key, Func<double[], bool> ok);
    /// <summary>Host only.</summary>
    void Settle(string key, Rec rec);
    /// <summary>Host only.</summary>
    void Revoke(string key);

    /// <summary>Null takes the signal back.</summary>
    void Signal(Signal name, params double[]? v);
    IReadOnlyDictionary<int, double[]> Signals(Signal name);
    /// <summary>Also takes effect on oneself.</summary>
    void Event(EventKind kind, params double[] v);
    /// <summary>handler: from (slot), kind, numbers. The returned action unsubscribes.</summary>
    Action OnEvent(Action<int, EventKind, double[]> handler);

    /// <summary>Before every stage; null = the story was broken off.</summary>
    GameTask<(int I, int J)?> Gate(int i, int j);
    /// <summary>Catching up: no pauses, no sound, no fades. Ends by itself.</summary>
    bool Fast { get; set; }

    /// <summary>Counts as soon as the seat is free: at once at the host, otherwise as a wish that stands until then.</summary>
    void TakeSeat();
    /// <summary>Stands up, the first wish gets the seat; or takes back the own wish.</summary>
    void LeaveSeat();

    /// <summary>Is anybody outside, me included?</summary>
    bool AnyOut();
    IReadOnlyList<Member> Within(in DVec3 p, double r);
    Member? Nearest(in DVec3 p);

    /// <summary>Contribution to the next packet; without effect if not allowed (CREW.md section 4). Null takes it away.</summary>
    void Put<T>(FeedKey<T> key, T? value) where T : class;
    /// <summary>Newest checked state of whoever may send it, the own included; machines of all owners together.</summary>
    T? Feed<T>(FeedKey<T> key) where T : class;
    /// <summary>What others say about this machine right now, the host first.</summary>
    IReadOnlyList<Rival> Rivals(string machine);
    /// <summary>Writes the ship of whoever has the seat, at the moment shown, into g.Ship; false = nothing there yet or pilot oneself.</summary>
    bool ShowShip();
    /// <summary>Keeps the save game of the crew; the story calls it instead of saving itself.</summary>
    void Keep(SaveFile save);
    /// <summary>Saves and says goodbye; <see cref="Left"/> completes when the game may go back to the title screen.</summary>
    void Leave();
    /// <summary>Called once the crew is left for good (location.reload in the browser version).</summary>
    Action? Left { get; set; }
    /// <summary>This computer cannot keep up any more: somebody else shall be host.</summary>
    void HandOver();

    // ---------- Parts ----------

    IHeads Heads { get; }
    ISeats Seats { get; }
    IFinds Finds { get; }
    IMark Mark { get; }
    IFigures Figures { get; }
    ICabinCrew Cabin { get; }
    ITags Tags { get; }
    IPings Pings { get; }
    IHelp Help { get; }
    ICapsules Capsules { get; }
    IBrawl Brawl { get; }
    IIceCrew IceCrew { get; }
    IRopes Ropes { get; }
    IRepair Repair { get; }
    ICrewUi Ui { get; }
    ICrewSound Sound { get; }
    Radio Radio { get; }
}
