using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Game.Dev;
using Echolot.Game.Ui;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// The way from "Fly together" to casting off without a mouse, once with the keyboard and once with the gamepad, on which nobody can
/// type: name, way, opening, joining with a code, card, ready, cast off. Then the page of the crew under way.
/// </summary>
public sealed class Ui_KeyboardCrew : Check
{
    private const int A = 0, B = 1, Up = 12, Down = 13, Left = 14, Right = 15;
    private UiBench _bench = null!;
    private HudLab Lab => _bench.Lab;
    private GameUi Ui => _bench.Ui;
    private GameCore G => _bench.Lab.Game;
    private Boarding Page => Ui.Boarding;
    private LobbyModel Lobby => ((LobbyScreen)Ui.TopScreen!).Model;

    protected override async Task Run()
    {
        try
        {
            _bench = new UiBench(Root, 1280, 720);
            Open();
            Refusals();
            Join();
            OpenWithPad();
            JoinWithPad();
            UnderWay();
        }
        finally
        {
            _bench.Close();
        }
        await NextFrame();
    }

    private void Set(string state)
    {
        Lab.Set(state);
        _bench.Frames(20);
    }

    private void Keys(params string[] names)
    {
        foreach (var name in names)
        {
            Lab.Keys(name);
            _bench.Frames(1);
        }
    }

    private void Type(string text)
    {
        foreach (var c in text)
        {
            var key = OS.FindKeycodeFromString(char.ToUpperInvariant(c).ToString());
            foreach (var down in (bool[])[true, false])
                Lab.Send(new InputEventKey { PhysicalKeycode = key, Keycode = key, Unicode = c, Pressed = down });
            _bench.Frames(1);
        }
    }

    private void Hold(int button, int times = 1)
    {
        for (var i = 0; i < times; i++)
        {
            G.Input.Pad.Buttons[button] = 1;
            _bench.Frames(1);
            G.Input.Pad.Buttons[button] = 0;
            _bench.Frames(1);
        }
    }

    /// <summary>Goes on until done says so, with a limit.</summary>
    private void Until(Func<bool> done, Action step, string what)
    {
        for (var i = 0; i < 30 && !done(); i++) step();
        Expect(done(), what);
    }

    private void InLobby(string who)
    {
        _bench.Frames(60);
        Expect(Ui.TopScreen is LobbyScreen, $"{who}: not in the lobby but {Ui.TopScreen?.GetType().Name}; {Page.Notice.Say}");
    }

    // ---------- Keyboard ----------

    private void Open()
    {
        Set("togetherhub");
        var menu = (Shell)Ui.TopScreen!;
        Until(() => menu.CurrentId == "crew", () => Keys("ArrowDown"), "the arrows do not lead to \"Fly together\"");
        Keys("Enter");
        // Without a name the keys are in its line at once; letters that open screens in the game are letters here.
        Type("Mjp");
        Expect(Page.Name.Text == "Mjp" && Ui.State.Screens.Count == 1, $"the name is \"{Page.Name.Text}\"");
        Keys("Backspace");
        Expect(Page.Name.Text == "Mj", "the last letter cannot be deleted");
        Keys("Enter", "Enter");
        InLobby("opening");
        if (Ui.TopScreen is not LobbyScreen) return;
        Lab.JoinLobby();
        _bench.Frames(60);
        Expect(G.Crew!.Members.Count == 3, $"{G.Crew.Members.Count} aboard");
        Expect(G.Crew.My is { Picked: true, Who: Who.Mika }, "whoever opens the ship is not Mika");
        var before = G.Crew.Lobby.Locked;
        Until(() => G.Crew.My.Who != Who.Mika, () => Keys("ArrowDown", "Enter"), "no other card can be chosen with the keys");
        Until(() => G.Crew.Lobby.Locked != before, () => Keys("ArrowDown", "Enter"), "the ship cannot be locked with the keys");
        _bench.Frames(30);
        Lab.ReadyAll();
        _bench.Frames(60);
        Expect(!Lobby.Go.Disabled, "all are ready, but the ship cannot cast off: " + Lobby.Notice.Say);
        Until(() => G.Crew.Lobby.Started, () => Keys("ArrowDown", "Enter"), $"casting off cannot be reached with the keys: {G.Crew.Lobby.Started}, {Lobby.Go}, {Lobby.Notice}, on {((LobbyScreen)Ui.TopScreen!).Current}");
        _bench.Frames(120);
        Expect(G.Mode == "flight" && !Ui.MenuOpen, $"after casting off: mode {G.Mode}, menu open {Ui.MenuOpen}");
        Expect(G.Get<Flight>("flight")!.Cam == "cockpit", $"the journey begins in the view \"{G.Get<Flight>("flight")!.Cam}\"");
    }

    private void Refusals()
    {
        Set("menu");
        var menu = (Shell)Ui.TopScreen!;
        Until(() => menu.CurrentId == "crew", () => Keys("ArrowDown"), "the arrows do not lead to \"Fly together\"");
        Keys("Enter");
        Type("Mia");
        // Without a relay: the page says so, and its button for "at home" can be reached.
        Keys("Enter", "Enter");
        _bench.Frames(5);
        Expect(Page.Stopped == Stop.NotSetUp && Page.OffersHome, $"without a relay: {Page.Stopped}, {Page.Notice.Say}");
        // Past the code and "go aboard".
        Keys("ArrowDown", "ArrowDown", "ArrowDown", "Enter");
        Expect(Page.AtHome, $"\"Play at home\" cannot be reached with the keys: {Page.OffersHome}, {Page.Notice.Say}");
        Keys("Escape");
        Expect(menu.Open is null, "Esc does not close the page");
    }

