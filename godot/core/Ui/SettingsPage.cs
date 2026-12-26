using Echolot.Core.Crew.Net;

namespace Echolot.Core.Ui;

/// <summary>A line of the settings: label, control and perhaps a note below it.</summary>
public abstract record SettingRow(string Label, string? Note);

/// <summary>A slider.</summary>
public sealed record RangeRow(string Label, double Min, double Max, double Step, Func<double> Get, Action<double> Set, Func<double, string> Show, string? Note = null) : SettingRow(Label, Note)
{
    /// <summary>Where the value lies, 0…1.</summary>
    public double Share => Math.Clamp((Get() - Min) / (Max - Min), 0, 1);

    /// <summary>To the nearest step, as an input of the browser does it.</summary>
    public void Put(double value)
    {
        var steps = Math.Round((Math.Clamp(value, Min, Max) - Min) / Step, MidpointRounding.AwayFromZero);
        // Ten digits are enough for every step and take away what 0.05 adds up to.
        var next = Math.Min(Max, Math.Round(Min + steps * Step, 10));
        if (next != Get()) Set(next);
    }

    public void Move(int steps) => Put(Get() + steps * Step);
}

/// <summary>One of a few values side by side.</summary>
public sealed record ChoiceRow(string Label, IReadOnlyList<string> Options, Func<int> Get, Action<int> Set, string? Note = null) : SettingRow(Label, Note);

/// <summary>A line to write in.</summary>
public sealed record TextRow(string Label, TextInput Input, string Placeholder, string? Note = null) : SettingRow(Label, Note);

public sealed record SettingGroup(string Title, IReadOnlyList<SettingRow> Rows);

/// <summary>
/// Port of settingsPane() in src/ui/menus.ts: every setting with its range, texts and notes. The choice of language stands
/// above them and the button for the full screen below; both belong to the menu.
/// </summary>
public static class SettingsPage
{
    private static readonly string[] Qualities = ["niedrig", "mittel", "hoch"];
    private static readonly string[] Resists = ["normal", "ruhig"];

    /// <summary>Label of the button below the settings.</summary>
    public static string FullScreen => Loc.L("Vollbild ein oder aus", "Full screen on or off");

    /// <summary>For playing together; the browser version had no such setting.</summary>
    public static SettingGroup Together(Settings s, Action changed)
    {
        var input = new TextInput(s.Relay, Settings.MaxRelay, t => t.Trim(), "abcdefghijklmnopqrstuvwxyz0123456789.-:/_");
        input.Changed += () =>
        {
            s.Relay = input.Text;
            changed();
        };
        return new SettingGroup(Loc.L("Gemeinsam fliegen", "Fly together"),
        [
            new TextRow(Loc.L("Vermittlung", "Relay"), input, Nets.BuiltInRelay.Length > 0 ? Nets.BuiltInRelay : "wss://…/__crew",
                Loc.L("Die Adresse des Servers, über den ihr euch im Internet trefft. Leer lassen, wenn dir niemand eine genannt hat.",
                    "The address of the server where you meet over the internet. Leave it empty unless someone has given you one.")),
        ]);
    }

    /// <param name="changed">After every change: store it and tell everybody.</param>
    public static IReadOnlyList<SettingGroup> Groups(Settings s, Action changed)
    {
        string[] onOff = [Loc.L("An", "On"), Loc.L("Aus", "Off")];

        RangeRow Range(string label, double min, double max, double step, Func<double> get, Action<double> set, Func<double, string> show) => new(label, min, max, step, get, v =>
        {
            set(v);
            changed();
        }, show);

        ChoiceRow Pick(string label, IReadOnlyList<string> options, Func<int> get, Action<int> set, string? note = null) => new(label, options, get, i =>
        {
            set(i);
            changed();
        }, note);

        ChoiceRow Switch(string label, Func<bool> get, Action<bool> set, string? note = null) => Pick(label, onOff, () => get() ? 0 : 1, i => set(i == 0), note);

        return
        [
            new SettingGroup(Loc.L("Bild", "Picture"),
            [
                Pick(Loc.L("Qualität", "Quality"), [Loc.L("Niedrig", "Low"), Loc.L("Mittel", "Medium"), Loc.L("Hoch", "High")], () => Math.Max(0, Array.IndexOf(Qualities, s.Quality)), i => s.Quality = Qualities[i],
                    Loc.L("Schatten und Detailtexturen ändern sich erst nach dem Neuladen.", "Shadows and detail textures only change after reloading.")),
                Range(Loc.L("Auflösung", "Resolution"), 0.5, 1, 0.05, () => s.Resolution, v => s.Resolution = v, Fmt.Percent),
                Switch(Loc.L("Dynamische Auflösung", "Dynamic resolution"), () => s.DynamicRes, v => s.DynamicRes = v,
                    Loc.L("Senkt die Auflösung kurzzeitig, wenn es sonst ruckeln würde.", "Briefly lowers the resolution when the game would otherwise stutter.")),
                Range(Loc.L("Sichtfeld", "Field of view"), 50, 90, 1, () => s.Fov, v => s.Fov = v, v => Fmt.Number(v) + "°"),
                Switch(Loc.L("Filmkorn", "Film grain"), () => s.Grain, v => s.Grain = v),
            ]),
            new SettingGroup(Loc.L("Ton", "Sound"),
            [
                Range(Loc.L("Gesamt", "Overall"), 0, 1, 0.05, () => s.Master, v => s.Master = v, Fmt.Percent),
                Range(Loc.L("Musik", "Music"), 0, 1, 0.05, () => s.Music, v => s.Music = v, Fmt.Percent),
                Range(Loc.L("Geräusche", "Sound effects"), 0, 1, 0.05, () => s.Sfx, v => s.Sfx = v, Fmt.Percent),
                Range(Loc.L("Stimmen", "Voices"), 0, 1, 0.05, () => s.Voice, v => s.Voice = v, Fmt.Percent),
                Switch(Loc.L("Untertitel", "Subtitles"), () => s.Subtitles, v => s.Subtitles = v),
            ]),
            new SettingGroup(Loc.L("Spiel", "Game"),
            [
                Pick(Loc.L("Gegenwehr", "Resistance"), ["Normal", Loc.L("Ruhig", "Calm")], () => Math.Max(0, Array.IndexOf(Resists, s.Resist)), i => s.Resist = Resists[i],
                    Loc.L("Ruhig: Maschinen, Eis und Sturm erscheinen, können dir aber nichts anhaben.", "Calm: machines, ice and the storm still appear, but cannot harm you.")),
            ]),
            new SettingGroup(Loc.L("Steuerung", "Controls"),
            [
                Range(Loc.L("Mausempfindlichkeit", "Mouse sensitivity"), 0.2, 3, 0.05, () => s.Sensitivity, v => s.Sensitivity = v, v => Fmt.Number(v, 2)),
                Pick(Loc.L("Mausachse hoch/runter", "Vertical mouse axis"), ["Normal", Loc.L("Umgekehrt", "Inverted")], () => s.InvertY ? 1 : 0, i => s.InvertY = i == 1),
            ]),
        ];
    }
}
