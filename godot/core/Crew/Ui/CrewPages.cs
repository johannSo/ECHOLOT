using Echolot.Core.Game;
using Echolot.Core.Story;
using Echolot.Core.Ui;

namespace Echolot.Core.Crew;

/// <summary>Somebody on the page of the crew. Color: "#rrggbb".</summary>
public readonly record struct CrewLine(int Slot, string Color, string Name, string Who, string Where, bool CanRemove);

/// <summary>
/// Page "Crew" of the menu under way: who sits where, code and address, switches and removing for the host. Port of crewPage() in
/// src/crew/ui/lobby.ts (docs/CREW.md 7.2). Refresh it a few times per second.
/// </summary>
public sealed class CrewPage(ICrew crew, Boarding? boarding = null)
{
    private readonly List<CrewLine> _lines = [];
    private int _seen;

    public static string Title => Loc.L("Mannschaft", "Crew");
    public static string Hint => Loc.L("Freunde können jederzeit dazukommen, auch unterwegs.", "Friends can come aboard at any time, even on the way.");

    public IReadOnlyList<CrewLine> Lines => _lines;
    public string Code => crew.Lobby.Code;
    /// <summary>Only for a ship at home: what the others have to enter besides the code.</summary>
    public string? Address { get; private set; }
    /// <summary>Why nobody can join, or empty.</summary>
    public string Wait { get; private set; } = "";
    /// <summary>The switches are only for the host.</summary>
    public bool Leads { get; private set; }
    public bool SameRoom => crew.Lobby.SameRoom;
    public bool Locked => crew.Lobby.Locked;
    /// <summary>Counts whenever something looks different.</summary>
    public int Version { get; private set; }

    public void Refresh()
    {
        _lines.Clear();
        for (var slot = 0; slot < CrewTables.Max; slot++)
        {
            foreach (var m in crew.Members)
            {
                if (m.Slot != slot || !m.Picked) continue;
                _lines.Add(new CrewLine(slot, m.Color, m.Name, CrewTables.FullName[(int)m.Who] + (m.Me ? Loc.L(" · du", " · you") : ""), CrewTexts.WhereIs(m), crew.Host && !m.Me));
                break;
            }
        }
        Leads = crew.Host;
        Wait = crew.Lobby.Locked ? Loc.L("Das Schiff ist abgeschlossen. Niemand kann dazukommen.", "The ship is locked. Nobody can join.")
            : crew.Members.Count >= CrewTables.Max ? Loc.L("Alle vier Plätze sind besetzt.", "All four places are taken.") : "";
        Address = boarding is null ? null : boarding.Carries ? boarding.Addresses.Select(a => a.Address.ToString()).FirstOrDefault() : boarding.ShipAddress;
        var look = new HashCode();
        foreach (var line in _lines) look.Add(line);
        look.Add((Leads, Wait, Address, SameRoom, Locked));
        var seen = look.ToHashCode();
        if (seen == _seen) return;
        _seen = seen;
        Version++;
    }

    public void Kick(int slot) => crew.Lobby.Kick(slot);
    public void Room(bool on) => crew.Lobby.Room(on);
    public void Lock(bool on) => crew.Lobby.Lock(on);

    /// <summary>The question before somebody leaves the ship.</summary>
    public static Question Leaving(ICrew crew, bool carries)
    {
        var text = !crew.Members.Any(m => !m.Me && !m.Lost)
            ? Loc.L("Eure Reise ist gespeichert. Sie steht unter „Gemeinsam fliegen“ bereit, sobald du wieder ein Schiff bereitstellst.",
                "Your journey is saved. It is waiting under “Fly together” when you open a ship again.")
            // New: in the browser version the window with start.mjs carries the connection, not the game.
            : carries ? Loc.L("Dieser Computer trägt die Verbindung. Wenn du gehst, reißt sie für alle ab. Eure Reise ist gespeichert.",
                "This computer carries the connection. If you leave, it breaks off for everyone. Your journey is saved.")
            : Loc.L("Die anderen fliegen weiter. Mit demselben Code kommst du jederzeit zurück.", "The others carry on. The same code brings you back at any time.");
        return new Question(Loc.L("Schiff verlassen?", "Leave the ship?"), text, CrewTexts.Leave);
    }
}

/// <summary>
/// Last page of a crew (docs/CREW.md 9): the time together, the decision, and what everybody wanted. No points. Port of crewEnd() in
/// src/crew/ui/end.ts; the game goes on below it.
/// </summary>
public static class CrewEnd
{
    /// <summary>Somebody of the crew, also if they are away: colour (null = away), "Name as Person", and what they wanted.</summary>
    public readonly record struct Hand(string? Color, string Name, string Wanted);

    public sealed record Page(string Title, IReadOnlyList<Hand> Hands, IReadOnlyList<LogFact> Facts, string Text);

    public static List<MenuEntry> Entries() =>
    [
        new("free", Loc.L("Zusammen weiter erkunden", "Keep exploring together")),
        new("leave", CrewTexts.Leave),
    ];

    public static Page Of(GameCore g, ICrew crew)
    {
        var story = g.Get<StorySystem>("story");
        var title = (string?)story?.Flags["branch"] switch
        {
            "listen" => Loc.L("Ihr habt gelauscht.", "You listened."),
            "answer" => Loc.L("Ihr habt geantwortet.", "You answered."),
            _ => Loc.L("Eure Reise ist zu Ende.", "Your journey is over."),
        };
        var hands = new List<Hand>();
        foreach (var (who, name) in CrewTexts.People(crew))
        {
            var full = CrewTables.FullName[(int)who];
            var wanted = crew.Book.Hands.GetValueOrDefault(who) switch
            {
                "answer" => Loc.L("wollte antworten", "wanted to answer"),
                "listen" => Loc.L("wollte lauschen", "wanted to listen"),
                _ => "",
            };
            hands.Add(new Hand(crew.Who(who)?.Color, Loc.L($"{name} als {full}", $"{name} as {full}"), wanted));
        }
        var time = story?.PlayTime ?? 0;
        return new Page(title, hands, time > 0 ? [new LogFact(Loc.L("Zeit an Bord", "Time on board"), Fmt.Span(time))] : [],
            Loc.L("Das ganze System steht euch offen. Die Karte zeigt jetzt alle Ziele.", "The whole system is open to you. The map now shows every destination."));
    }
}
