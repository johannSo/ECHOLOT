using System.Text.Json.Nodes;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Crew;

// Port of the packets in src/crew/types.ts, checked and decoded (CREW.md 3.4). The letter is the key in the packet.

/// <summary>`h`</summary>
/// <param name="Bye">Is leaving, nobody shall wait.</param>
/// <param name="Yield">Too slow, gives up being host.</param>
/// <param name="Mark">Mark (hash) of the key for coming back, 12 characters.</param>
/// <param name="Waits">Was here before and will prove it in a moment.</param>
/// <param name="Old">Mark of the key that proves it now.</param>
public sealed record Hello(int Proto, string Hash, Lang Lang, string Name, Who? Who, bool Ready, bool Loading, bool Bye, bool Yield, string Mark, bool Waits, string? Old);

/// <summary>`p`, 66 bytes. Ref: null = on board or in the dive. T: clock of the crew in s.</summary>
public sealed record Figure
{
    public string? Ref { get; init; }
    public bool Dive { get; init; }
    public bool Out { get; init; }
    public EvaState State { get; init; }
    public bool Lamp { get; init; }
    public bool Visor { get; init; }
    public bool Receiver { get; init; }
    public bool Scanning { get; init; }
    public bool Locked { get; init; }
    public bool Menu { get; init; }
    public bool Hidden { get; init; }
    public bool Loading { get; init; }
    public bool Backward { get; init; }
    public bool Third { get; init; }
    /// <summary>Holds F.</summary>
    public bool Hold { get; init; }
    public bool Cabin { get; init; }
    public bool Away { get; init; }
    public double T { get; init; }
    public DVec3 Pos { get; init; }
    public DVec3 Vel { get; init; }
    public DVec3 Fwd { get; init; }
    public DVec3 Face { get; init; }
    public double Pitch { get; init; }
    public CrewGait Gait { get; init; }
    public double FootH { get; init; }
    public double O2 { get; init; }
    public double Gas { get; init; }
    public string? Clip { get; init; }
    public double ClipT { get; init; }
    public int Carry { get; init; }
    public Station Station { get; init; }
    public int Beam { get; init; }
    public double Fill { get; init; }
    public double Noise { get; init; }
    public double Level { get; init; }
}

/// <summary>Measured things and entries that are missing in the host's card.</summary>
public sealed record MoreFound(IReadOnlyList<string> Scanned, IReadOnlyList<string> Log);

/// <summary>`m`. Known: decisions of the old host that the new one does not know yet.</summary>
public sealed record Claims(int Run, Dictionary<string, double[]> Keys, Dictionary<Signal, double[]> Signals, Dictionary<string, Rec> Known, MoreFound? More);

/// <summary>`e`</summary>
public sealed record EventRec(int Seq, EventKind Kind, double[] V);

/// <summary>`u`, 80 bytes</summary>
public sealed record ShipPacket
{
    public required string Ref { get; init; }
    public bool Landed { get; init; }
    public bool Lights { get; init; }
    public bool Decoupled { get; init; }
    public bool Auto { get; init; }
    public bool GearDown { get; init; }
    public bool Hatch { get; init; }
    public bool Cockpit { get; init; }
    public bool Crashed { get; init; }
    public bool Cruise { get; init; }
    public double T { get; init; }
    public int Seat { get; init; }
    public int Seq { get; init; }
    public DVec3 Pos { get; init; }
    public DVec3 Vel { get; init; }
    public DQuat Quat { get; init; } = DQuat.Identity;
    public DVec3 Rate { get; init; }
    public double Fuel { get; init; }
    public double Throttle { get; init; }
    public double Gear { get; init; }
    public double ThrMain { get; init; }
    public double ThrLift { get; init; }
    public DVec3 Rcs { get; init; }
    public DVec3 RcsRot { get; init; }
    public double Shake { get; init; }
    public double Noise { get; init; }
    public double AutoDist { get; init; }
}

/// <summary>`c`. From: old reference body, Pos and Quat are in its axes.</summary>
public sealed record CruisePacket(int Seq, string From, string Body, string? Place, double T0, double Seconds, double Jd0, double Fuel, DVec3 Pos, DQuat Quat);

/// <summary>One entry of `o`, 48 bytes</summary>
public sealed record MachinePacket
{
    public required string Id { get; init; }
    public MachinePhase Phase { get; init; }
    public bool Awake { get; init; }
    public bool Off { get; init; }
    public bool Open { get; init; }
    public bool Battery { get; init; }
    public bool Held { get; init; }
    public int Hits { get; init; }
    public int Need { get; init; }
    public int? Target { get; init; }
    /// <summary>Beginning of the phase.</summary>
    public double T { get; init; }
    /// <summary>Beginning of the ring, null = none.</summary>
    public double? Ring { get; init; }
    public DVec3 Pos { get; init; }
    public DVec3 Fwd { get; init; }
    public double Horn { get; init; }
    public double Fill { get; init; }
    public double Speed { get; init; }
    /// <summary>Length of this listening phase, s.</summary>
    public double Listen { get; init; }
}

