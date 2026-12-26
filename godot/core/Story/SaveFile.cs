using System.Text.Json;
using System.Text.Json.Nodes;
using Echolot.Core.Crew;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Story;

/// <summary>Reads values from JSON that may be missing or of the wrong kind.</summary>
internal static class JsonRead
{
    public static double? Number(this JsonNode? node)
    {
        if (node is not JsonValue v || v.GetValueKind() != JsonValueKind.Number) return null;
        // A value that was set as an int in this session cannot be read as a double; once saved and loaded it can.
        if (v.TryGetValue(out int i)) return i;
        return v.TryGetValue(out double d) && double.IsFinite(d) ? d : null;
    }

    public static string? Text(this JsonNode? node) => node is JsonValue v && v.TryGetValue(out string? s) ? s : null;

    public static bool Flag(this JsonNode? node) => node is JsonValue v && v.TryGetValue(out bool b) && b;

    public static double[]? Numbers(this JsonNode? node, int count)
    {
        if (node is not JsonArray a || a.Count != count) return null;
        var values = new double[count];
        for (var i = 0; i < count; i++)
        {
            if (a[i].Number() is not { } d) return null;
            values[i] = d;
        }
        return values;
    }

    public static IReadOnlyList<string> Texts(this JsonNode? node) => node is JsonArray a ? [.. a.Select(Text).OfType<string>()] : [];
}

/// <summary>State of the ship in a save game.</summary>
public readonly record struct SavedShip(string Ref, DVec3 Pos, DQuat Quat, double Fuel, double Gear, bool Landed, bool Lights);

/// <summary>Port of the interface Save in src/story/story.ts. The file has the same form as in the browser version.</summary>
public sealed record SaveFile
{
    public required string Step { get; init; }
    public string? Stage { get; init; }
    public string Title { get; init; } = "";
    public string Date { get; init; } = "";
    public bool Done { get; init; }
    public required JsonObject Flags { get; init; }
    public IReadOnlyCollection<string> Log { get; init; } = [];
    public IReadOnlyCollection<string> Scanned { get; init; } = [];
    public IReadOnlyCollection<string> Heard { get; init; } = [];
    public double Jd { get; init; } = WorldModel.JdStart;
    public double PlayTime { get; init; }
    public bool Receiver { get; init; }
    /// <summary>Null if the file does not say anything usable: the progress still counts.</summary>
    public SavedShip? Ship { get; init; }
    /// <summary>Only in the save game of a crew (<see cref="CoopFile"/>).</summary>
    public CrewSave? Crew { get; init; }

    public bool Store(IStorage storage) => SaveGame.Store(storage, ToJson());

    /// <summary>Null if there is no save game, or none that can be read. Broken fields get their default.</summary>
    public static SaveFile? Load(IStorage storage)
    {
        try
        {
            return SaveGame.Load(storage) is { } o ? Parse(o) : null;
        }
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException)
        {
            // For example the same field twice.
            return null;
        }
    }

    /// <summary>Null: not a save game. The object stays as it is. Throws what JsonObject throws if a field stands there twice.</summary>
    internal static SaveFile? Parse(JsonObject o) => o["v"].Number() == 1 && o["step"].Text() is { } step ? Read(o, step) : null;

    private static SaveFile Read(JsonObject o, string step) => new()
    {
        Step = step,
        Stage = o["stage"].Text(),
        Title = o["title"].Text() ?? "",
        Date = o["date"].Text() ?? "",
        Done = o["done"].Flag(),
        Flags = o["flags"] is JsonObject flags ? (JsonObject)flags.DeepClone() : [],
        Log = o["log"].Texts(),
        Scanned = o["scanned"].Texts(),
        Heard = o["heard"].Texts(),
        // Thousands of years away the orbits mean nothing.
        Jd = o["jd"].Number() is { } jd and > 2.4e6 and < 2.6e6 ? jd : WorldModel.JdStart,
        PlayTime = Math.Max(0, o["playTime"].Number() ?? 0),
        Receiver = o["receiver"].Flag(),
        Ship = o["ship"] is JsonObject ship ? ReadShip(ship) : null,
        Crew = o["crew"] is JsonObject crew ? ReadCrew(crew) : null,
    };

    /// <summary>Only what is allowed: the names of the others came over the network once.</summary>
    private static CrewSave ReadCrew(JsonObject o)
    {
        var crew = new CrewSave { Who = CrewTables.WhoOf(o["who"].Text()) };
        foreach (var who in CrewTables.Everybody)
        {
            var id = who.Id();
            if (Check.CleanName((o["names"] as JsonObject)?[id].Text()) is { } name) crew.Names[who] = name;
            if ((o["hands"] as JsonObject)?[id].Text() is { } hand && Wire.Branches.Contains(hand)) crew.Hands[who] = hand;
        }
        var shared = o["shared"].Texts();
        crew.Shared.AddRange(Wire.Letters.Where(shared.Contains));
        return crew;
    }

    private static SavedShip? ReadShip(JsonObject o)
    {
        if (o["ref"].Text() is not { } body || Bodies.Find(body) is null) return null;
        if (o["pos"].Numbers(3) is not { } p || o["quat"].Numbers(4) is not { } q) return null;
        var pos = new DVec3(p[0], p[1], p[2]);
        var quat = new DQuat(q[0], q[1], q[2], q[3]);
        if (pos.Length < 1 || Math.Abs(quat.Length - 1) > 0.01) return null;
        return new SavedShip(body, pos, quat, Math.Clamp(o["fuel"].Number() ?? 1, 0, 1), o["gear"].Number() ?? 0, o["landed"].Flag(), o["lights"].Flag());
    }

    internal JsonObject ToJson()
    {
        var o = new JsonObject { ["v"] = 1, ["step"] = Step };
        if (Stage is not null) o["stage"] = Stage;
        o["title"] = Title;
        o["date"] = Date;
        o["done"] = Done;
        o["flags"] = Flags.DeepClone();
        o["log"] = List(Log);
        o["scanned"] = List(Scanned);
        o["heard"] = List(Heard);
        o["jd"] = Jd;
        o["playTime"] = PlayTime;
        o["receiver"] = Receiver;
        if (Ship is { } s)
        {
            o["ship"] = new JsonObject
            {
                ["ref"] = s.Ref,
                ["pos"] = new JsonArray(s.Pos.X, s.Pos.Y, s.Pos.Z),
                ["quat"] = new JsonArray(s.Quat.X, s.Quat.Y, s.Quat.Z, s.Quat.W),
                ["fuel"] = s.Fuel, ["gear"] = s.Gear, ["landed"] = s.Landed, ["lights"] = s.Lights,
            };
        }
        if (Crew is { } c)
        {
            o["crew"] = new JsonObject
            {
                ["who"] = c.Who is { } who ? who.Id() : null, ["names"] = ByPerson(c.Names), ["hands"] = ByPerson(c.Hands), ["shared"] = List(c.Shared),
            };
        }
        return o;
    }

    private static JsonObject ByPerson(Dictionary<Who, string> texts)
    {
        var o = new JsonObject();
        foreach (var (who, text) in texts) o[who.Id()] = text;
        return o;
    }

    private static JsonArray List(IReadOnlyCollection<string> ids) => [.. ids.Select(id => (JsonNode?)JsonValue.Create(id))];
}
