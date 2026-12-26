using System.Text.RegularExpressions;
using Echolot.Core.Crew;
using Echolot.Core.Story;
using Echolot.Core.World;

namespace Echolot.Core.Ui;

/// <summary>Order of the tabs: places, life, radio, knowledge.</summary>
public enum LogTab { Places, Life, Radio, Knowledge }

/// <summary>A fact of an entry: "Durchmesser: 12 km" is split at the colon, everything else has no label.</summary>
public readonly record struct LogFact(string? Label, string Value);

/// <summary>Page of an entry. Body: whose small picture belongs to it, or null.</summary>
public sealed record LogEntryPage(string Title, string Where, IReadOnlyList<string> Paragraphs, IReadOnlyList<LogFact> Facts, string Source, string? Body);

/// <summary>Page with the messages of a chapter.</summary>
public sealed record LogTalkPage(string Title, IReadOnlyList<Line> Lines);

/// <summary>Page of the crew's finds: each with the one who made it. Who is null as long as nobody knows.</summary>
public sealed record LogFindsPage(string Title, string Count, IReadOnlyList<(string Text, string? Who)> Finds);

/// <summary>An entry of the list on the left. One of the pages is set.</summary>
public sealed record LogItem(string Id, string Label, string? Small, LogEntryPage? Entry, LogTalkPage? Talk, LogFindsPage? Finds = null);

/// <summary>Port of the contents of src/ui/logbook.ts: which entries stand where, and what is on their pages.</summary>
/// <param name="crew">Flying together: everybody finds the lines as they have heard them, and what the crew has found on the way.</param>
public sealed partial class LogPages(Logbook log, Func<string, bool> heard, bool free, ICrew? crew = null)
{
    public static readonly IReadOnlyList<LogTab> Tabs = [LogTab.Places, LogTab.Life, LogTab.Radio, LogTab.Knowledge];

    /// <summary>The tab that was open last; the next logbook begins there.</summary>
    public static LogTab LastTab { get; set; } = LogTab.Places;

    private static readonly Dictionary<string, LText> Chapters = new()
    {
        ["m0"] = new("Erdorbit", "Earth orbit"), ["m1"] = new("Mond", "Moon"), ["m2"] = new("Venus", "Venus"), ["m3"] = new("Mars", "Mars"), ["m4"] = new("Jupiter", "Jupiter"),
        ["m5"] = new("Europa", "Europa"), ["m6"] = new("Enceladus", "Enceladus"), ["m7"] = new("Titan", "Titan"), ["m8"] = new("Uranus", "Uranus"), ["m9"] = new("Triton", "Triton"),
        ["m10"] = new("Heimflug", "Flight home"),
    };

    [GeneratedRegex("leb|life|kreat|bio")]
    private static partial Regex LifeKind();

    [GeneratedRegex("funk|radio|spruch|stimm|voice")]
    private static partial Regex RadioKind();

    [GeneratedRegex("tech|wissen|person|schiff|gerät")]
    private static partial Regex KnowledgeKind();

    [GeneratedRegex("^([^:]{2,34}): (.+)$")]
    private static partial Regex Labelled();

    [GeneratedRegex(@"\n+")]
    private static partial Regex NewLines();

    public static string TabName(LogTab tab) => tab switch
    {
        LogTab.Places => Loc.L("Orte", "Places"),
        LogTab.Life => Loc.L("Leben", "Life"),
        LogTab.Radio => Loc.L("Funk", "Radio"),
        _ => Loc.L("Wissen", "Knowledge"),
    };

    public static LogTab TabOf(string kind)
    {
        kind = kind.ToLowerInvariant();
        if (LifeKind().IsMatch(kind)) return LogTab.Life;
        if (RadioKind().IsMatch(kind)) return LogTab.Radio;
        return KnowledgeKind().IsMatch(kind) ? LogTab.Knowledge : LogTab.Places;
    }

    public static string Speaker(string who) => who switch { "falk" => "Ines Falk", "lot" => "LOT", "johanna" => "Johanna Arndt", _ => who };

    /// <summary>What stands on a tab, in the order of the log.</summary>
    public List<LogItem> Items(LogTab tab)
    {
        var items = new List<LogItem>();
        if (tab == LogTab.Radio) AddRadio(items);
        if (tab == LogTab.Knowledge && crew is not null) AddFinds(items, crew);
        foreach (var e in log.Entries)
        {
            if (TabOf(e.Kind) != tab || !log.Has(e.Id)) continue;
            var where = PlaceName(e);
            items.Add(new LogItem(e.Id, e.Title, where == e.Title ? null : where, Page(e), null));
        }
        return items;
    }