/// <summary>`r`</summary>
/// <param name="Whos">Cards the host has confirmed.</param>
/// <param name="Marks">Mark per slot: by it every host recognises who comes back.</param>
/// <param name="Banned">Marks of those removed last, at most four.</param>
public sealed record Roster(long Epoch, string?[] Peers, Who?[] Whos, int? Pilot, int Seat, bool Locked, bool Started, bool SameRoom, string?[] Marks, string[] Banned);

/// <summary>`s`. Old: decisions of the stage before, as long as somebody is still in it.</summary>
public sealed record StagePacket : Run
{
    public double Jd { get; init; }
    public Dictionary<string, Rec> Done { get; init; } = [];
    public Dictionary<string, Rec>? Old { get; init; }
}

/// <summary>`l`. Id: basic id of the line.</summary>
/// <param name="Seq">1 to <see cref="MaxSeq"/>, then from the beginning; 0 = none.</param>
public sealed record SpokenPacket(int Seq, string Id, double T0, bool Bark)
{
    public const int MaxSeq = 1_000_000_000;
}

/// <summary>Part of `w`, 20 bytes</summary>
public sealed record StormPacket
{
    /// <summary>"aus", "zieht auf", "da" or "vorbei".</summary>
    public string Phase { get; set; } = "aus";
    public bool[] Fixed { get; set; } = [false, false, false];
    public int? Loose { get; set; }
    /// <summary>Order of <see cref="MastPose"/>.</summary>
    public int State { get; set; }
    public double T { get; set; }
    public double Lean { get; set; }
    public double FallX { get; set; }
    public double FallY { get; set; }
    public int? Creak { get; set; }
    public int Missed { get; set; }
    public double CreakT { get; set; }
}

/// <summary>Part of `w`, 14 bytes. The host fills in the same one every frame, therefore it can be changed.</summary>
public sealed record IcePacket
{
    /// <summary>"aus", "läuft", "pause" or "fertig".</summary>
    public string State { get; set; } = "aus";
    /// <summary>Bit mask of the pieces on their way.</summary>
    public int Live { get; set; }
    public double T { get; set; }
    public double Sample { get; set; }
    public int Hits { get; set; }
    public double[] Crack { get; set; } = new double[6];
    public int Broken { get; set; }
}

/// <summary>One piece of `i`, 28 bytes (IcePiece in types.ts)</summary>
public sealed record IcePacketPiece(int Slot, bool Big, int Seed, double T0, DVec3 Off, DVec3 Vel, double R);

/// <summary>One answer in `T` or question in `a`: number of the question, time in ms.</summary>
public readonly record struct ClockPair(double N, double Ms);

public sealed record CardPost(int K)
{
    /// <summary>Null: given for free, its place has not been looked for yet.</summary>
    public double? Lat { get; init; }
    public double? Lon { get; init; }
    public double? H { get; init; }
    public double? Y { get; init; }
}

public sealed record CardMachine(double Lat, double Lon, double Heading, int Hits, bool Off, bool Battery);

public sealed record CardProp(double Lat, double Lon, double H, bool Wire);

/// <summary>Mast on Titan: P post, M foot, A anchors, S which ones hold, O done.</summary>
public sealed record StormSave(string P, double[] M, double[][] A, int[] S, int O);

/// <summary>`z`, the card with the whole state of the story (CREW.md 3.6)</summary>
public sealed record Card
{
    /// <summary>Id of the journey, 8 characters.</summary>
    public required string Id { get; init; }
    public Dictionary<string, CardPost> Posts { get; init; } = [];
    public Dictionary<string, CardMachine> Machines { get; init; } = [];
    public Dictionary<string, CardProp> Props { get; init; } = [];
    public StormSave? Storm { get; init; }
    /// <summary>Numbers, or a text for "branch".</summary>
    public JsonObject Flags { get; init; } = [];
    public IReadOnlyList<string> Log { get; init; } = [];
    public IReadOnlyList<string> Scanned { get; init; } = [];
    public IReadOnlyList<string> Heard { get; init; } = [];
    public CrewSave Crew { get; init; } = new();
    public double PlayTime { get; init; }
    public double Fuel { get; init; }
    public bool Receiver { get; init; }
}

/// <summary>A checked packet; missing parts were absent or not allowed.</summary>
public sealed record Packet
{
    public Hello? H { get; set; }
    public Figure? P { get; set; }
    public Claims? M { get; set; }
    public List<EventRec>? E { get; set; }
    /// <summary>Question to the clock of the host (`a`).</summary>
    public ClockPair? A { get; set; }
    public ShipPacket? U { get; set; }
    public CruisePacket? C { get; set; }
    public List<MachinePacket>? O { get; set; }
    public Roster? R { get; set; }
    public StagePacket? S { get; set; }
    public SpokenPacket? L { get; set; }
    public StormPacket? Storm { get; set; }
    public IcePacket? Ice { get; set; }
    public List<IcePacketPiece>? I { get; set; }
    public Card? Z { get; set; }
    /// <summary>Answers of the host's clock per slot (`T`).</summary>
    public ClockPair?[]? Answers { get; set; }
}
