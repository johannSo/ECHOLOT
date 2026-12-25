using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.Ui;
using Echolot.Game.AudioOut;
using Echolot.Game.Render;
using Echolot.Game.Ui;
using Godot;

namespace Echolot.Game;

/// <summary>
/// One run of the game with all systems, picture, interface and input. "To the main menu" drops the session and builds a
/// new one, as the browser version loads its page again: nothing of the old game can remain.
/// </summary>
public sealed partial class GameSession : Node
{
    /// <summary>Longest time a frame may simulate, so that a hitch does not throw the ship through the ground.</summary>
    private const double LongestStep = 0.1, ShortestStep = 0.0005;

    private InputBridge _bridge = null!;
    private bool _loaded;

    public GameCore G { get; private set; } = null!;
    public StorySystem Story { get; private set; } = null!;
    public GameUi Ui { get; private set; } = null!;
    public RenderHost Host { get; private set; } = null!;
    /// <summary>Frames are stepped by somebody else (tests).</summary>
    public bool Manual { get; init; }
    public required IStorage Storage { get; init; }
    public uint Seed { get; init; } = (uint)System.Random.Shared.Next();
    /// <summary>The player wants to go back to the main menu, or out of the program.</summary>
    public required Action Leave { get; init; }
    public required Action Quit { get; init; }

    public override void _Ready()
    {
        Loc.Lang = Loc.Parse(Storage.Get(Settings.LangKey), OS.GetLocaleLanguage() == "de" ? Lang.De : Lang.En);
        G = new GameCore(Storage, Seed) { Warn = (text, error) => GD.PushWarning($"{text}: {error}") };
        Host = Main.BuildPicture(this, G);

        // The order of src/main.ts. Pictures belong to BuildPicture; what is missing follows in phases C and D.
        G.Add(new Cruise(G));
        G.Add(new Guide(G)); // before everything that moves
        G.Add(new Flight(G));
        G.Add(new Eva(G));
        Main.AddPictureSystems(this, G, Host);
        var voice = G.Add(new VoicePlayer(G));
        AddChild(voice);
        var interact = G.Add(new Interact(G));
        G.Add(new Scan(G));
        var receiver = G.Add(new Receiver(G));
        G.Add(new Logbook(G));
        Story = G.Add(new StorySystem(G)); // the story comes last …
        Ui = G.Add(new GameUi(G, Sources(interact, receiver), Actions())); // … except for the interface
        Ui.Opening = () => Story is { Step: "m0", Stage.Id: "boot" };
        AddChild(Ui);
        _bridge = new InputBridge(G, Ui);
        AddChild(_bridge);
        _ = Load();
    }

    private async GameTask Load()
    {
        await G.Init();
        _loaded = true;
        Ui.OpenMainMenu();
    }

    /// <summary>All systems have loaded.</summary>
    public bool Loaded => _loaded;

    private HudSources Sources(Interact interact, Receiver receiver) => new()
    {
        Nav = () => Story.Nav,
        Using = () => interact.Current?.Pos(),
        Listener = new ListenerSource
        {
            Shown = () => receiver.Shown,
            Level = () => receiver.Level,
            Wave = receiver.Wave,
            Bearing = () => (receiver.Source ?? receiver.Ambient) is { Omni: false } source ? source.Pos() : null,
        },
    };

    private MenuActions Actions() => new()
    {
        Saved = () => Story.HasSave() is { } s ? new SaveSummary(s.Title, s.Date, s.Done) : null,
        NewGame = () =>
        {
            Story.NewGame();
            return GameTask.Completed;
        },
        Continue = () => Story.ContinueGame(),
        Autosave = Save,
        LeaveGame = Leave,
        Quit = Quit,
    };

    /// <summary>Saves a running game; does nothing in the main menu.</summary>
    public void Save()
    {
        if (Story.Running || Story.Done) Story.Autosave();
    }

    public override void _Process(double delta)
    {
        if (!Manual) Step(delta);
    }

    public void Step(double delta)
    {
        _bridge.Poll();
        G.Step(Math.Clamp(delta, ShortestStep, LongestStep));
    }
}
