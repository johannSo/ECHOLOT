using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Ui;
using Echolot.Core.Story;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>Port of src/ui/menus.ts: main menu, pause, settings, controls and sources. The texts are in <see cref="MenuTexts"/>.</summary>
public sealed partial class Menus(GameCore g, GameUi ui, MenuFlow flow, MenuActions actions)
{
    private Shell? _main;
    private Boarding? _boarding;

    private static string L(string de, string en) => Loc.L(de, en);

    // ---------- Main menu ----------

    /// <summary>Opens the main menu over the title picture.</summary>
    public void MainMenu(string? open = null)
    {
        flow.ToMenu();
        var shell = new Shell(title: true) { Foot = L("Am besten mit Kopfhörern und im Vollbild", "Best with headphones and in full screen") };
        var save = actions.Saved();
        shell.SetItems(MenuTexts.Main(save).Select(e => Item(e, e.Id switch
        {
            "continue" => () => Begin(actions.Continue),
            "new" when save is null => () => Begin(actions.NewGame),
            "new" => () => Ask(shell, MenuTexts.NewJourney(save), () => Begin(actions.NewGame)),
            "crew" => () => FlyTogether(shell),
            "free" when save?.Done == true => () => Begin(actions.Continue),
            "free" => () => Ask(shell, MenuTexts.FreeFlight(save), () => Begin(actions.FreeFlight)),
            "settings" => () => shell.ShowPane(SettingsPane(false)),
            "controls" => () => shell.ShowPane(ControlsPane()),
            "credits" => () => shell.ShowPane(SourcesPane()),
            "quit" => () => actions.Quit?.Invoke(),
            _ => throw new InvalidOperationException(e.Id),
        })), LanguageRow(false));
        _main = shell;
        ui.Push(shell);
        if (open is not null) shell.Choose(open);
    }

    /// <summary>
    /// Right after the main menu has opened: whoever has cast off alone in the lobby begins the normal journey, and whoever was aboard a
    /// ship goes back to it. (arrive() in src/ui/menus.ts.)
    /// </summary>
    public void Arrive()
    {
        if (_main is not { } shell || g.Crew is not null) return;
        if (actions.Memory.Alone is { } alone)
        {
            actions.Memory.Alone = null;
            shell.Choose(alone == Solo.New ? "new" : "continue");
        }
        else if (actions.Memory.Berth is not null) shell.Choose("crew");
    }

    /// <summary>How to get aboard a ship. For tests also before the page has been opened.</summary>
    public Boarding Boarding
    {
        get
        {
            if (_boarding is not null) return _boarding;
            _boarding = new Boarding(g, actions.Memory, actions.OpenNet);
            _boarding.Aboard += crew =>
            {
                crew.Left = () =>
                {
                    actions.Memory.Close();
                    g.Pipeline.Fade = 0;
                    ui.PopAll();
                    actions.LeaveGame?.Invoke();
                };
                ui.PopAll();
                ui.Push(new LobbyScreen(ui, new LobbyModel(g, _boarding, actions.Memory)));
            };
            return _boarding;
        }
    }

    /// <summary>Page "Fly together".</summary>
    private void FlyTogether(Shell shell)
    {
        var boarding = Boarding;
        var block = new BoardingBlock(boarding, () => g.Input.OnPad);
        Pane pane = null!;
        var fresh = false;
        void Changed() => fresh = true;
        void Wants(TextInput field) => pane.Go(block.Of(field));
        boarding.Changed += Changed;
        boarding.Wants += Wants;
        pane = new Pane(CrewTexts.Title, wide: true)
        {
            Ticked = () =>
            {
                boarding.Tick();
                if (!fresh) return;
                fresh = false;
                pane.Refit(static () => { });
            },
            Left = () =>
            {
                boarding.Changed -= Changed;
                boarding.Wants -= Wants;
                boarding.Close();
            },
        };
        pane.Add(block);
        block.Next = pane.Go;
        shell.ShowPane(pane);
        boarding.Begin();
        pane.Go(block.First);
    }

    /// <summary>Leaves the ship; the journey stays with the others and in the own save.</summary>
    private void LeaveShip()
    {
        actions.Memory.Forget();
        g.Crew?.Leave();
    }

    private static MenuItem Item(MenuEntry e, Action go) => new(e.Id, e.Label, go, e.Hint, Disabled: e.Disabled);

