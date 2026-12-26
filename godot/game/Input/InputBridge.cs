using Echolot.Core.Game;
using Echolot.Core.Ui;
using Echolot.Game.Ui;
using Godot;

namespace Echolot.Game;

/// <summary>
/// Turns events of Godot into <see cref="GameInput"/>: port of the listeners in src/core/input.ts. Add it to the tree and
/// call <see cref="Poll"/> before every GameCore.Step. Events that an open menu has used do not arrive here.
/// </summary>
public sealed partial class InputBridge : Node
{
    // Buttons of the standard layout of browsers, in the names of Godot. 6 and 7 are the triggers, which are axes here.
    private static readonly JoyButton[] Buttons =
    [
        JoyButton.A, JoyButton.B, JoyButton.X, JoyButton.Y, JoyButton.LeftShoulder, JoyButton.RightShoulder, JoyButton.Invalid, JoyButton.Invalid,
        JoyButton.Back, JoyButton.Start, JoyButton.LeftStick, JoyButton.RightStick, JoyButton.DpadUp, JoyButton.DpadDown, JoyButton.DpadLeft, JoyButton.DpadRight,
    ];
    private static readonly JoyAxis[] Axes = [JoyAxis.LeftX, JoyAxis.LeftY, JoyAxis.RightX, JoyAxis.RightY];

    private readonly GameCore g;
    private readonly GameUi _ui;
    private int _pad = -1;

    public InputBridge(GameCore game, GameUi ui)
    {
        g = game;
        _ui = ui;
        ui.CaptureMouse = Capture;
        KeyNames.Layout = KeyCodes.Label;
    }

    public override void _Ready()
    {
        Godot.Input.JoyConnectionChanged += PadChanged;
        FindPad();
    }

    public override void _ExitTree()
    {
        Godot.Input.JoyConnectionChanged -= PadChanged;
        Godot.Input.MouseMode = Godot.Input.MouseModeEnum.Visible;
    }

    // ---------- Mouse and keyboard ----------

    /// <summary>Hides the mouse and takes its movement for the game, or gives it back.</summary>
    public void Capture(bool on)
    {
        // Without the focus the system refuses; the interface then asks for a click.
        on &= GetWindow().HasFocus();
        Godot.Input.MouseMode = on ? Godot.Input.MouseModeEnum.Captured : Godot.Input.MouseModeEnum.Visible;
        g.Input.SetLocked(Godot.Input.MouseMode == Godot.Input.MouseModeEnum.Captured);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseMotion motion:
                g.Input.MouseMoved(motion.ScreenRelative.X, motion.ScreenRelative.Y);
                break;
            case InputEventMouseButton button:
                Click(button);
                break;
            case InputEventKey { Echo: false } key when KeyCodes.Of(key) is { Length: > 0 } code:
                if (key.Pressed) g.Input.KeyDown(code);
                else g.Input.KeyUp(code);
                break;
        }
    }

    private void Click(InputEventMouseButton e)
    {
        if (e.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            if (e.Pressed && g.Input.Locked) g.Input.Wheel += e.ButtonIndex == MouseButton.WheelDown ? 1 : -1;
            return;
        }
        var button = e.ButtonIndex switch { MouseButton.Left => 0, MouseButton.Middle => 1, MouseButton.Right => 2, _ => -1 };
        if (button < 0) return;
        // The click that takes the mouse is not yet one for the game.
        if (e.Pressed && !g.Input.Locked && _ui.State.Playing && !_ui.MenuOpen) Capture(true);
        else g.Input.MouseButton(button, e.Pressed);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMWindowFocusIn) _ui.State.WindowFocused = true;
        if (what != NotificationWMWindowFocusOut) return;
        _ui.State.WindowFocused = false;
        g.Input.ReleaseAll();
        Capture(false);
        // The others fly on: the game only asks for a click then (UiState).
        if (_ui.State.Playing && g.Crew is null) _ui.OpenPause();
    }

    // ---------- Gamepad ----------

    private void PadChanged(long device, bool connected) => FindPad();

    /// <summary>First gamepad with a known layout: wheels and pedals would only send nonsense.</summary>
    private void FindPad()
    {
        _pad = -1;
        foreach (var device in Godot.Input.GetConnectedJoypads())
        {
            if (!Godot.Input.IsJoyKnown(device)) continue;
            _pad = device;
            break;
        }
        var pad = g.Input.Pad;
        pad.Connected = _pad >= 0;
        if (pad.Connected) return;
        Array.Clear(pad.Axes);
        Array.Clear(pad.Buttons);
    }

    /// <summary>Reads the gamepad; before every step of the game.</summary>
    public void Poll()
    {
        if (_pad < 0) return;
        var pad = g.Input.Pad;
        for (var i = 0; i < Axes.Length; i++) pad.Axes[i] = Godot.Input.GetJoyAxis(_pad, Axes[i]);
        for (var i = 0; i < Buttons.Length; i++)
        {
            pad.Buttons[i] = i switch
            {
                6 => Math.Max(0, Godot.Input.GetJoyAxis(_pad, JoyAxis.TriggerLeft)),
                7 => Math.Max(0, Godot.Input.GetJoyAxis(_pad, JoyAxis.TriggerRight)),
                _ => Godot.Input.IsJoyButtonPressed(_pad, Buttons[i]) ? 1 : 0,
            };
        }
    }
}
