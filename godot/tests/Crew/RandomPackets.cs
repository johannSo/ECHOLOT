using System.Text.Json.Nodes;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.Story.Missions;
using Echolot.Core.World;

namespace Echolot.Tests.Crew;

/// <summary>Random valid contents of packets, port of mk and packet in tests/crewunit.mjs, and of the damage done to them.</summary>
internal sealed class RandomPackets(uint seed)
{
    public static readonly From Host = new(0, true, 5, _ => true);
    private static readonly string[] Refs = [.. Bodies.All.Select(b => b.Id)];
    private readonly Rng _random = new(seed);

    public double Next() => _random.Next();
    public int Int(int n) => (int)(_random.Next() * n);
    public bool Bit() => _random.Next() < 0.5;
    public T Pick<T>(IReadOnlyList<T> list) => list[Int(list.Count)];
    private DVec3 Vec(double k) => new DVec3(Next() * 2 - 1, Next() * 2 - 1, Next() * 2 - 1) * k;
    private DVec3 Dir() => Vec(1).Normalized();
    private DVec3 Spot(string body) => Dir() * (Bodies.Get(body).R * (1 + Next() * 0.05) + 2);
    private string[] Some(IEnumerable<string> list, bool all = false) => [.. list.Where(_ => all || Next() < 0.4)];

    public Figure Figure()
    {
        var kind = Int(3);
        var body = kind == 0 ? Pick(Refs) : null;
        return new Figure
        {
            Ref = body, Dive = kind == 1, Out = kind < 2, State = (EvaState)Int(4), Lamp = Bit(), Visor = Bit(), Receiver = Bit(), Scanning = Bit(), Locked = Bit(),
            Menu = Bit(), Hidden = Bit(), Loading = Bit(), Backward = Bit(), Third = Bit(), Hold = Bit(), Cabin = Bit(), Away = Bit(), T = Next() * 4e6,
            Pos = body is not null ? Spot(body) : kind == 1 ? Vec(900) + new DVec3(0, 1.5608e6, 0) : DVec3.Zero,
            Vel = Vec(80), Fwd = Dir(), Face = Dir(), Pitch = Next() * 2.8 - 1.4,
            Gait = new CrewGait { Phase = Next(), Right = Next(), Lope = Next(), Move = Next(), Speed = Next() * 12, Stride = Next() * 5 },
            FootH = Next() * 5, O2 = Next(), Gas = Next(), Clip = Bit() ? Pick(CrewTables.Clips) : null, ClipT = Next() * 25, Carry = Int(4), Station = (Station)Int(6),
            Beam = Pick([0, 1, 2, 3, 4, 5, 6, 16, 17]), Fill = Next(), Noise = Next(), Level = Next(),
        };
    }

    public ShipPacket Ship()
    {
        var body = Pick(Refs);
        return new ShipPacket
        {
            Ref = body, Landed = Bit(), Lights = Bit(), Decoupled = Bit(), Auto = Bit(), GearDown = Bit(), Hatch = Bit(), Cockpit = Bit(), Crashed = Bit(),
            Cruise = Bit(), T = Next() * 4e6, Seat = Int(65536), Seq = Int(65536), Pos = Spot(body), Vel = Vec(9e3),
            Quat = new DQuat(Next() - 0.5, Next() - 0.5, Next() - 0.5, Next() - 0.5).Normalized(), Rate = Vec(3), Fuel = Next(), Throttle = Next(), Gear = Next(),
            ThrMain = Next(), ThrLift = Next(), Rcs = Vec(1), RcsRot = Vec(1), Shake = Next() * 2, Noise = Next(), AutoDist = Next() * 1e5,
        };
    }

    public MachinePacket Machine()
    {
        var id = Pick(CrewTables.Machines);
        return new MachinePacket
        {
            Id = id, Phase = (MachinePhase)Int(6), Awake = Bit(), Off = Bit(), Open = Bit(), Battery = Bit(), Held = Bit(), Hits = Int(21), Need = Int(21),
            Target = Pick<int?>([null, 0, 1, 2, 3]), T = Next() * 4e6, Ring = Bit() ? 1 + Next() * 4e6 : null, Pos = Spot(Check.MachineBody[id]), Fwd = Dir(),
            Horn = Next() * 2 - 1, Fill = Next(), Speed = Next() * 2.5, Listen = Next() * 60,
        };
    }

    public StormPacket Storm() => new()
    {
        Phase = Pick(["aus", "zieht auf", "da", "vorbei"]), Fixed = [Bit(), Bit(), Bit()], Loose = Pick<int?>([null, 0, 1, 2]), State = Int(8), T = Next() * 4e6,
        Lean = Next() * 2 - 1, FallX = Next() * 2 - 1, FallY = Next() * 2 - 1, Creak = Pick<int?>([null, 0, 1, 2]), Missed = Int(200), CreakT = Next() * 600,
    };

