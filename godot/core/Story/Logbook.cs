using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.World;

namespace Echolot.Core.Story;

/// <summary>Entry of the logbook. Kinds: welt, ort, leben, technik, person, wissen.</summary>
public sealed record LogEntry(string Id, LText Title, LText Place, string Kind, LText Text, IReadOnlyList<LText> Facts, LText Source, bool Fiction);

/// <summary>Port of src/story/log.ts. The texts are those of src/story/log.json (fields on top = German, en = English), embedded unchanged.</summary>
public static class LogEntries
{
    private sealed record Translated(string Title, string Place, string Text, string[] Facts, string Source);

    private sealed record Raw(string Id, string Title, string Place, string Kind, string Text, string[] Facts, string Source, bool Fiction, Translated En);

    public static readonly IReadOnlyList<LogEntry> All = [.. WorldData.Read<Raw[]>("log.json").Select(Read)];

    /// <summary>Only in co-op (src/story/crew/log.json): entries of the four people, and two that stand in for others of the same id.</summary>
    public static readonly IReadOnlyList<LogEntry> OfCrew = [.. WorldData.Read<Raw[]>("crewlog.json").Select(Read)];

    private static LogEntry Read(Raw r) => new(
        r.Id, new LText(r.Title, r.En.Title), new LText(r.Place, r.En.Place), r.Kind, new LText(r.Text, r.En.Text),
        [.. r.Facts.Zip(r.En.Facts, (de, en) => new LText(de, en))], new LText(r.Source, r.En.Source), r.Fiction);
}

/// <summary>Port of src/story/logbook.ts: which entries are open. Beam and story unlock them.</summary>
public sealed class Logbook : IGameSystem
{
    private static readonly Dictionary<string, LogEntry> ById = LogEntries.All.ToDictionary(e => e.Id);
    private static readonly Dictionary<string, LogEntry> CrewById = LogEntries.OfCrew.ToDictionary(e => e.Id);

    /// <summary>Entries that belong to a person: only with them on board.</summary>
    private static readonly Dictionary<string, Who> Personal =
        CrewTables.Everybody.SelectMany(who => new[] { ($"pers_{who.Id()}", who), ($"brief_{who.Id()}", who) }).ToDictionary(p => p.Item1, p => p.who);

    private readonly GameCore g;
    private readonly IdSet _open = new();

    public Logbook(GameCore game)
    {
        g = game;
        // Whoever is on board stands in the book as soon as there is light (CREW.md 8.4).
        g.Events.On<StoryStep>("story", p =>
        {
            if (g.Crew is not { } crew || p.Stage == "boot") return;
            foreach (var who in CrewTables.Everybody) if (crew.Members.Any(m => m.Picked && !m.Lost && m.Who == who)) Unlock("pers_" + who.Id(), who != crew.My.Who);
        });
        g.Events.On<SayStart>("say", p =>
        {
            if (g.Crew is not null && p.Id switch { "m10_r2" => Who.Robin, "m10_k" => Who.Kim, "m10_s" => Who.Sascha, _ => (Who?)null } is { } who) Unlock("brief_" + who.Id());
        });
    }

    public string Name => "log";
    /// <summary>Everything there is to find. In a crew the entries of the people on board are added, and two texts are others.</summary>
    public IReadOnlyList<LogEntry> Entries => g.Crew is not { } crew ? LogEntries.All :
    [
        .. LogEntries.All.Select(e => CrewById.GetValueOrDefault(e.Id, e)),
        .. LogEntries.OfCrew.Where(e => Personal.TryGetValue(e.Id, out var who) && (Has(e.Id) || crew.Who(who) is not null)),
    ];
    /// <summary>Unlocked last.</summary>
    public string? Last { get; private set; }
    public int Count => _open.Count;

    /// <summary>The open entries in the order in which they were unlocked.</summary>
    public IReadOnlyCollection<string> List => _open;

    public LogEntry? Entry(string id) => (g.Crew is null ? null : CrewById.GetValueOrDefault(id)) ?? ById.GetValueOrDefault(id);
    public bool Has(string id) => _open.Contains(id);

    /// <summary>Sets the open entries (loading); unknown names are left out.</summary>
    public void Restore(IEnumerable<string> ids)
    {
        _open.Clear();
        foreach (var id in ids) if (Entry(id) is not null) _open.Add(id);
    }

    /// <summary>Returns false if it was open already or does not exist.</summary>
    /// <param name="still">Without a word to anybody.</param>
    public bool Unlock(string id, bool still = false)
    {
        if (Entry(id) is not { } e)
        {
            g.Warn($"Logbucheintrag fehlt: {id}", null);
            return false;
        }
        if (!_open.Add(id)) return false;
        if (still) return true;
        Last = id;
        g.Ui?.Notify(e.Title, "log");
        g.Events.Emit("log", new LogUnlocked(id, e.Title, true));
        return true;
    }
}
