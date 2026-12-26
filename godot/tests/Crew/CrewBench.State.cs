using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World;

namespace Echolot.Tests.Crew;

/// <summary>Port of state in tests/crewsim.ts: everything that has to be the same for all after a stage.</summary>
internal sealed class CrewState
{
    private static readonly Regex Bark = new("^bark_");

    public CrewState(CrewClient c)
    {
        var (g, story) = (c.G, c.Story);
        At = $"{story.Step}/{story.Stage?.Id}";
        Run = c.Crew.At.No;
        foreach (var (key, value) in story.Flags)
        {
            // ring_ok counts how often one has jumped over the ring oneself: belongs to each alone.
            if (key is "posts" or "props" or "machines" or "storm" or "ring_ok" || Bark.IsMatch(key)) continue;
            Flags[key] = JsJson.Write(value);
        }
        foreach (var (key, p) in Table(story.Flags, "posts"))
        {
            if (p["lat"] is not null) Places["post " + key] = Place(p);
            Kinds["post " + key] = JsJson.Write(p["k"]);
        }
        foreach (var (key, p) in Table(story.Flags, "props"))
        {
            Places["prop " + key] = Place(p);
            Kinds["prop " + key] = $"{JsJson.Write(p["n"])} {JsJson.Write(p["wire"])}";
        }
        foreach (var (key, m) in Table(story.Flags, "machines"))
        {
            var off = Truth(m["off"]);
            Kinds["machine " + key] = $"hits {JsJson.Write(m["hits"])} off {off} battery {m["battery"] is null || Truth(m["battery"])}";
        }
        Log = [.. g.Get<Core.Story.Logbook>("log")!.List];
        Scanned = [.. c.Bench.Scan.Done];
        Heard = [.. story.Radio.Heard.Select(Watch.BaseOf).Where(id => !Watch.Private.Contains(id) && !Bark.IsMatch(id))];
        Jd = g.World.Jd;
        Ref = g.World.Ref.Id;
        Landed = g.Ship.Landed;
        Ship = g.Ship.Pos;
        Mode = g.Mode;
    }

    public string At { get; }
    public int Run { get; }
    public SortedDictionary<string, string> Flags { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, DVec3> Places { get; } = [];
    public Dictionary<string, string> Kinds { get; } = [];
    /// <summary>These three only grow, so the union counts.</summary>
    public HashSet<string> Log { get; }
    public HashSet<string> Scanned { get; }
    public HashSet<string> Heard { get; }
    public double Jd { get; }
    public string Ref { get; }
    public bool Landed { get; }
    public DVec3 Ship { get; }
    public string Mode { get; }

    private static IEnumerable<(string Key, JsonObject Value)> Table(JsonObject flags, string name)
    {
        foreach (var (key, value) in flags[name] as JsonObject ?? []) if (value is JsonObject o) yield return (key, o);
    }

    private static bool Truth(JsonNode? node) => node is JsonValue v && (v.TryGetValue<bool>(out var b) ? b : !v.TryGetValue<double>(out var x) || x != 0);

    private static DVec3 Place(JsonObject p) =>
        MathX.LatLonToDir(p["lat"].Number() ?? 0, p["lon"].Number() ?? 0) * Bodies.Get(p["body"].Text()!).R;
}

/// <summary>
/// Port of useful in tests/crewsim.ts, the meter for idle time (13.4): with what could this player make themselves useful right now?
/// Counts possibilities, not whether they are taken. Giving power, walking around, phrases and the map do not count.
/// </summary>
internal static class Useful
{
    private static readonly HashSet<string> Steer = ["travel", "land", "liftoff", "align", "thrust", "alt", "fly", "quiet"];
    private static readonly HashSet<string> Hands = ["exit", "enter", "walk", "use", "scan", "aim", "dive", "lampOff", "lookDown", "receiver", "choice", "key", "tap"];
    private static readonly HashSet<string> Always = ["ship_exit", "ship_hatch", "post_take"];

    /// <summary>Null = with nothing. Never asks ICrew.Rec, for that ends catching up.</summary>
    public static string? Of(CrewClient c, Watch w)
    {
        var (g, crew) = (c.G, c.Crew);
        var goal = c.Story.ActiveGoal;
        var me = crew.My;
        var outside = me.Body is not null;
        var head = !outside && !crew.Pilot && g.Mode is "flight" or "cruise";
        if (Hands.Contains(goal.Kind) && !(goal.Kind == "enter" && !outside)) return "goal " + goal.Kind;
        if (Steer.Contains(goal.Kind) && crew.Pilot && !outside && g.Mode == "flight") return "steer " + goal.Kind;
        if (goal.Kind == "land" && head && g.Mode == "flight") return "mark a landing place";
        if (w.Tasks.Any(t => !t.Done)) return "task";
        if (w.Role is not null) return "role";
        if (g.Get<Interact>("interact")?.Current is { } thing && !Always.Contains(thing.Id)) return "use " + thing.Id;
        if (crew.Repair.Busy) return "repair";
        if (!outside && Find(c) is { } find && (head ? crew.Heads.Seer(find) is not null : Unseen(crew))) return "find";
        if (head && g.Get<Receiver>("receiver")?.Extra?.Pos() is not null) return "listen";
        if (w.Offer is not null) return "offer " + w.Offer;
        if (g.Get<IceFight>("ice")?.State == "läuft") return "ice";
        if (outside && g.Get<Machines>("machines")?.Active is { Awake: true, Placed: true } m && m.Pos.DistanceTo(me.Body!.Pos) < 130) return "machine";
        if (!outside && !head && !(crew.Pilot && g.Mode == "flight")) return null;
        foreach (var p in c.Bench.Scan.Points)
        {
            if (p.Beam is not null || c.Bench.Scan.Has(p.Id) || p.Enabled?.Invoke() == false) continue;
            if (p.Pos() is not { } q || q.DistanceTo(g.View.Pos) > p.Range()) continue;
            // No head sees it, the way the ship lies now.
            if (head && (crew.Heads.Locked || crew.Heads.Seer(q) is null || Behind(g, q))) continue;
            return "measure " + p.Id;
        }
        return null;
    }

    /// <summary>Where the find is that is open now: the receiver hears it as well.</summary>
    private static DVec3? Find(CrewClient c) => c.Crew.Finds.Current is null ? null : c.G.Get<Receiver>("receiver")?.Extra?.Pos();

    /// <summary>The pilot turns the ship: somebody at a head cannot see what they are looking for.</summary>
    private static bool Unseen(ICrew crew)
    {
        foreach (var x in ((Heads)crew.Heads).Sights())
        {
            if (x.Pos is not { } p) continue;
            foreach (var m in crew.Members) if (m.Slot == x.Slot && CrewTables.HeadOf(m.Station) is { } head && !crew.Heads.Sees(p, head)) return true;
        }
        return false;
    }

    /// <summary>The body one is at stands in front of it.</summary>
    private static bool Behind(GameCore g, in DVec3 q)
    {
        var o = g.View.Pos;
        var l = q.DistanceTo(o);
        if (q.LengthSq <= 1 || l <= 5e4) return false;
        var d = (q - o) / l;
        var t = -o.Dot(d);
        return t > 0 && t < l && o.AddScaled(d, t).Length < g.World.Ref.R - 3000;
    }
}
