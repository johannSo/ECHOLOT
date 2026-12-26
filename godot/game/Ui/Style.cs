using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>Colours and fonts of src/ui/style.css.</summary>
public static class Style
{
    public static readonly Color Ink = new("ede6d6");
    /// <summary>Signal orange.</summary>
    public static readonly Color Sig = new("ff7a33");
    /// <summary>Everything about hearing.</summary>
    public static readonly Color Ear = new("8fb7c9");
    /// <summary>Secondary text over the picture, and in menus.</summary>
    public static readonly Color DimHud = new(Ink, 0.84f), Dim = new(Ink, 0.68f);
    public static readonly Color Faint = new(Ink, 0.34f), Hair = new(Ink, 0.16f);
    public static readonly Color GoalInk = new("ffa877");
    /// <summary>Background of keys and notes; Band lies behind texts in the picture.</summary>
    public static readonly Color Shade = new(3 / 255f, 4 / 255f, 5 / 255f, 0.8f), Band = new(3 / 255f, 4 / 255f, 5 / 255f, 0.62f);

    public static readonly Font Text = Load("barlow-latin-400-normal");
    public static readonly Font Medium = Load("barlow-latin-500-normal");
    public static readonly Font Big = Load("barlow-condensed-latin-300-normal");
    public static readonly Font Mono = Load("b612-mono-latin-400-normal");

    private static Font Load(string name)
    {
        var path = $"res://assets/fonts/{name}.woff2";
        if (ResourceLoader.Exists(path))
        {
            var font = Render.Assets.Keep<FontFile>(path);
            // By itself Godot moves letters above 20 px by whole pixels only: lines would become longer than in the browser.
            font.SubpixelPositioning = TextServer.SubpixelPositioning.OneQuarter;
            return font;
        }
        GD.PushError($"Font missing: {path}. Run godot/tools/assets.mjs and import the project.");
        return ThemeDB.FallbackFont;
    }
}

/// <summary>Size of the window and the unit of all sizes, 1 rem of the style sheet.</summary>
public readonly record struct Metrics(float Width, float Height, float Rem)
{
    public static Metrics Of(Vector2 size) => new(size.X, size.Y, (float)HudLayout.Rem(size.X, size.Y));

    /// <summary>Distance of the displays from the edge of the picture.</summary>
    public float Edge => (float)HudLayout.Edge(Width, Rem);
    /// <summary>A thin line: whole pixels, at least one.</summary>
    public float Line => Mathf.Floor(Mathf.Max(1, Rem / 16));
    /// <summary>Font size in px.</summary>
    public int Font(float rem) => Mathf.Max(1, Mathf.RoundToInt(rem * Rem));
}
