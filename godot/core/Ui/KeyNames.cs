using Echolot.Core.Game;

namespace Echolot.Core.Ui;

/// <summary>Port of the names in src/ui/keys.ts: what stands on a key, for the layout that is plugged in.</summary>
public static class KeyNames
{
    /// <summary>Letter on a physical key ("KeyZ" gives "Y" on a German keyboard), or null. The Godot side sets it.</summary>
    public static Func<string, string?>? Layout { get; set; }

    public static string Name(string code)
    {
        var fixedName = code switch
        {
            "Space" => Loc.L("Leertaste", "Space"),
            "ShiftLeft" => Loc.L("Umschalt", "Shift"),
            "ShiftRight" => Loc.L("Umschalt rechts", "Right Shift"),
            "ControlLeft" => Loc.L("Strg", "Ctrl"),
            "ControlRight" => Loc.L("Strg rechts", "Right Ctrl"),
            "AltLeft" => "Alt",
            "Tab" => "Tab",
            "Escape" => "Esc",
            "Enter" => "Enter",
            "Backspace" => Loc.L("Rücktaste", "Backspace"),
            "ArrowUp" => Loc.L("Pfeil hoch", "Up arrow"),
            "ArrowDown" => Loc.L("Pfeil runter", "Down arrow"),
            "ArrowLeft" => Loc.L("Pfeil links", "Left arrow"),
            "ArrowRight" => Loc.L("Pfeil rechts", "Right arrow"),
            "Mouse0" => Loc.L("Linke Maustaste", "Left mouse button"),
            "Mouse2" => Loc.L("Rechte Maustaste", "Right mouse button"),
            _ => null,
        };
        if (fixedName is not null) return fixedName;
        if (Layout?.Invoke(code) is { } letter && !string.IsNullOrWhiteSpace(letter)) return letter == "ß" ? letter : letter.ToUpperInvariant();
        if (code.StartsWith("Key", StringComparison.Ordinal)) return code[3..];
        return code.StartsWith("Digit", StringComparison.Ordinal) ? code[5..] : code;
    }

    /// <summary>First (main) key of an action.</summary>
    public static string Of(string action) => Name(GameInput.Bindings.TryGetValue(action, out var keys) ? keys[0] : action);

    /// <summary>Names of keys as the texts of the game write them.</summary>
    public static string InText(string word) => word switch
    {
        "LEER" => Loc.L("Leertaste", "Space"),
        "SHIFT" => Loc.L("Umschalt", "Shift"),
        _ => word,
    };

    /// <summary>The button of a gamepad that stands for a key in a hint.</summary>
    public static string OnPad(string key) => key switch { "LEER" => "RT", "F" => "A", "R" => "X", _ => key };
}
