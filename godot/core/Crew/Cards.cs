using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.Story.Missions;

namespace Echolot.Core.Crew;

/// <summary>
/// Port of the first half of src/crew/card.ts: the state card (CREW.md 3.6), everything a late player or a new host has to know about
/// the save game. The second half is <see cref="CoopSaves"/>.
/// </summary>
public static class Cards
{
    /// <summary>Johanna's letter: if Mika keeps it, the others learn nothing about it from the log either.</summary>
    public const string Letter = "pers_johanna_brief";
    /// <summary>The line in which the letter is read out: shared together with it.</summary>
    private const string LetterLine = "m8_05";
    private const string IdLetters = "abcdefghijklmnopqrstuvwxyz234567";
    /// <summary>The card rounds to 1e-7 degrees: closer than this is the same place.</summary>
    private const double Same = 1.2e-7;

    /// <summary>Kinds of posts by their number in the card.</summary>
    private static readonly string[] Kinds = ["antenne", "posten", "mast"];
    private static readonly HashSet<string> KnownLogs = [.. Wire.Logs], KnownScans = [.. Scans.All], KnownLines = [.. Lines.Ids];

    /// <summary>Things of the story always lie on the same body.</summary>
    private static string PropBody(string prop) => prop switch { "quelle" => "titan", "antenne" => "moon", _ => "mercury" };

    public static CrewSave NewBook() => new();

    public static string NewId()
    {
        Span<byte> random = stackalloc byte[8];
        RandomNumberGenerator.Fill(random);
        Span<char> id = stackalloc char[8];
        for (var i = 0; i < id.Length; i++) id[i] = IdLetters[random[i] & 31];
        return new string(id);
    }

    private static double? Within(JsonNode? node, double max) => JsJson.Number(node) is { } x && Math.Abs(x) <= max ? x : null;

    private static double Or(this JsonNode? node, double fallback) => JsJson.Number(node) ?? fallback;

    // ---------- Save game to card ----------

    /// <summary>State of this game as a card.</summary>
    public static Card Read(GameCore g, string id = "ohne0000", CrewSave? book = null)
    {
        book ??= NewBook();
        var story = g.Get<StorySystem>("story");
        var flags = story?.Flags ?? [];
        var card = new Card
        {
            Id = id,
            Storm = ReadStorm(flags["storm"] as JsonObject),
            Log = [.. (g.Get<Logbook>("log")?.List ?? []).Where(i => KnownLogs.Contains(i) && (i != Letter || book.Shared.Contains(LetterLine)))],
            Scanned = g.Get<Scan>("scan") is { } scan ? [.. scan.Done.Where(KnownScans.Contains)] : [],
            Heard = story is null ? [] : [.. story.Radio.Heard.Where(KnownLines.Contains)],
            Crew = new CrewSave { Names = new(book.Names), Hands = new(book.Hands), Shared = [.. book.Shared.Where(Wire.Letters.Contains)] },
            PlayTime = story?.PlayTime ?? 0,
            Fuel = g.Ship.Fuel,
            Receiver = g.Get<Receiver>("receiver")?.On == true,
        };
        foreach (var k in Wire.Posts)
        {
            if (flags["posts"]?[k] is not JsonObject p) continue;
            var post = new CardPost(Math.Max(0, Array.IndexOf(Kinds, JsJson.Text(p["k"]) ?? "posten")));
            if (Within(p["lat"], 90) is { } lat && Within(p["lon"], 180.000001) is { } lon)
            {
                post = post with { Lat = lat, Lon = lon, H = p["h"].Or(0), Y = Within(p["y"], 1e4) };
            }
            card.Posts[k] = post;
        }
        foreach (var k in CrewTables.Machines)
        {
            if (flags["machines"]?[k] is not JsonObject m || Within(m["lat"], 90) is not { } lat || Within(m["lon"], 180.000001) is not { } lon) continue;
            card.Machines[k] = new CardMachine(lat, lon, m["heading"].Or(0), (int)MathX.Clamp(m["hits"].Or(0), 0, 255), Wire.Truthy(m["off"]), HasBattery(m));
        }
        foreach (var k in Wire.Props)
        {
            if (flags["props"]?[k] is not JsonObject p || Within(p["lat"], 90) is not { } lat || Within(p["lon"], 180.000001) is not { } lon) continue;
            card.Props[k] = new CardProp(lat, lon, p["h"].Or(0), Wire.Truthy(p["wire"]));
        }
        foreach (var k in Wire.Flags) if (Wire.Truthy(flags[k])) card.Flags[k] = 1.0;
        if (JsJson.Text(flags["branch"]) is { } branch && Wire.Branches.Contains(branch)) card.Flags["branch"] = branch;
        foreach (var (k, max) in Wire.Counts) if (JsJson.Number(flags[k]) is { } x) card.Flags[k] = Math.Max(0, Math.Min(max, MathX.Round(x)));
        return card;
    }

