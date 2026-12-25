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

    // Phase G: src/story/crew/log.json adds entries and replaces two texts.
    public static readonly IReadOnlyList<LogEntry> All = [.. WorldData.Read<Raw[]>("log.json").Select(Read)];

    private static LogEntry Read(Raw r) => new(
        r.Id, new LText(r.Title, r.En.Title), new LText(r.Place, r.En.Place), r.Kind, new LText(r.Text, r.En.Text),
        [.. r.Facts.Zip(r.En.Facts, (de, en) => new LText(de, en))], new LText(r.Source, r.En.Source), r.Fiction);
}

/// <summary>Port of src/story/logbook.ts: which entries are open. Beam and story unlock them.</summary>
public sealed class Logbook(GameCore g) : IGameSystem
{
    private static readonly Dictionary<string, LogEntry> ById = LogEntries.All.ToDictionary(e => e.Id);

    private readonly IdSet _open = new();

    public string Name => "log";
    /// <summary>Everything there is to find.</summary>
    public IReadOnlyList<LogEntry> Entries => LogEntries.All;
    /// <summary>Unlocked last.</summary>
    public string? Last { get; private set; }
    public int Count => _open.Count;

    /// <summary>The open entries in the order in which they were unlocked.</summary>
    public IReadOnlyCollection<string> List => _open;

    public LogEntry? Entry(string id) => ById.GetValueOrDefault(id);
    public bool Has(string id) => _open.Contains(id);

    /// <summary>Sets the open entries (loading); unknown names are left out.</summary>
    public void Restore(IEnumerable<string> ids)
    {
        _open.Clear();
        foreach (var id in ids) if (Entry(id) is not null) _open.Add(id);
    }

    /// <summary>Returns false if it was open already or does not exist.</summary>
    public bool Unlock(string id)
    {
        if (Entry(id) is not { } e)
        {
            g.Warn($"Logbucheintrag fehlt: {id}", null);
            return false;
        }
        if (!_open.Add(id)) return false;
        Last = id;
        g.Ui?.Notify(e.Title, "log");
        g.Events.Emit("log", new LogUnlocked(id, e.Title, true));
        return true;
    }
}