    private static void Ask(Shell shell, Question q, Action yes)
    {
        var pane = new Pane(q.Title).Text(q.Text).Buttons(
            new UiButton(UiButton.Look.Go, q.Yes, yes),
            new UiButton(UiButton.Look.Plain, MenuTexts.Cancel, () => shell.ShowPane(null)));
        shell.ShowPane(pane);
        pane.Enter();
    }

    private void Begin(Func<GameTask>? start)
    {
        if (flow.Leaving) return;
        // Alone no port stays open, even if this game still has a berth in a ship at home.
        actions.Memory.Close(forGood: true);
        // At once, as in the browser version: no mouse pointer over the first picture, and nobody has to click before steering.
        ui.CaptureMouse?.Invoke(true);
        _ = flow.Leave(start, ui.PopAll);
    }

    public void Tick(float real)
    {
        if (flow.Leaving && _main is { } menu && GodotObject.IsInstanceValid(menu)) menu.Presence = Mathf.Max(0, menu.Presence - real / 0.9f);
    }

    // ---------- Pause ----------

    /// <param name="open">"controls" or "settings": begins with this page.</param>
    public void Pause(string? open = null)
    {
        var shell = new Shell(title: false) { Heading = g.Crew is null ? MenuTexts.Paused : MenuTexts.Menu, HeadingLines = MenuTexts.PauseLines(g), HelpCloses = open == "controls" };
        var entries = MenuTexts.Pause(g.Mode, g.Crew is not null);

        Action Instead(Action next) => () =>
        {
            ui.Pop(shell, false);
            next();
        };

        shell.SetItems(entries.Select(e => Item(e, e.Id switch
        {
            "resume" => () => ui.Pop(shell),
            "map" => Instead(ui.OpenMap),
            "log" => Instead(() => ui.OpenLog()),
            "photo" => Instead(ui.OpenPhoto),
            "settings" => () => shell.ShowPane(SettingsPane(true)),
            "controls" => () => shell.ShowPane(ControlsPane()),
            "menu" => () => Ask(shell, MenuTexts.Interrupt("menu"), BackToMain),
            "crew" => () => ShowCrew(shell, g.Crew!),
            "leave" => () => Ask(shell, CrewPage.Leaving(g.Crew!, Boarding.Carries), LeaveShip),
            "quit" => () => Ask(shell, g.Crew is { } crew ? MenuTexts.QuitCrew(crew, Boarding.Carries) : MenuTexts.Interrupt("quit"), () =>
            {
                actions.Autosave?.Invoke();
                actions.Quit?.Invoke();
            }),
            _ => throw new InvalidOperationException(e.Id),
        })), select: Math.Max(0, entries.FindIndex(e => e.Id == open)));
        ui.Push(shell);
        if (open is not null) shell.Choose(open);
    }

    /// <summary>Page "Crew": who sits where, code, switches and removing.</summary>
    private void ShowCrew(Shell shell, ICrew crew)
    {
        var page = new CrewPage(crew, Boarding);
        page.Refresh();
        var seen = page.Version;
        CrewPageBlock block = null!;
        Pane pane = null!;
        pane = new Pane(CrewPage.Title)
        {
            Ticked = () =>
            {
                page.Refresh();
                if (page.Version == seen) return;
                seen = page.Version;
                pane.Refit(block.TakeOver);
            },
        };
        block = new CrewPageBlock(page, change => pane.Refit(change));
        block.TakeOver();
        pane.Add(block);
        shell.ShowPane(pane);
    }

    private void EndCrew(ICrew crew)
    {
        var page = CrewEnd.Of(g, crew);
        EndShell shell = null!;
        shell = new EndShell(() => ui.Pop(shell)) { Heading = MenuTexts.Home, HeadingLines = [MenuTexts.HomeLine(g.World.Jd)] };
        shell.SetItems(CrewEnd.Entries().Select(e => Item(e, e.Id == "free" ? () => ui.Pop(shell) : LeaveShip)));
        ui.Push(shell);
        var people = new PeopleBlock();
        people.Show([.. page.Hands.Select(h => new PeopleBlock.Row(h.Color, h.Name, "", h.Wanted))]);
        var pane = new Pane(page.Title).Add(people);
        if (page.Facts.Count > 0) pane.Add(new FactsBlock(page.Facts, column: true));
        shell.ShowPane(pane.Text(page.Text));
    }

