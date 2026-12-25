using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Audio;
using Echolot.Core.Game;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// A person at the keyboard, with real key events: changes the language in the main menu, begins a journey, hears the voice in
/// the new language, minimises the window, stops the game in the middle of a line, goes on, leaves to the main menu and continues
/// there. The disk refuses to save the settings meanwhile, which must not matter.
/// </summary>
public sealed class KeysPlayTheMenus : PlayedSession
{
    private const double Dt = 1 / 30.0;

    /// <summary>Keeps the save game, but nothing else.</summary>
    private sealed class StubbornStorage : IStorage
    {
        private readonly MemoryStorage _saves = new();
        public string? Get(string key) => _saves.Get(key);

        public void Set(string key, string value)
        {
            if (key != SaveGame.Key) throw new UnauthorizedAccessException(key);
            _saves.Set(key, value);
        }

        public void Remove(string key) => _saves.Remove(key);
    }

    private readonly StubbornStorage _storage = new();
    private bool _left;
    /// <summary>What the interface wants of the mouse; the window of a check has no focus and could not take it.</summary>
    private bool _mouse;

    private GameCore G => Session.G;

    protected override async Task Play()
    {
        await Open();
        var other = Loc.En ? Lang.De : Lang.En;
        // Below the last entry lies the choice of language.
        await Tap(Key.Up);
        await Tap(other == Lang.En ? Key.Right : Key.Left);
        await Tap(Key.Enter);
        await Steps(3);
        Expect(Loc.Lang == other, "the language has not changed");

        // The menu is a new one now, with the first entry marked.
        await Tap(Key.Enter);
        Expect(_mouse, "the mouse is not taken when the journey begins");
        await Until(() => G.Mode == "flight", "the journey");
        Expect(_mouse, "the mouse was given back before the journey began");
        await Until(() => Audio.IsVoicePlaying, "the first line");
        var index = Assets.ReadJson(Loc.L("voice/", "voice-en/") + "index.json");
        Near((double)index["m0_01"]!["duration"]!, Audio.VoiceDuration("m0_01"), 0.001, "length of the first line in the new language");

        await Minimise();

        await Tap(Key.Escape);
        Expect(G.Paused && !Audio.IsVoicePlaying, "the pause does not stop the voice");
        Expect(!_mouse, "the menu lacks the mouse");
        var subtitle = Session.Ui.State.Talking;
        await Steps(60);
        Expect(subtitle && Session.Ui.State.Talking, "the subtitle ran on in the pause");
        await Tap(Key.Escape);
        Expect(!G.Paused && Audio.IsVoicePlaying, "the voice does not go on after the pause");
        Expect(_mouse, "the mouse is not taken after the pause");

        // Esc leads back out of a question, and then out of the menu.
        await Tap(Key.Escape);
        await Tap(Key.Up); // from the first entry to the last: quit
        await Tap(Key.Up);
        await Tap(Key.Enter);
        await Tap(Key.Escape);
        Expect(Session.Ui.MenuOpen, "Esc in a question closes the whole menu");
        await Tap(Key.Escape);
        Expect(!Session.Ui.MenuOpen && !G.Paused, "Esc does not lead out of the pause");

        await Tap(Key.Escape);
        await Tap(Key.Up);
        await Tap(Key.Up);
        await Tap(Key.Enter); // to main menu
        await Tap(Key.Enter); // yes
        await Steps(3);
        Expect(_left, "the way to the main menu");
        Session.QueueFree();
        await Open();
        await Tap(Key.Enter);
        await Until(() => Session.Story.Running && G.Mode == "flight", "the continued journey");
        Expect(Session.Story is { Step: "m0", Stage.Id: "boot" }, $"continued at {Session.Story.Step}/{Session.Story.Stage?.Id}");
        foreach (var failure in Session.Failures) Fail(failure);
        Session.QueueFree();
        await NextFrame(2);
    }

    /// <summary>Behind a closed window game and sound stand still, and both go on in the middle of the line.</summary>
    private async Task Minimise()
    {
        _unseen = true;
        await Frames(15);
        var (time, sound) = (G.Time, Audio.Now);
        await Frames(15);
        Expect(!Audio.Running && Audio.Now == sound, "the sound goes on behind a closed window");
        Expect(G.Time == time, "the game goes on behind a closed window");
        _unseen = false;
        await Frames(15);
        Expect(Audio.Running && Audio.Now > sound && G.Time > time, "game and sound do not come back with the window");
        Expect(Audio.IsVoicePlaying, "the line does not go on when the window is back");

        async Task Frames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                await NextFrame();
                Session.Frame(Dt);
            }
        }
    }

    private bool _unseen;

    private IAudioEngine Audio => G.Get<Sound>("sound")!.Engine;

    private async Task Open()
    {
        _left = false;
        Session = new GameSession { Name = "Session", Storage = _storage, Seed = 1, Manual = true, Unseen = () => _unseen, Leave = () => _left = true, Quit = () => Fail("the program was to end") };
        Root.AddChild(Session);
        await Until(() => Session.Loaded, "loading", 60);
        Session.Ui.CaptureMouse = on => _mouse = on;
        Session.Ui.OpenMainMenu();
        await Steps(3);
    }

    protected override async Task Steps(int count)
    {
        for (var i = 0; i < count; i++)
        {
            await Root.ToSignal(Root.GetTree(), SceneTree.SignalName.ProcessFrame);
            Session.Step(Dt);
        }
    }
}
