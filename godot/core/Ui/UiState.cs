using System.Text.RegularExpressions;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Ui;

/// <summary>A hint with its key, such as "F  Open the hatch".</summary>
public sealed class PromptView
{
    internal string? RawText, RawKey;
    internal string RawName = "";
    public required string Id { get; init; }
    /// <summary>What stands on the key, or "" without one.</summary>
    public string Key { get; internal set; } = "";
    public string Text { get; internal set; } = "";
    /// <summary>How far the key has been held, 0…1; null = there is nothing to hold.</summary>
    public double? Progress { get; internal set; }
    /// <summary>Now is the moment: large and orange.</summary>
    public bool Hot { get; internal set; }
    /// <summary>Belongs to a scene and stays visible in it while the displays are off.</summary>
    public bool Film { get; internal set; }
    /// <summary>Only a text, neither key nor progress.</summary>
    public bool Bare => Key.Length == 0 && Progress is null;
}

public sealed class NoteView
{
    public required string Key { get; init; }
    public required string Text { get; init; }
    /// <summary>"info", "warn" or "log".</summary>
    public required string Kind { get; init; }
    /// <summary>Time on the clock of the interface from which it fades out.</summary>
    public double Until { get; internal set; }
    public bool Leaving { get; internal set; }
}

/// <summary>What covers the game (menu, choice). The Godot side draws it.</summary>
public interface IScreen
{
    /// <summary>The game stands still meanwhile.</summary>
    bool Pauses { get; }
    /// <summary>The displays stay visible.</summary>
    bool KeepHud { get; }
    /// <summary>Told when it is no longer open, but before the pause ends: a line that waits for the end must not be cut.</summary>
    void Closed() { }
}

/// <summary>
/// Port of the part of src/ui/ui.ts that decides: which subtitle, notes, prompts and title are to be seen, how far a fade
/// is, and when the game stands still. Runs on its own clock, which goes on in the pause.
/// </summary>
/// <remarks>The Godot side reads the properties once per frame and draws them; Versions count up on every change.</remarks>
public sealed partial class UiState
{
    /// <summary>With a crew its strip needs the space of one.</summary>
    private const int MaxNotes = 4, MaxNotesCrew = 3;
    /// <summary>Longest title that still counts as the name of a place in a crew's journey; longer ones are whole sentences.</summary>
    private const int LongestName = 16;
    private const double NoteFade = 0.6;

    private readonly GameCore g;
    private readonly List<(string Text, double Until)> _pages = [];
    private readonly List<PromptView> _prompts = [];
    private readonly List<NoteView> _notes = [];
    private readonly List<IScreen> _screens = [];
    private GameTask? _titleDone;
    private double _titleUntil, _freeTime;
    private bool _pausedBefore, _asking;
    private Fader? _fader;

    private sealed class Fader
    {
        public double From, To, T, Duration;
        public readonly GameTask Done = new();
    }

    public UiState(GameCore game)
    {
        g = game;
        g.Events.On<ModeChange>("mode", _ =>
        {
            if (!Playing) Prompt("interact", null);
        });
    }

    [GeneratedRegex(@"^(\S{1,12}) {2,}(.+)$")]
    private static partial Regex LeadingKey();

    [GeneratedRegex(@"[0-9]{4}|\b(Tag|Day)\b")]
    private static partial Regex HasDate();

    [GeneratedRegex(@"^(Logbuch|Logbook): ")]
    private static partial Regex LogPrefix();

    /// <summary>Seconds, also in the pause.</summary>
    public double Clock { get; private set; }

    /// <summary>A mode in which the player is at the controls.</summary>
    public bool Playing => g.Mode is "flight" or "cruise" or "eva" or "dive" or "cinematic";

    // ---------- Subtitle ----------

    /// <summary>Letters per page; follows the size of the window.</summary>
    public int PageLength { get; set; } = 104;
    public bool Talking => _pages.Count > 0;
    /// <summary>"falk", "lot", "johanna" …</summary>
    public string Speaker { get; private set; } = "";
    /// <summary>What is being said now, or null.</summary>
    public string? Spoken { get; private set; }
    /// <summary>Key that skips the message.</summary>
    public string SkipKey { get; private set; } = "Enter";
    /// <summary>With a crew: how many want to go on, "1 of 2"; null = nobody.</summary>
    public string? SkipVotes { get; set; }
    public bool SubtitleShown => Spoken is not null && !Covered;

    public static string SpeakerName(string who) => who switch
    {
        "falk" => "Ines Falk, Darmstadt",
        "lot" => Loc.L("LOT, Bordrechner", "LOT, ship's computer"),
        "johanna" => Loc.L("Johanna Arndt, Aufzeichnung", "Johanna Arndt, recording"),
        _ => who,
    };