    private void Join()
    {
        Set("togetherfriend");
        Until(() => Page.Code.Text.Length > 0, () =>
        {
            Keys("ArrowDown");
            Type("krmrn");
        }, "the code cannot be typed");
        Expect(Page.Code.Text == "KRMRN", $"the code is {Page.Code.Text}");
        Keys("Enter");
        InLobby("joining");
        if (Ui.TopScreen is not LobbyScreen) return;
        Keys("Enter");
        _bench.Frames(5);
        Expect(G.Crew!.My.Picked, "the keys are not on a free card");
        _bench.Frames(20);
        Keys("Enter");
        Expect(G.Crew.My.Ready, "after the card the keys are not on \"ready\"");
        Keys("Escape", "Enter");
        _bench.Frames(20);
        Expect(G.Crew is null || Ui.TopScreen is not LobbyScreen || Lab.Asked.Contains("leave"), "the lobby cannot be left with the keys");
    }

    // ---------- Gamepad ----------

    private void OpenWithPad()
    {
        Set("togetherhub");
        G.Input.Pad.Connected = true;
        _bench.Frames(1);
        var menu = (Shell)Ui.TopScreen!;
        Until(() => menu.CurrentId == "crew", () => Hold(Down), "the d-pad does not lead to \"Fly together\"");
        Hold(A);
        Until(() => Ui.TopScreen is LobbyScreen, () =>
        {
            Hold(Down);
            Hold(A);
            _bench.Frames(20);
        }, "a ship cannot be opened with the gamepad: " + Page.Notice.Say);
        if (Ui.TopScreen is not LobbyScreen) return;
        Expect(G.Crew!.My.Name.Length > 0, "nobody without a keyboard gets a name");
        Until(() => G.Crew.My.Who != Who.Mika, () =>
        {
            Hold(Down);
            Hold(A);
        }, "no other card can be chosen with the gamepad");
    }

    private void JoinWithPad()
    {
        Set("togetherfriend");
        G.Input.Pad.Connected = true;
        _bench.Frames(1);
        // A opens the line, up and down turn a letter, right goes on.
        // The keys are on the name; then come the way, opening and the code.
        Hold(Down, 3);
        Hold(A);
        Expect(Page.Code.Dialing, "the code cannot be entered with the gamepad");
        foreach (var c in "KRMRN")
        {
            Until(() => Page.Code.Text.Length > Page.Code.Caret && Page.Code.Text[Page.Code.Caret] == c, () => Hold(Up), $"{c} cannot be dialled: {Page.Code.Text}");
            Hold(Right);
        }
        Hold(A);
        Expect(!Page.Code.Dialing && Page.Code.Text == "KRMRN", $"dialled: {Page.Code.Text}");
        Until(() => G.Crew is not null, () =>
        {
            Hold(Down);
            Hold(A);
            _bench.Frames(20);
        }, "joining does not work with the gamepad: " + Page.Notice.Say);
        InLobby("joining with the gamepad");
        if (Ui.TopScreen is not LobbyScreen) return;
        Hold(A);
        _bench.Frames(20);
        Hold(A);
        Expect(G.Crew!.My is { Picked: true, Ready: true }, "card and \"ready\" are not two presses of A");
        Hold(Left);
        Hold(B);
    }

    // ---------- Under way ----------

    private void UnderWay()
    {
        Set("crewpage");
        var locked = G.Crew!.Lobby.Locked;
        Keys("ArrowRight");
        Until(() => G.Crew.Lobby.Locked != locked, () => Keys("ArrowDown", "Enter"), "the ship cannot be locked under way with the keys");
        Keys("Escape");
        Expect(Ui.MenuOpen, "Esc in the page closes the whole menu");

        // The page changes while the keys are on "Remove": they stay with this person.
        Set("crewpage");
        Keys("ArrowRight", "ArrowDown");
        var (stays, goes) = (G.Crew!.Members[1].Slot, G.Crew.Members[2].Slot);
        G.Crew.Lobby.Lock(!G.Crew.Lobby.Locked);
        _bench.Frames(20);
        Keys("Enter");
        _bench.Frames(60);
        Expect(G.Crew.Members.Any(m => m.Slot == stays) && G.Crew.Members.All(m => m.Slot != goes), "the wrong person has been removed: " + string.Join(", ", G.Crew.Members.Select(m => m.Name)));

        // The switches of the host vanish while the keys are on the last one.
        Set("crewpage");
        Keys("ArrowRight", "ArrowUp");
        ((CrewSystem)G.Crew!).HandOver();
        _bench.Frames(60);
        Expect(!G.Crew.Host, "still the host");
        Keys("ArrowDown", "Escape");
        Expect(Ui.TopScreen is Shell { Open: null }, "the keys are lost once the host is somebody else");
    }
}