    public IcePacket Ice() => new()
    {
        State = Pick(["aus", "läuft", "pause", "fertig"]), Live = Int(64), T = Next() * 600, Sample = Next(), Hits = Int(200),
        Crack = [Next(), Next(), Next(), Next(), Next(), Next()], Broken = Int(60000),
    };

    public List<IcePacketPiece> Pieces() =>
        [.. Enumerable.Range(0, Int(7)).Select(slot => new IcePacketPiece(slot, Bit(), Int(65536), Next() * 4e6, Vec(3000), Vec(200), Next() * 60))];

    /// <param name="full">Everything that fits in.</param>
    public Card Card(bool full = false)
    {
        bool Yes() => full || Bit();
        double Lat() => Next() * 180 - 90;
        double Lon() => Next() * 360 - 180;
        var flags = new JsonObject();
        foreach (var k in Some(Wire.Flags, full)) flags[k] = 1.0;
        if (Yes()) flags["branch"] = Pick(["answer", "listen"]);
        foreach (var (k, max) in Wire.Counts) if (Yes()) flags[k] = (double)Int(max + 1);
        const string longest = "ÄÖÜäöüßÄÖÜäöüß12";
        var crew = new CrewSave { Hands = { [Who.Mika] = "answer" }, Shared = [.. Some(Wire.Letters, full)] };
        foreach (var who in full ? CrewTables.Everybody : [Who.Mika, Who.Kim]) crew.Names[who] = full ? longest : who == Who.Mika ? "Lea" : "Ümit";
        if (Yes()) crew.Hands[Who.Robin] = "listen";
        var mast = Spot("titan");
        double[] m = [mast.X, mast.Y, mast.Z];
        return new Card
        {
            Id = "abcd2345",
            Posts = Some(Wire.Posts, full).ToDictionary(k => k, _ => Yes()
                ? new CardPost(Int(3)) { Lat = Lat(), Lon = Lon(), H = Next() * 5, Y = Yes() ? Next() * 99 : null } : new CardPost(Int(3))),
            Machines = Some(CrewTables.Machines, full).ToDictionary(k => k, _ => new CardMachine(Lat(), Lon(), Next() * 6, Int(9), Bit(), Bit())),
            Props = Some(Wire.Props, full).ToDictionary(k => k, _ => new CardProp(Lat(), Lon(), Next() * 3, Bit())),
            Storm = Yes() ? new StormSave("titan", m, [.. Enumerable.Range(0, 3).Select(_ => m.Select(x => x + Next() * 40 - 20).ToArray())], [1, 0, 1], Int(2)) : null,
            Flags = flags, Log = Some(Wire.Logs, full), Scanned = Some(Scans.All, full), Heard = Some(Lines.Ids, full), Crew = crew,
            PlayTime = Int(100000), Fuel = Next(), Receiver = Bit(),
        };
    }

    private JsonObject Recs(int n)
    {
        double Number() => JsJson.Precise(Next() * 1e3, 11);
        var recs = new JsonObject();
        for (var i = 0; i < n; i++) recs["schluessel_" + i] = new JsonArray(Int(4), Number(), Number(), Number());
        return recs;
    }

    private static JsonArray Texts(IEnumerable<string> texts) => [.. texts.Select(t => (JsonNode)t)];

