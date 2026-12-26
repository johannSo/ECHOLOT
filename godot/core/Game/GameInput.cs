namespace Echolot.Core.Game;

/// <summary>State of a gamepad with the standard layout of browsers: 4 axes, 16 buttons (6 and 7 are the triggers).</summary>
public sealed class PadState
{
    public bool Connected;
    public readonly double[] Axes = new double[4];
    public readonly double[] Buttons = new double[16];
}

/// <summary>
/// Port of src/core/input.ts: keyboard, mouse and gamepad as actions. The Godot side reports keys under the names that
/// browsers use for physical keys ("KeyW", "Mouse0"), so the bindings stay the same.
/// </summary>
public sealed class GameInput
{
    public static readonly IReadOnlyDictionary<string, string[]> Bindings = new Dictionary<string, string[]>
    {
        ["forward"] = ["KeyW", "ArrowUp"], ["back"] = ["KeyS", "ArrowDown"], ["left"] = ["KeyA", "ArrowLeft"], ["right"] = ["KeyD", "ArrowRight"],
        ["up"] = ["Space"], ["down"] = ["KeyC"], ["rollLeft"] = ["KeyQ"], ["rollRight"] = ["KeyE"],
        ["boost"] = ["ShiftLeft", "ShiftRight"], ["brake"] = ["KeyX"], ["interact"] = ["KeyF"], ["scan"] = ["KeyR", "Mouse0"],
        ["gear"] = ["KeyG"], ["lights"] = ["KeyL"], ["view"] = ["KeyV"], ["map"] = ["KeyM"], ["log"] = ["KeyJ", "Tab"], ["autoland"] = ["KeyB"], ["cruise"] = ["KeyT"],
        ["horizon"] = ["KeyH"], ["receiver"] = ["KeyN"], ["photo"] = ["KeyP"], ["visor"] = ["KeyO"], ["pause"] = ["Escape"], ["decouple"] = ["KeyZ"],
        ["help"] = ["F1"], ["skip"] = ["Enter"],
        // Only asked for in co-op.
        ["seat1"] = ["Digit1"], ["seat2"] = ["Digit2"], ["seat3"] = ["Digit3"], ["seat4"] = ["Digit4"], ["mark"] = ["KeyK", "Mouse1"], ["phrase"] = ["KeyU"], ["group"] = ["KeyI"],
    };

    private static readonly Dictionary<string, int> PadButtons = new()
    {
        ["interact"] = 0, ["skip"] = 1, ["scan"] = 2, ["view"] = 3, ["rollLeft"] = 4, ["rollRight"] = 5, ["boost"] = 10, ["brake"] = 11, ["map"] = 8,
        ["pause"] = 9, ["lights"] = 12, ["gear"] = 13, ["receiver"] = 14, ["autoland"] = 15,
        // Whoever reads it decides: brake at the controls, mark otherwise.
        ["mark"] = 11, ["up"] = 7, ["down"] = 6,
    };

    private const double TapTime = 0.35;

    private readonly HashSet<string> _down = [], _pressedKeys = [], _pressedVirtual = [], _taken = [];
    private readonly bool[] _padBefore = new bool[16];
    private double _backTime, _realTime, _padUsed = -1e9;
    private bool _tap;

    public double MouseDX, MouseDY, Wheel;
    /// <summary>The mouse is captured by the game.</summary>
    public bool Locked;
    public bool Enabled = true;
    public double Sensitivity = 1;
    public bool InvertY;
    /// <summary>Simulated input for tests, bot and autopilot: action to value.</summary>
    public readonly Dictionary<string, double> Virtual = [];
    /// <summary>Co-op: these actions do not count at the moment; Raw asks anyway.</summary>
    public readonly HashSet<string> Mute = [];
    /// <summary>Co-op: Back on the gamepad is the map when tapped and shouts when held.</summary>
    public bool Team;
    /// <summary>Co-op: the wheel of shouts is open, the view stands still.</summary>
    public bool Still;
    /// <summary>Filled by the Godot side before each frame.</summary>
    public readonly PadState Pad = new();

    /// <summary>The bound keys have changed state: called by the Godot side, without key repeats.</summary>
    public void KeyDown(string code)
    {
        _down.Add(code);
        _pressedKeys.Add(code);
    }

    public void KeyUp(string code) => _down.Remove(code);

    public void MouseMoved(double dx, double dy)
    {
        if (!Locked) return;
        MouseDX += dx;
        MouseDY += dy;
    }

    /// <summary>Button 0 left, 1 middle, 2 right.</summary>
    public void MouseButton(int button, bool down)
    {
        var code = button switch { 0 => "Mouse0", 1 => "Mouse1", _ => "Mouse2" };
        if (!down) _down.Remove(code);
        else if (Locked) KeyDown(code);
    }

    /// <summary>The right mouse button is held: the view moves freely, the ship does not turn.</summary>
    public bool RightMouse => _down.Contains("Mouse2");

    /// <summary>The window has lost the focus: nothing stays pressed.</summary>
    public void ReleaseAll() => _down.Clear();

