using Echolot.Core.Game;

namespace Echolot.Core.Ui;

/// <summary>What stands on a key of the overview: an action of <see cref="GameInput.Bindings"/>, or a fixed name.</summary>
public readonly record struct ControlKey
{
    public string? Action { get; }
    public LText? Name { get; }

    public ControlKey(string action) => Action = action;
    public ControlKey(LText name) => Name = name;
}

public sealed record ControlRow(IReadOnlyList<ControlKey> Keys, LText What)
{
    /// <summary>Names on the keys. Of several actions in a row only the first key each.</summary>
    public List<string> Labels()
    {
        var names = new List<string>();
        foreach (var key in Keys)
        {
            if (key.Action is null) names.Add(key.Name!);
            else if (Keys.Count > 1) names.Add(Controls.KeysOf(key.Action)[0]);
            else names.AddRange(Controls.KeysOf(key.Action));
        }
        return names;
    }
}

public sealed record ControlGroup(LText Title, IReadOnlyList<ControlRow> Rows);

/// <summary>Port of the overview of all keys in src/ui/keys.ts.</summary>
public static class Controls
{
    public static readonly IReadOnlyList<ControlGroup> Groups =
    [
        new(new LText("Im Schiff", "In the ship"),
        [
            new([new(new LText("Maus", "Mouse"))], new LText("Nase ausrichten", "Point the nose")),
            new([new("forward"), new("back")], new LText("Schub voraus und zurück", "Thrust forward and back")),
            new([new("left"), new("right")], new LText("Seitlich versetzen", "Move sideways")),
            new([new("up"), new("down")], new LText("Steigen und sinken, abheben", "Climb and descend, lift off")),
            new([new("rollLeft"), new("rollRight")], new LText("Rollen", "Roll")),
            new([new("boost")], new LText("Voller Schub", "Full thrust")),
            new([new("brake")], new LText("Bis zum Stillstand bremsen", "Brake to a standstill")),
            new([new(new LText("Mausrad", "Mouse wheel"))], new LText("Schub festhalten, außen Kameraabstand", "Hold thrust, outside: camera distance")),
            new([new(new LText("Rechte Maustaste", "Right mouse button"))], new LText("Frei umsehen", "Look around freely")),
            new([new("view")], new LText("Cockpit oder Außenkamera", "Cockpit or outside camera")),
            new([new("gear")], new LText("Fahrwerk", "Landing gear")),
            new([new("autoland")], new LText("Landeautomatik", "Autoland")),
            new([new("cruise")], new LText("Reiseflug oder Automatik zum Ziel", "Cruise or autopilot to destination")),
            new([new("horizon")], new LText("Zum Horizont ausrichten", "Level with the horizon")),
            new([new("decouple")], new LText("Antriebsregelung lösen, frei treiben", "Decouple drive control, drift freely")),
            new([new("lights")], new LText("Scheinwerfer", "Floodlights")),
        ]),
        new(new LText("Zu Fuß", "On foot"),
        [
            new([new("forward"), new("left"), new("back"), new("right")], new LText("Gehen", "Walk")),
            new([new("up")], new LText("Springen", "Jump")),
            new([new("boost")], new LText("Schneller gehen", "Walk faster")),
            new([new("interact")], new LText("Benutzen, ein- und aussteigen", "Use, climb aboard, step outside")),
            new([new("lights")], new LText("Helmlampe", "Helmet lamp")),
            new([new("visor")], new LText("Sonnenvisier", "Sun visor")),
            new([new("view")], new LText("Eigene Sicht oder Blick von außen", "First person or outside view")),
        ]),
        new(new LText("In der Tauchkapsel", "In the diving capsule"),
        [
            new([new(new LText("Maus", "Mouse"))], new LText("Ausrichten", "Aim")),
            new([new("forward"), new("back")], new LText("Vor und zurück", "Forward and back")),
            new([new("left"), new("right")], new LText("Seitlich versetzen", "Move sideways")),
            new([new("up"), new("down")], new LText("Auftauchen und abtauchen", "Rise and dive")),
            new([new("boost")], new LText("Voller Schub", "Full thrust")),
            new([new("brake")], new LText("Anhalten", "Stop")),
            new([new("rollRight")], new LText("Sonar-Ping", "Sonar ping")),
            new([new("view")], new LText("Durchs Fenster oder von außen", "Through the window or from outside")),
            new([new("lights")], new LText("Scheinwerfer", "Floodlights")),
        ]),
        new(new LText("Überall", "Everywhere"),
        [
            new([new("scan")], new LText("Halten: anpeilen und erfassen", "Hold: aim and scan")),
            new([new("receiver")], new LText("Horcher ein und aus", "Listener on and off")),
            new([new("map")], new LText("Systemkarte", "System map")),
            new([new("log")], new LText("Logbuch", "Logbook")),
            new([new("photo")], new LText("Fotomodus", "Photo mode")),
            new([new("skip")], new LText("Funkspruch überspringen, halten: ganzes Gespräch", "Skip message, hold: whole conversation")),
            new([new("cruise")], new LText("Automatik zum Ziel: Schiff, Kapsel und zu Fuß", "Autopilot to destination: ship, capsule and on foot")),
            new([new("help")], new LText("Diese Übersicht", "This overview")),
            new([new("pause")], new LText("Pause", "Pause")),
        ]),
    ];

