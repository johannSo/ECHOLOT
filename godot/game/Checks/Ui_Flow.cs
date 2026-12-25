using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Ui;
using Echolot.Game.Ui;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// The way of tests/ui-flow.mjs with real keys in a session that runs by itself: loading screen, main menu, new journey, map,
/// logbook, pause, a photo; then free exploration, main menu, continue.
/// </summary>
public sealed class Ui_Flow : PlayedSession
{
    private readonly MemoryStorage _storage = new();
    private bool _left;

    private GameUi Ui => Session.Ui;
    private GameCore G => Session.G;

    protected override async Task Play()
    {
        var folder = System.IO.Path.Combine(OS.GetUserDataDir(), "check-photo");
        if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
        PhotoScreen.Folder = folder;
        try
        {
            new Settings { Quality = "niedrig", Resolution = 0.5 }.Store(_storage);
            await Open();
            Expect(Ui.TopScreen is Shell { CurrentId: "new" }, "without a saved game the menu begins with a new journey");
            await Choose("new");
            await Until(() => G.Mode != "menu" && Ui.State.Playing, "the new journey", 90);
            await Steps(30);
            await Toggle(Key.M, Key.M, typeof(MapScreen));
            await Toggle(Key.J, Key.Escape, typeof(LogScreen));
            await Toggle(Key.Escape, Key.Escape, typeof(Shell));
            await Photo(folder);
            Expect(!Ui.MenuOpen && !G.Paused, "the game does not go on after the photo");
            await Leave();

            await Open();
            Expect(Ui.TopScreen is Shell { CurrentId: "continue" }, "with a saved game the menu begins with it");
            await Choose("free");
            await Tap(Key.Enter); // the question
            await Until(() => G.Mode != "menu" && Session.Story.Step == "free", "free exploration", 90);
            await Steps(60);
            await Leave();

            await Open();
            await Choose("continue");
            await Until(() => G.Mode != "menu", "the continued game", 90);
            Expect(Session.Story.Step == "free", $"continued at {Session.Story.Step}");
            foreach (var failure in Session.Failures) Fail(failure);
            Session.QueueFree();
            await NextFrame(2);
        }
        finally
        {
            PhotoScreen.Folder = null;
            if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
        }
    }

    private async Task Open()
    {
        _left = false;
        Session = new GameSession { Name = "Session", Storage = _storage, Seed = 1, Leave = () => _left = true, Quit = () => Fail("the program was to end") };
        Root.AddChild(Session);
        // The window of a check has no focus and could not hold the mouse.
        Ui.CaptureMouse = _ => { };
        Expect(Ui.Booting && Ui.MenuOpen, "no loading screen");
        double last = 0;
        await Until(() =>
        {
            if (Ui.Boot is not { } boot) return true;
            Expect(boot.Progress.Shown >= last, "the progress goes backwards");
            last = boot.Progress.Shown;
            return !Ui.Booting;
        }, "the main menu", 180);
        Expect(!Ui.Boot?.Failed ?? true, "the loading screen says that the start has failed");
        Expect(Session.Host.ReadyShare >= 1, $"the menu is shown with {Session.Host.ReadyShare:P0} of the picture");
        await Steps(5);
    }

    private async Task Choose(string id)
    {
        var menu = (Shell)Ui.TopScreen!;
        for (var i = 0; i < 12 && menu.CurrentId != id; i++) await Tap(Key.Down);
        Expect(menu.CurrentId == id, $"\"{id}\" cannot be reached");
        await Tap(Key.Enter);
    }

    private async Task Toggle(Key open, Key close, Type screen)
    {
        await Tap(open);
        Expect(Ui.TopScreen?.GetType() == screen && G.Paused, $"{open} opens {Ui.TopScreen?.GetType().Name ?? "nothing"}");
        await Tap(close);
        Expect(!Ui.MenuOpen && !G.Paused, $"{close} does not close {screen.Name}");
    }

    private async Task Photo(string folder)
    {
        await Tap(Key.P);
        Expect(Ui.TopScreen is PhotoScreen, "P does not open the photo mode");
        PhotoTaken? taken = null;
        G.Events.On<PhotoTaken>("photo", p => taken = p);
        // Three sliders, then the button.
        for (var i = 0; i < 4; i++) await Tap(Key.Tab);
        await Tap(Key.Enter);
        await Until(() => taken is not null, "the photo");
        var files = System.IO.Directory.GetFiles(folder);
        if (files.Length != 1) Fail($"{files.Length} photos");
        else
        {
            using var picture = Image.LoadFromFile(files[0]);
            var size = Root.GetViewport().GetVisibleRect().Size;
            Expect(picture.GetSize() == new Vector2I((int)size.X, (int)size.Y), $"the photo has {picture.GetSize()}, the window {size}");
            GD.Print($"{System.IO.Path.GetFileName(files[0])}: {picture.GetSize()}, {taken!.Size} bytes");
        }
        await Tap(Key.Escape);
    }

    private async Task Leave()
    {
        await Tap(Key.Escape);
        await Choose("menu");
        await Tap(Key.Enter);
        await Until(() => _left, "the way to the main menu");
        Session.QueueFree();
        await NextFrame(3);
    }

    protected override Task Steps(int count) => NextFrame(count);
}