    public void Subtitle(string who, string text, double seconds)
    {
        _pages.Clear();
        if (text.Length == 0 || !g.Settings.Subtitles) return;
        var pages = RichText.Pages(text, PageLength);
        var total = 0;
        foreach (var page in pages) total += page.Length + 12;
        var t = Clock;
        for (var i = 0; i < pages.Count; i++)
        {
            t += seconds * (pages[i].Length + 12) / total;
            _pages.Add((pages[i], i == pages.Count - 1 ? t + 0.25 : t));
        }
        Speaker = who;
        SkipKey = g.Input.OnPad ? "B" : "Enter";
    }

    // ---------- Objective ----------

    public string? ObjectiveText { get; private set; }
    public string ObjectiveHint { get; private set; } = "";
    /// <summary>Counts up when there is a new objective: its line drops down once.</summary>
    public int ObjectiveFresh { get; private set; }
    private string? _lastObjective;

    public void Objective(string? text, string? hint)
    {
        ObjectiveText = string.IsNullOrEmpty(text) ? null : text;
        if (ObjectiveText is null) return;
        ObjectiveHint = hint ?? "";
        if (_lastObjective != ObjectiveText) ObjectiveFresh++;
        _lastObjective = ObjectiveText;
    }

    // ---------- Prompts ----------

    /// <summary>All of them are shown, one below the other, in the order in which they came.</summary>
    public IReadOnlyList<PromptView> Prompts => _prompts;
    public int PromptVersion { get; private set; }

    public void Prompt(string id, string? text, PromptOpts? opts = null)
    {
        var i = -1;
        for (var k = 0; k < _prompts.Count; k++) if (_prompts[k].Id == id) i = k;
        if (text is null)
        {
            if (i < 0) return;
            _prompts.RemoveAt(i);
            PromptVersion++;
            return;
        }
        PromptView p;
        if (i >= 0) p = _prompts[i];
        else
        {
            p = new PromptView { Id = id };
            _prompts.Add(p);
            PromptVersion++;
        }
        if (p.RawText != text || p.RawKey != opts?.Key)
        {
            p.RawText = text;
            p.RawKey = opts?.Key;
            var match = string.IsNullOrEmpty(opts?.Key) ? LeadingKey().Match(text) : Match.Empty;
            p.Text = match.Success ? match.Groups[2].Value : text;
            p.RawName = match.Success ? match.Groups[1].Value : opts?.Key ?? "";
            PromptVersion++;
        }
        var film = opts?.Film == true;
        if (p.Film != film)
        {
            p.Film = film;
            PromptVersion++;
        }
        var hot = opts?.Hot == true;
        if (p.Hot != hot)
        {
            p.Hot = hot;
            PromptVersion++;
        }
        var key = g.Input.OnPad ? KeyNames.OnPad(p.RawName) : p.RawName;
        key = key == "LEER" ? KeyNames.InText(key) : key;
        if (p.Key == key && p.Progress == opts?.Progress) return;
        p.Key = key;
        p.Progress = opts?.Progress;
        PromptVersion++;
    }

    // ---------- Notes ----------

    /// <summary>Oldest first.</summary>
    public IReadOnlyList<NoteView> Notes => _notes;
    public int NoteVersion { get; private set; }

    public void Notify(string text, string kind = "info")
    {
        if (kind == "log") text = LogPrefix().Replace(text, "");
        foreach (var known in _notes)
        {
            if (known.Key != text) continue;
            known.Until = Clock + 5;
            return;
        }
        _notes.Add(new NoteView { Key = text, Text = text, Kind = kind, Until = Clock + Math.Max(5, text.Length / 13.0) });
        if (_notes.Count > (g.Crew is null ? MaxNotes : MaxNotesCrew)) _notes.RemoveAt(0);
        NoteVersion++;
    }

    // ---------- Title ----------

    public string TitleBig { get; private set; } = "";
    public string TitleSmall { get; private set; } = "";
    public bool TitleShown => _titleDone is not null;
    /// <summary>A whole sentence of the crew's journey: smaller, and higher up.</summary>
    public bool TitleIsSentence { get; private set; }
    /// <summary>Counts up with every new title.</summary>
    public int TitleVersion { get; private set; }

    public GameTask Title(string big, string? small, double seconds)
    {
        _titleDone?.Resolve();
        small ??= "";
        if (small.Length > 0 && !HasDate().IsMatch(small))
        {
            var jd = g.World.Jd;
            small += $" · {Loc.L("Tag", "Day")} {Fmt.Day(jd)}, {Fmt.Date(jd)}";
        }
        TitleBig = big;
        TitleSmall = small;
        TitleIsSentence = g.Crew is not null && big.Length > LongestName;
        TitleVersion++;
        _titleUntil = Clock + seconds;
        _titleDone = new GameTask();
        return _titleDone;
    }

    // ---------- Fade, film ----------

    /// <summary>Black bars at the top and bottom.</summary>
    public bool Boxed { get; set; }
    /// <summary>What hud(visible) has set.</summary>
    public bool HudOn { get; set; } = true;