    /// <summary>Old save games say nothing: then it is still in.</summary>
    private static bool HasBattery(JsonObject machine) => machine["battery"] is not JsonValue v || !v.TryGetValue(out bool on) || on;

    private static StormSave? ReadStorm(JsonObject? s)
    {
        if (s is null || JsJson.Text(s["p"]) is not { } post || !Wire.Posts.Contains(post)) return null;
        if (s["m"].Numbers(3) is not { } mast || s["a"] is not JsonArray { Count: 3 } a || s["s"] is not JsonArray { Count: 3 } holds) return null;
        var anchors = new double[3][];
        for (var i = 0; i < 3; i++)
        {
            if (a[i].Numbers(3) is not { } anchor) return null;
            anchors[i] = anchor;
        }
        return new StormSave(post, mast, anchors, [.. holds.Select(x => Wire.Truthy(x) ? 1 : 0)], Wire.Truthy(s["o"]) ? 1 : 0);
    }

    // ---------- Card to save game ----------

    /// <summary>
    /// Parts of the card in the flags of the save game. Whatever is the same up to the rounding of the card stays the same object, so
    /// that nothing that stands is built anew. What is further away two have put up at the same time, and the host is right.
    /// </summary>
    private static void Write(Card card, JsonObject flags)
    {
        Fill(flags, "posts", card.Posts.Keys, (id, old) =>
        {
            var p = card.Posts[id];
            var kind = Kinds[Math.Min(p.K, Kinds.Length - 1)];
            // Found here already, not looked for yet at the host: stays.
            if (old is not null && (JsJson.Text(old["k"]) ?? "posten") == kind && (p.Lat is null || Near(old, p.Lat.Value, p.Lon ?? 999))) return old;
            var o = new JsonObject { ["body"] = id, ["k"] = kind };
            if (p.Lat is { } lat)
            {
                o["lat"] = lat;
                o["lon"] = p.Lon;
                o["h"] = p.H;
                if (p.Y is { } y) o["y"] = y;
            }
            return o;
        });
        Fill(flags, "machines", card.Machines.Keys, (id, old) =>
        {
            var m = card.Machines[id];
            var struck = JsJson.Number(old?["struck"]) ?? 0;
            var home = (old?["home"] as JsonArray)?.DeepClone() ?? new JsonArray(m.Lat, m.Lon);
            // Changed in place: it may know more than the card.
            var o = old ?? [];
            o["body"] = Check.MachineBody[id];
            o["lat"] = m.Lat;
            o["lon"] = m.Lon;
            o["heading"] = m.Heading;
            o["hits"] = (double)m.Hits;
            o["struck"] = struck;
            o["off"] = m.Off;
            o["battery"] = m.Battery;
            o["home"] = home;
            return o;
        });
        Fill(flags, "props", card.Props.Keys, (id, old) =>
        {
            var p = card.Props[id];
            if (old is not null && Near(old, p.Lat, p.Lon)) return old;
            var o = new JsonObject { ["n"] = id, ["body"] = PropBody(id), ["lat"] = p.Lat, ["lon"] = p.Lon, ["h"] = p.H };
            if (p.Wire) o["wire"] = PropBody(id);
            return o;
        });
        if (card.Storm is null) flags.Remove("storm");
        else if (!SameStorm(card.Storm, ReadStorm(flags["storm"] as JsonObject))) flags["storm"] = StormNode(card.Storm);
        foreach (var k in Wire.Flags) Put(flags, k, card.Flags[k] is null ? null : k.StartsWith("done_", StringComparison.Ordinal) ? true : JsJson.Number(card.Flags[k]) ?? 1);
        Put(flags, "branch", JsJson.Text(card.Flags["branch"]));
        foreach (var (k, _) in Wire.Counts)
        {
            var x = JsJson.Number(card.Flags[k]);
            // How often one has jumped the ring already: everybody their own.
            if (k == "ring_ok" && (x is null || JsJson.Number(flags[k]) >= x)) continue;
            Put(flags, k, x);
        }
    }