    public void SetLocked(bool locked)
    {
        Locked = locked;
        if (locked) return;
        _down.Remove("Mouse0");
        _down.Remove("Mouse1");
        _down.Remove("Mouse2");
    }

    /// <summary>How far an action is pressed, 0…1.</summary>
    public double Held(string action) => Mute.Count > 0 && Mute.Contains(action) ? 0 : Raw(action);

    public double Raw(string action)
    {
        if (Virtual.TryGetValue(action, out var v) && v != 0) return v;
        if (!Enabled) return 0;
        if (Bindings.TryGetValue(action, out var keys)) foreach (var key in keys) if (_down.Contains(key)) return 1;
        return PadHeld(action);
    }

    public double Axis(string negative, string positive) => Held(positive) - Held(negative);

    /// <summary>Pressed in this frame.</summary>
    public bool Pressed(string action)
    {
        if (_taken.Contains(action)) return false;
        if (_pressedVirtual.Contains(action)) return true;
        if (!Enabled && action != "pause") return false;
        if (Bindings.TryGetValue(action, out var keys)) foreach (var key in keys) if (_pressedKeys.Contains(key)) return true;
        return PadPressed(action);
    }

    /// <summary>Simulates a press in this frame.</summary>
    public void Press(string action) => _pressedVirtual.Add(action);

    /// <summary>Uses up a press: whoever comes later in this frame does not see it.</summary>
    public void Take(string action) => _taken.Add(action);

    /// <summary>The gamepad was used last: hints name its buttons instead of keys.</summary>
    public bool OnPad => _realTime - _padUsed < 8;

    /// <summary>Seconds since the gamepad was used.</summary>
    public double PadIdle => _realTime - _padUsed;

    /// <summary>The player does something right now, with whatever device (co-op: who is away?).</summary>
    public bool Active
    {
        get
        {
            if (_down.Count > 0 || MouseDX != 0 || MouseDY != 0 || Wheel != 0 || _pressedVirtual.Count > 0 || _pressedKeys.Count > 0 || PadIdle < 0.3) return true;
            foreach (var v in Virtual.Values) if (v != 0) return true;
            return false;
        }
    }

    /// <summary>Any key or button has been pressed in this frame.</summary>
    public bool AnyPress
    {
        get
        {
            if (_pressedKeys.Count > 0) return true;
            if (Pad.Connected) for (var i = 0; i < 16; i++) if (ButtonDown(i) && !_padBefore[i]) return true;
            return false;
        }
    }

    /// <summary>Pressed in this frame, on the gamepad only.</summary>
    public bool PadTap(string action) => Enabled && PadPressed(action);

    private static double DeadZone(double v, double size) => Math.Abs(v) < size ? 0 : v;

    /// <summary>The triggers are analogue: they count as pressed from a third of the way.</summary>
    private bool ButtonDown(int i) => Pad.Buttons[i] > (i is 6 or 7 ? 0.3 : 0.5);

    private double PadHeld(string action)
    {
        if (!Pad.Connected) return 0;
        switch (action)
        {
            case "forward": return Math.Max(0, -DeadZone(Pad.Axes[1], 0.14));
            case "back": return Math.Max(0, DeadZone(Pad.Axes[1], 0.14));
            case "left": return Math.Max(0, -DeadZone(Pad.Axes[0], 0.14));
            case "right": return Math.Max(0, DeadZone(Pad.Axes[0], 0.14));
            case "phrase": return Team && _backTime > TapTime ? 1 : 0;
            default: return PadButtons.TryGetValue(action, out var b) ? Pad.Buttons[b] : 0;
        }
    }

    private bool PadPressed(string action)
    {
        if (Team && action == "map") return _tap;
        return Pad.Connected && PadButtons.TryGetValue(action, out var b) && ButtonDown(b) && !_padBefore[b];
    }

    public void BeginFrame(double dt)
    {
        _realTime += dt;
        if (Team)
        {
            var on = Pad.Connected && ButtonDown(8);
            _tap = !on && _backTime > 0 && _backTime <= TapTime;
            _backTime = on ? _backTime + dt : 0;
        }
        if (!Pad.Connected) return;
        for (var i = 0; i < 16; i++) if (ButtonDown(i)) _padUsed = _realTime;
        for (var i = 0; i < 4; i++) if (Math.Abs(Pad.Axes[i]) > 0.3) _padUsed = _realTime;
        double x = DeadZone(Pad.Axes[2], 0.12), y = DeadZone(Pad.Axes[3], 0.12);
        MouseDX += x * Math.Abs(x) * 1100 * dt;
        MouseDY += y * Math.Abs(y) * 900 * dt;
    }

    /// <summary>Movement of the view in rad.</summary>
    public (double X, double Y) Look()
    {
        if (Still) return (0, 0);
        var s = 0.0021 * Sensitivity;
        return (MouseDX * s, MouseDY * s * (InvertY ? -1 : 1));
    }

    public void EndFrame()
    {
        _pressedKeys.Clear();
        _pressedVirtual.Clear();
        _taken.Clear();
        MouseDX = MouseDY = Wheel = 0;
        for (var i = 0; i < 16; i++) _padBefore[i] = Pad.Connected && ButtonDown(i);
    }
}