    /// <summary>Fades the 3D picture: 0 = covered by the colour (as on the screen, sRGB), 1 = free. The renderer applies it.</summary>
    public GameTask Fade(double to, double seconds, DVec3? color = null)
    {
        var p = g.Pipeline;
        _fader?.Done.Resolve();
        _fader = null;
        if (to == 0 || p.Fade < 0.01) p.FadeColor = color ?? DVec3.Zero;
        if (seconds <= 0)
        {
            p.Fade = to;
            return GameTask.Completed;
        }
        _fader = new Fader { From = p.Fade, To = to, Duration = seconds };
        return _fader.Done;
    }

    /// <summary>The displays are to be seen at all.</summary>
    public bool HudShown
    {
        get
        {
            if (!Playing || !HudOn || g.Mode == "cinematic") return false;
            foreach (var s in _screens) if (!s.KeepHud) return false;
            return true;
        }
    }

    /// <summary>The displays go a little later than the picture when it fades, and come back a little earlier.</summary>
    public double HudOpacity => Math.Min(1, g.Pipeline.Fade * 1.4);

    // ---------- Screens ----------

    public IReadOnlyList<IScreen> Screens => _screens;
    public bool MenuOpen => _screens.Count > 0;

    /// <summary>A screen that stops the game covers subtitles, notes and title as well.</summary>
    public bool Covered
    {
        get
        {
            foreach (var s in _screens) if (s.Pauses) return true;
            return false;
        }
    }

    public void Push(IScreen screen)
    {
        if (_screens.Count == 0)
        {
            _pausedBefore = g.Paused;
            // The ship does not fly on while nobody steers it. Autopilots go on.
            if (g.Crew is { Pilot: true } && g.Mode == "flight") g.Get<Flight>("flight")?.Brake();
            g.Input.Enabled = false;
            g.Input.ReleaseAll();
        }
        _screens.Add(screen);
        SyncPause();
    }

    /// <summary>Returns false if the screen was not open.</summary>
    public bool Pop(IScreen screen)
    {
        if (!_screens.Remove(screen)) return false;
        screen.Closed();
        SyncPause();
        if (_screens.Count == 0) g.Input.Enabled = true;
        return true;
    }

    private void SyncPause()
    {
        // With a crew the others fly on.
        var paused = g.Crew is null && (_screens.Count > 0 ? Covered : _pausedBefore);
        if (paused == g.Paused) return;
        g.Paused = paused;
        g.Events.Emit("paused", paused);
    }

    // ---------- Frame ----------

    /// <summary>The window has the keyboard.</summary>
    public bool WindowFocused { get; set; } = true;
    /// <summary>For tests that play without a captured mouse.</summary>
    public bool NeverAskForMouse { get; set; }

    /// <param name="dt">Game time, 0 in the pause.</param>
    /// <param name="real">Time since the last frame, at most 0.1 s.</param>
    public void Update(double dt, double real)
    {
        var step = dt > 0 ? dt : real;
        Clock += step;
        if (_fader is { } f)
        {
            f.T += step / f.Duration;
            var k = Math.Min(1, f.T);
            g.Pipeline.Fade = f.From + (f.To - f.From) * k * k * (3 - 2 * k);
            if (k >= 1)
            {
                _fader = null;
                f.Done.Resolve();
            }
        }
        AskForMouse(real);
    }

    /// <summary>Without the mouse the ship cannot be steered: ask for a click after a while.</summary>
    private void AskForMouse(double real)
    {
        var needed = Playing && !MenuOpen && !g.Input.Locked && g.Input.Enabled && g.Input.PadIdle > 4 && g.Get<Story.Bot>("bot") is not { Stopped: false };
        _freeTime = needed ? _freeTime + real : 0;
        // With a crew the pause menu does not open by itself when the mouse is lost: this line stands in for it.
        var ask = _freeTime > (g.Crew is null ? 1.6 : 0.25) && WindowFocused && !NeverAskForMouse;
        if (ask == _asking) return;
        _asking = ask;
        if (ask && g.Crew is not null) Prompt("ui:maus", Loc.L("Klicken zum Weiterspielen   ·   Esc: Menü", "Click to continue   ·   Esc: menu"));
        else if (ask) Prompt("ui:maus", Loc.L("Maus übernehmen", "Capture mouse"), new PromptOpts(Loc.L("Klick ins Bild", "Click the view")));
        else Prompt("ui:maus", null);
    }

    /// <summary>After all systems: takes away what is over.</summary>
    public void Late()
    {
        while (_pages.Count > 0 && Clock > _pages[0].Until) _pages.RemoveAt(0);
        Spoken = _pages.Count > 0 ? _pages[0].Text : null;
        if (_titleDone is { } title && Clock > _titleUntil)
        {
            _titleDone = null;
            title.Resolve();
        }
        for (var i = _notes.Count - 1; i >= 0; i--)
        {
            var n = _notes[i];
            n.Leaving = Clock > n.Until;
            if (Clock <= n.Until + NoteFade) continue;
            _notes.RemoveAt(i);
            NoteVersion++;
        }
    }
}