    private static void Put(JsonObject flags, string name, JsonNode? value)
    {
        if (value is null) flags.Remove(name);
        else flags[name] = value;
    }

    /// <summary>Exactly these things exist. make gets the known object and may return it.</summary>
    private static void Fill(JsonObject flags, string name, IReadOnlyCollection<string> ids, Func<string, JsonObject?, JsonObject> make)
    {
        if (flags[name] is not JsonObject all)
        {
            if (ids.Count == 0) return;
            flags[name] = all = [];
        }
        // Posts and Carry clear away what is no longer in the save game.
        foreach (var gone in all.Select(e => e.Key).Where(id => !ids.Contains(id)).ToList()) all.Remove(gone);
        foreach (var id in ids)
        {
            var old = all[id] as JsonObject;
            var now = make(id, old);
            if (!ReferenceEquals(now, old)) all[id] = now;
        }
    }

    private static bool Near(JsonObject o, double lat, double lon) => Math.Abs(o["lat"].Or(999) - lat) < Same && Math.Abs(o["lon"].Or(999) - lon) < Same;

    private static bool SameStorm(StormSave a, StormSave? b) =>
        b is not null && a.P == b.P && a.O == b.O && a.S.SequenceEqual(b.S) && a.M.Zip(b.M).All(m => Math.Abs(m.First - m.Second) < 0.01);

    private static JsonObject StormNode(StormSave s) => new()
    {
        ["p"] = s.P, ["m"] = Numbers(s.M), ["a"] = new JsonArray([.. s.A.Select(Numbers)]), ["s"] = Numbers(s.S.Select(x => (double)x)), ["o"] = (double)s.O,
    };

    private static JsonArray Numbers(IEnumerable<double> values) => [.. values.Select(x => (JsonNode)x)];

    /// <summary>
    /// Takes over the card of the host. Switches count exactly so; entries are only added (what somebody has measured alone stays
    /// theirs). Only known fields; unknown switches stay untouched.
    /// </summary>
    public static void Apply(GameCore g, Card card, CrewSave? book = null)
    {
        if (g.Get<StorySystem>("story") is not { } story) return;
        Write(card, story.Flags);
        if (g.Get<IMachines>("machines") is { } machines && story.Flags["machines"] is JsonObject saved)
        {
            Schuerfer.Restore(g, [.. saved.Select(m => m.Key).Where(id => machines.Get(id) is null)]);
        }
        // Quietly: added later, nothing new.
        if (g.Get<Logbook>("log") is { } log && card.Log.Any(i => !log.Has(i))) log.Restore([.. log.List, .. card.Log.Where(i => !log.Has(i))]);
        if (g.Get<Scan>("scan") is { } scan) foreach (var i in card.Scanned) scan.Done.Add(i);
        foreach (var i in card.Heard) story.Radio.Heard.Add(i);
        story.PlayTime = Math.Max(story.PlayTime, card.PlayTime);
        if (book is not null) TakeBook(book, card.Crew);
    }

    /// <summary>Names, the decision and letters of the host count; who I am does not stand in the card.</summary>
    public static void TakeBook(CrewSave mine, CrewSave other)
    {
        foreach (var w in CrewTables.Everybody)
        {
            if (other.Names.TryGetValue(w, out var name) && name.Length > 0) mine.Names[w] = name;
            if (other.Hands.TryGetValue(w, out var hand) && hand.Length > 0) mine.Hands[w] = hand;
        }
        foreach (var letter in other.Shared) if (!mine.Shared.Contains(letter)) mine.Shared.Add(letter);
    }

    /// <summary>Save game made of what host and pilot send right now: how somebody gets in who was not there from the beginning.</summary>
    public static SaveFile SaveOf(Card card, StagePacket stage, ShipPacket ship)
    {
        var done = stage.I == Check.Free;
        var mission = done ? null : MissionList.All[stage.I];
        var flags = new JsonObject();
        Write(card, flags);
        return new SaveFile
        {
            Step = mission?.Id ?? "free", Stage = mission is not null && stage.J < mission.Stages.Length ? mission.Stages[stage.J].Id : null, Title = mission?.Title ?? "",
            Done = done, Flags = flags, Log = [.. card.Log], Scanned = [.. card.Scanned], Heard = [.. card.Heard], Jd = stage.Jd,
            PlayTime = card.PlayTime, Receiver = card.Receiver,
            Ship = new SavedShip(ship.Ref, ship.Pos, ship.Quat, ship.Fuel, ship.Gear, ship.Landed, ship.Lights),
        };
    }
}
