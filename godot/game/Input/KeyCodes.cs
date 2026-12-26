using Godot;

namespace Echolot.Game;

/// <summary>Physical keys under the names that browsers use (KeyboardEvent.code), independent of the layout.</summary>
public static class KeyCodes
{
    private static readonly Dictionary<Key, string> Names = Build();

    private static Dictionary<Key, string> Build()
    {
        var names = new Dictionary<Key, string>
        {
            [Key.Space] = "Space", [Key.Enter] = "Enter", [Key.KpEnter] = "NumpadEnter", [Key.Escape] = "Escape", [Key.Tab] = "Tab", [Key.Backtab] = "Tab",
            [Key.Backspace] = "Backspace", [Key.Delete] = "Delete", [Key.Insert] = "Insert", [Key.Home] = "Home", [Key.End] = "End",
            [Key.Pageup] = "PageUp", [Key.Pagedown] = "PageDown", [Key.Capslock] = "CapsLock",
            [Key.Up] = "ArrowUp", [Key.Down] = "ArrowDown", [Key.Left] = "ArrowLeft", [Key.Right] = "ArrowRight",
            [Key.Minus] = "Minus", [Key.Equal] = "Equal", [Key.Bracketleft] = "BracketLeft", [Key.Bracketright] = "BracketRight", [Key.Backslash] = "Backslash",
            [Key.Semicolon] = "Semicolon", [Key.Apostrophe] = "Quote", [Key.Quoteleft] = "Backquote", [Key.Comma] = "Comma", [Key.Period] = "Period", [Key.Slash] = "Slash",
        };
        for (var i = 0; i < 26; i++) names[Key.A + i] = "Key" + (char)('A' + i);
        for (var i = 0; i < 10; i++)
        {
            names[Key.Key0 + i] = "Digit" + i;
            names[Key.Kp0 + i] = "Numpad" + i;
        }
        for (var i = 0; i < 12; i++) names[Key.F1 + i] = "F" + (i + 1);
        return names;
    }

    /// <summary>Name of the key, or "" for one that no browser knows either.</summary>
    public static string Of(InputEventKey e)
    {
        var key = e.PhysicalKeycode != Key.None ? e.PhysicalKeycode : e.Keycode;
        var right = e.Location == KeyLocation.Right;
        return key switch
        {
            Key.Shift => right ? "ShiftRight" : "ShiftLeft",
            Key.Ctrl => right ? "ControlRight" : "ControlLeft",
            Key.Alt => right ? "AltRight" : "AltLeft",
            Key.Meta => right ? "MetaRight" : "MetaLeft",
            _ => Names.GetValueOrDefault(key, ""),
        };
    }

    /// <summary>What the plugged-in layout prints on a key: for the hints in the menus and displays.</summary>
    public static string? Label(string code)
    {
        foreach (var (key, name) in Names)
        {
            if (name != code || DisplayServer.GetName() == "headless") continue;
            var label = DisplayServer.KeyboardGetLabelFromPhysical(key);
            return label == Key.None ? null : Print(label);
        }
        return null;
    }

    /// <summary>The engine would call a comma "Comma"; in the browser version the character itself stands on the key.</summary>
    public static string Print(Key label) => label > Key.Space && (label & Key.Special) == 0 ? char.ConvertFromUtf32((int)label) : OS.GetKeycodeString(label);
}