    /// <summary>The last page after the credits: port of endScreen() in src/ui/credits.ts.</summary>
    public void End()
    {
        if (g.Crew is { } crew)
        {
            EndCrew(crew);
            return;
        }
        var log = g.Get<Logbook>("log");
        var story = g.Get<StorySystem>("story");
        var branch = (string?)story?.Flags["branch"];
        var (title, text, facts) = MenuTexts.EndPage(g.World.Jd, story?.PlayTime ?? 0, log?.Count ?? 0, log?.Entries.Count ?? 0, branch is null ? null : branch == "answer");
        EndShell shell = null!;
        shell = new EndShell(() => ui.Pop(shell)) { Heading = MenuTexts.Home, HeadingLines = [MenuTexts.HomeLine(g.World.Jd)] };
        shell.SetItems(MenuTexts.End().Select(e => Item(e, e.Id == "free" ? () => ui.Pop(shell) : BackToMain)));
        ui.Push(shell);
        shell.ShowPane(new Pane(title).Text(text).Add(new FactsBlock([.. facts.Select(f => new LogFact(f.Label, f.Value))], column: true)));
    }

    /// <summary>The game goes on behind the last page, and Esc leads back into it.</summary>
    private sealed partial class EndShell(Action free) : Shell(title: false)
    {
        public override bool Pauses => false;

        public override bool Back()
        {
            free();
            return true;
        }
    }

    /// <summary>Saves, leaves the game and shows the main menu. The browser version loaded its page anew here.</summary>
    public void BackToMain()
    {
        actions.Autosave?.Invoke();
        ui.PopAll();
        actions.LeaveGame?.Invoke();
        g.Pipeline.Fade = 1;
        MainMenu();
    }

    // ---------- Settings ----------

    private SegmentRow LanguageRow(bool inGame) => new(["Deutsch", "English"], Loc.En ? 1 : 0, i =>
    {
        // Only after this key press or click has been dealt with: the menu it came from is replaced.
        Callable.From(() => SetLanguage(i == 1 ? Lang.En : Lang.De, inGame)).CallDeferred();
    });

    public void SetLanguage(Lang language, bool inGame)
    {
        if (language == Loc.Lang) return;
        // The story has its texts from the old language; so the way leads over the main menu, as in the browser version.
        if (inGame && g.Crew is null) actions.Autosave?.Invoke();
        var open = _main is not null && GodotObject.IsInstanceValid(_main) && _main.Open is not null ? _main.CurrentId : null;
        Loc.Lang = language;
        Settings.StoreLanguage(g.Storage);
        ui.PopAll();
        ui.Relabel();
        if (ui.Booting && _main is null) return;
        if (g.Crew is { } crew)
        {
            // Says goodbye and comes back aboard by itself: the berth stays.
            crew.Leave();
            return;
        }
        if (inGame)
        {
            actions.LeaveGame?.Invoke();
            g.Pipeline.Fade = 1;
        }
        MainMenu(inGame ? null : open);
    }

    private Pane SettingsPane(bool inGame)
    {
        var de = g.Crew is null ? "Das Spiel kehrt ins Hauptmenü zurück. Über „Fortsetzen“ geht es am letzten Speicherpunkt weiter." : "Das Spiel lädt neu. Danach bist du von selbst wieder an Bord.";
        var en = g.Crew is null ? "The game returns to the main menu. “Continue” takes you on from the last save point." : "The game reloads and brings you straight back aboard.";
        // Whoever changes the language reads the other one: the note stands there in both.
        string[] note = inGame ? [L(de, en), L(en, de)] : [];
        var pane = new Pane(L("Einstellungen", "Settings")).Add(new SettingBlock("Sprache / Language", LanguageRow(inGame), note));
        foreach (var group in (SettingGroup[])[.. SettingsPage.Groups(g.Settings, ui.ApplySettings), SettingsPage.Together(g.Settings, () => g.Settings.Store(g.Storage))])
        {
            pane.Heading(group.Title);
            foreach (var row in group.Rows) pane.Add(SettingBlock.For(row));
        }
        return pane.Buttons(new UiButton(UiButton.Look.Plain, SettingsPage.FullScreen, () => ui.FullScreen = !ui.FullScreen));
    }

    private Pane ControlsPane() => new Pane(L("Steuerung", "Controls"), wide: true).Add(new KeysBlock([.. g.Crew is null ? Controls.All : Controls.AllOfCrew])).Text(Controls.Footer);

    private static Pane SourcesPane()
    {
        var pane = new Pane(CreditsText.Title);
        foreach (var block in SourcesBlock.Of(CreditsText.Sources())) pane.Add(block);
        return pane;
    }
}