    /// <summary>Whole packet of a host who also flies.</summary>
    public JsonObject Packet()
    {
        var i = Int(11);
        var ship = Ship();
        var hello = new JsonArray(CrewTables.Proto, Check.ContentHash, Pick(["de", "en"]), "Lea", Int(5) - 1, Int(32), "Ab3dEf6hIj9k");
        if (Bit()) hello.Add("Zz3dEf6hIj9k");
        var claims = new JsonArray(Int(99), new JsonObject { ["a"] = 1, ["holen"] = new JsonArray(1, 2.5, -3) }, new JsonObject { ["skip"] = 4, ["course"] = new JsonArray(3, 1) });
        var more = Int(3);
        if (more > 0) claims.Add(more == 1 ? Recs(2) : new JsonObject());
        if (more == 2) claims.Add(Wire.EncodeMore([Scans.All[3]], [Wire.Logs[0], Wire.Logs[^1]]));
        var stage = new JsonArray(Int(200), i, Int(MissionList.All[i].Stages.Length), 0, 2461000.5, 7, Recs(4));
        var p = new JsonObject
        {
            ["h"] = hello, ["p"] = Wire.EncodeFigure(Figure()), ["m"] = claims, ["e"] = new JsonArray(new JsonArray(4, 0, 1.5, 2), new JsonArray(5, 3)),
            ["a"] = new JsonArray(7, 1234.5), ["u"] = Wire.EncodeShip(ship with { Seat = 5 }),
            ["o"] = Texts(Enumerable.Range(0, Int(3)).Select(_ => Wire.EncodeMachine(Machine()))),
            ["r"] = new JsonArray(Int(50), new JsonArray("p1", "p2", 0, "p4"), Int(5) - 1, 5, Int(8) | (1 << 3) | (2 << 6) | (4 << 12),
                new JsonArray("Ab3dEf6hIj9k", "Bb3dEf6hIj9k", 0, 0), Texts(Bit() ? ["Cb3dEf6hIj9k"] : [])),
            ["s"] = stage, ["l"] = new JsonArray(3, Int(Lines.Ids.Count), 12.5, 1), ["i"] = Wire.EncodePieces(Pieces()), ["z"] = Wire.EncodeCard(Card()),
            ["T"] = new JsonArray(0, new JsonArray(7, 1300.25), 0, 0),
        };
        if (Bit()) p["w"] = Wire.EncodeFight(Bit() ? Storm() : null, Ice());
        if (Bit())
        {
            stage[3] = 4;
            stage.Add(99.5);
            if (Bit()) stage.Add(Recs(3));
        }
        if (Bit())
        {
            var from = Pick(Refs);
            var pos = Spot(from);
            var q = ship.Quat;
            p["c"] = new JsonArray(2, Pick([.. Refs.Where(x => x != from)]), 0, 100.5, 22, 2461000.25, 0.5, pos.X, pos.Y, pos.Z, q.X, q.Y, q.Z, q.W, from);
        }
        return p;
    }

    // ---------- Damage ----------

    /// <summary>JUNK of both generators.</summary>
    public JsonNode? Junk() => Int(24) switch
    {
        0 => null, 1 => true, 2 => -1, 3 => 0, 4 => 1, 5 => 1e308, 6 => -1e308, 7 => 0.5, 8 => double.NaN, 9 => 9007199254740992.0, 10 => "", 11 => "x", 12 => "__proto__",
        13 => "constructor", 14 => "\u202e", 15 => new string('A', 5000), 16 => "AAAA", 17 => new JsonArray(), 18 => new JsonObject(), 19 => new JsonArray(new JsonArray()),
        20 => JsonNode.Parse("[[[[[[]]]]]]"), 21 => new JsonArray(1, 2, 3, 4, 5, 6, 7, 8, 9), 22 => new JsonObject { ["a"] = 1 },
        _ => new JsonArray([.. Enumerable.Repeat(0, 3000).Select(x => (JsonNode)x)]),
    };

    /// <summary>The first generator: parts "h p m e …" full of junk.</summary>
    public JsonNode? JunkPacket()
    {
        if (Bit()) return Junk();
        var o = new JsonObject();
        foreach (var k in "h p m e a u c o r s l w i z T".Split(' ')) if (Bit()) o[k] = Junk();
        return o;
    }

    /// <summary>
    /// Damages one to three places of a real packet: a value, a byte in a binary part, a field gone, a field more (spoil in
    /// tests/crewsim.mjs, which also does what the generator in crewunit.mjs does).
    /// </summary>
    public JsonNode Spoil(JsonNode real)
    {
        var o = real.DeepClone();
        for (var n = 1 + Int(3); n > 0; n--)
        {
            var at = o;
            for (var depth = 0; depth < 5; depth++)
            {
                var count = at is JsonArray list ? list.Count : ((JsonObject)at).Count;
                if (count == 0) break;
                var index = Int(count);
                var name = at is JsonObject fields ? fields.GetAt(index).Key : "";
                var v = at is JsonArray ? at[index] : at[name];
                if (v is JsonArray or JsonObject && Next() < 0.7)
                {
                    at = v;
                    continue;
                }
                void Set(JsonNode? value)
                {
                    if (at is JsonArray a) a[index] = value;
                    else at[name] = value;
                }
                var q = Next();
                if (JsJson.Text(v) is { } text && q < 0.45)
                {
                    var i = Int(text.Length);
                    Set(text[..i] + Pick("AZaz09+/=!".ToCharArray()) + text[Math.Min(text.Length, i + (Next() < 0.8 ? 1 : 0))..]);
                }
                else if (JsJson.Number(v) is { } x && q < 0.45) Set(Pick([x + 1, -x, x * 1e6, x + 0.5, 1e9, -1]));
                else if (q < 0.55)
                {
                    if (at is JsonArray a) a.RemoveAt(index);
                    else ((JsonObject)at).Remove(name);
                }
                else if (q < 0.65 && at is JsonObject) at[Pick(["__proto__", "constructor", "toString", "x"])] = Junk();
                else if (q < 0.7 && at is JsonArray more) more.Add(Junk());
                else Set(Junk());
                break;
            }
        }
        return o;
    }
}