    /// <summary>Finds on the way, with whoever has made them.</summary>
    private static void AddFinds(List<LogItem> items, ICrew crew)
    {
        var found = Finds.All.Where(f => crew.Finds.Found.Contains(f.Id)).ToList();
        if (found.Count == 0) return;
        var page = new LogFindsPage(Loc.L("Funde unterwegs", "Finds along the way"), Loc.L($"{found.Count} von {Finds.All.Count}", $"{found.Count} of {Finds.All.Count}"),
            [.. found.Select(f => ((string)f.Text, crew.Ui.WhoDid(f.Id.Id()) is { Length: > 0 } who ? Loc.L($"gefunden von {who}", $"found by {who}") : null))]);
        items.Add(new LogItem("funde", Loc.L("Funde", "Finds"), $"{found.Count} / {Finds.All.Count}", null, null, page));
    }

    /// <summary>With a crew every line as this player hears it, then those that exist only there.</summary>
    private IEnumerable<Line> Spoken() => crew is null ? Lines.All : Lines.All.Select(l => crew.Radio.Pick(l.Id) ?? l).Concat(Lines.OfCrew.Where(l => l.For is null));

    private void AddRadio(List<LogItem> items)
    {
        var chapters = new List<(string Id, List<Line> Lines)>();
        foreach (var line in Spoken())
        {
            var id = line.Id[..Math.Max(0, line.Id.IndexOf('_'))];
            if (!(heard(line.Id) || (line.For is { } instead && heard(instead))) || !Chapters.ContainsKey(id)) continue;
            var i = chapters.FindIndex(c => c.Id == id);
            if (i < 0)
            {
                i = chapters.Count;
                chapters.Add((id, []));
            }
            chapters[i].Lines.Add(line);
        }
        foreach (var (id, lines) in chapters)
        {
            var count = lines.Count == 1 ? Loc.L("1 Aufnahme", "1 recording") : Loc.L($"{lines.Count} Aufnahmen", $"{lines.Count} recordings");
            items.Add(new LogItem(id, Chapters[id], count, null, new LogTalkPage(Chapters[id], lines)));
        }
    }

    /// <summary>The line below the list: how much is missing, or what to do as long as it is empty. Null = nothing.</summary>
    public string? Below(LogTab tab)
    {
        int all = 0, open = 0;
        foreach (var e in log.Entries)
        {
            if (TabOf(e.Kind) != tab) continue;
            all++;
            if (log.Has(e.Id)) open++;
        }
        if (Items(tab).Count == 0) return Empty(tab);
        var missing = all - open;
        if (missing <= 0) return null;
        return missing == 1 ? Loc.L("Ein Eintrag fehlt noch", "One entry still missing") : Loc.L($"{missing} Einträge fehlen noch", $"{missing} entries still missing");
    }

    private string Empty(LogTab tab) => tab switch
    {
        LogTab.Places => Loc.L("Noch keine Orte. Halte R auf einen Himmelskörper oder etwas Auffälliges am Boden, um es zu vermessen.", "No places yet. Hold R on a celestial body, or on anything unusual on the ground, to scan it."),
        LogTab.Life => Loc.L("Noch kein Leben gefunden. Es gibt welches. Leuchte in dunkle Ecken und halte R.", "No life found yet. There is some. Shine your lamp into dark corners and hold R."),
        LogTab.Radio => Loc.L("Noch keine Funksprüche. Sie werden hier abgelegt, sobald du sie gehört hast.", "No radio messages yet. They are filed here once you have heard them."),
        _ when free => Loc.L("Noch nichts notiert. Diese Einträge kommen mit der Geschichte.", "Nothing noted yet. These entries come with the story."),
        _ => Loc.L("Noch nichts notiert. Diese Einträge füllen sich, während du dem Signal folgst.", "Nothing noted yet. These entries fill in as you follow the signal."),
    };

    private static string PlaceName(LogEntry e)
    {
        string place = e.Place;
        if (Places.Find(place) is { } p) return p.Name;
        return Bodies.Find(place) is { } b ? b.Name : place;
    }

    private static string? BodyOf(LogEntry e)
    {
        var place = e.Place.ToString().ToLowerInvariant();
        if (Bodies.Find(place) is not null) return place;
        if (Places.Find(place) is { } p) return p.Body;
        foreach (var b in Bodies.All)
        {
            if (place.Contains(b.Name.ToString().ToLowerInvariant(), StringComparison.Ordinal) || e.Id.Contains(b.Id, StringComparison.Ordinal)) return b.Id;
        }
        return null;
    }

    private static LogEntryPage Page(LogEntry e)
    {
        var facts = new List<LogFact>();
        foreach (string fact in e.Facts)
        {
            var m = Labelled().Match(fact);
            facts.Add(m.Success ? new LogFact(m.Groups[1].Value, m.Groups[2].Value) : new LogFact(null, fact));
        }
        var where = PlaceName(e);
        return new LogEntryPage(e.Title, where == e.Title ? "" : where, NewLines().Split(e.Text), facts, Loc.L("Quelle: ", "Source: ") + e.Source, BodyOf(e));
    }
}