    public static readonly IReadOnlyList<ControlRow> Pad =
    [
        new([new(new LText("Linker Stick", "Left stick"))], new LText("Schub und seitlich, zu Fuß gehen", "Thrust and sideways, walk")),
        new([new(new LText("Rechter Stick", "Right stick"))], new LText("Ausrichten, umsehen", "Aim, look around")),
        new([new(new LText("RT / LT", "RT / LT"))], new LText("Steigen / sinken, RT zu Fuß: springen", "Climb / descend, RT on foot: jump")),
        new([new(new LText("LB / RB", "LB / RB"))], new LText("Rollen", "Roll")),
        new([new(new LText("A", "A"))], new LText("Benutzen, Reiseflug zum Ziel", "Use, cruise to destination")),
        new([new(new LText("B", "B"))], new LText("Funkspruch überspringen, halten: ganzes Gespräch", "Skip message, hold: whole conversation")),
        new([new(new LText("X", "X"))], new LText("Anpeilen", "Scan")),
        new([new(new LText("Y", "Y"))], new LText("Ansicht wechseln", "Change view")),
        new([new(new LText("Linker Stick gedrückt", "Left stick pressed"))], new LText("Voller Schub", "Full thrust")),
        new([new(new LText("Rechter Stick gedrückt", "Right stick pressed"))], new LText("Bremsen", "Brake")),
        new([new(new LText("Steuerkreuz hoch", "D-pad up"))], new LText("Scheinwerfer", "Floodlights")),
        new([new(new LText("Steuerkreuz runter", "D-pad down"))], new LText("Fahrwerk", "Landing gear")),
        new([new(new LText("Steuerkreuz links", "D-pad left"))], new LText("Horcher", "Listener")),
        new([new(new LText("Steuerkreuz rechts", "D-pad right"))], new LText("Automatik zum Ziel, Landeautomatik", "Autopilot to destination, autoland")),
        new([new(new LText("View", "View"))], new LText("Systemkarte", "System map")),
        new([new(new LText("Menü", "Menu"))], new LText("Pause", "Pause")),
    ];

    /// <summary>What there is to do in a crew.</summary>
    public static readonly ControlGroup Crew = new(new LText("Mannschaft", "Crew"),
    [
        new([new("seat1")], new LText("Ans Steuer, oder das Steuer behalten", "Take the controls, or keep them")),
        new([new("seat2"), new("seat3"), new("seat4")], new LText("Durch einen Sensorkopf schauen, eine Kamera auf dem Rumpf: Mast, Bauch, Heck", "Look through a sensor head, a camera on the hull: mast, belly, stern")),
        new([new(new LText("Mausrad", "Mouse wheel"))], new LText("Am Kopf: näher heran", "At a head: zoom in")),
        new([new("view")], new LText("Vom Kopf zurück in die Kabine", "Back from the head to the cabin")),
        new([new("up")], new LText("Am Kopf halten: Kraft geben", "Hold at a head: give power")),
        new([new("mark")], new LText("Marke setzen, wohin du schaust", "Set a mark where you are looking")),
        new([new("phrase")], new LText("Halten: den anderen etwas zurufen", "Hold: call something to the others")),
        new([new("group")], new LText("Zu den anderen aufschließen", "Catch up with the others")),
        new([new("interact")], new LText("Bei Freunden: aufhelfen, Luft teilen", "Near friends: help up, share air")),
    ]);

    public static readonly ControlGroup CrewPad = new(new LText("Gamepad in der Mannschaft", "Gamepad in a crew"),
    [
        new([new(new LText("Linker Stick", "Left stick"))], new LText("Am Kopf: näher heran", "At a head: zoom in")),
        new([new(new LText("RT", "RT"))], new LText("Am Kopf halten: Kraft geben", "Hold at a head: give power")),
        new([new(new LText("Rechter Stick gedrückt", "Right stick pressed"))], new LText("Marke setzen, am Steuer bremsen", "Set a mark, brake when flying")),
        new([new(new LText("Steuerkreuz rechts", "D-pad right"))], new LText("Am Kopf: nächster Kopf", "At a head: next head")),
        new([new(new LText("Y", "Y"))], new LText("Vom Kopf zurück in die Kabine", "Back from the head to the cabin")),
        new([new(new LText("A", "A"))], new LText("Angebot annehmen, Freunden helfen", "Accept an offer, help friends")),
        new([new(new LText("View gehalten", "Hold View"))], new LText("Den anderen etwas zurufen", "Call something to the others")),
    ]);

    /// <summary>Everything the page of the menu shows, the gamepad last.</summary>
    public static IEnumerable<ControlGroup> All => [.. Groups, new ControlGroup(new LText("Gamepad", "Gamepad"), Pad)];

    /// <summary>The same for somebody in a crew.</summary>
    public static IEnumerable<ControlGroup> AllOfCrew => [Crew, .. All, CrewPad];

    public static LText Footer { get; } = new("Die Pfeiltasten wirken wie W, A, S und D. Esc gibt den Mauszeiger frei.", "The arrow keys work like W, A, S and D. Esc releases the mouse pointer.");

    /// <summary>All keys of an action, without the arrows and what only co-op needs.</summary>
    public static List<string> KeysOf(string action)
    {
        var names = new List<string>();
        foreach (var code in GameInput.Bindings[action])
        {
            if (code.StartsWith("Arrow", StringComparison.Ordinal) || code is "ShiftRight" or "Mouse1") continue;
            names.Add(KeyNames.Name(code));
        }
        return names;
    }
}
