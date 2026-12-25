using Echolot.Core.Game;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Port of Game.resize and the resolution part of Pipeline.resize: size of the scene picture and its multisampling from
/// quality level, settings and the duration of the frames.
/// Uses Godot's Scaling3DScale: it only resizes the buffers of the 3D picture, and the copy to the screen that Godot makes
/// anyway enlarges it. A viewport of our own would need one more full-screen copy. The original enlarges inside its edge
/// smoothing; in even areas (sharpening) that gives the same result, because both steps are linear.
/// </summary>
public sealed class PictureSize(GameCore g, Viewport viewport)
{
    private readonly DynamicResolution _dynamic = new();
    private QualityTier? _tier;
    private Vector2 _window;
    private double _scale;

    /// <summary>Size of the window in pixels.</summary>
    public Vector2 Window => _window;
    public double DynamicScale => _dynamic.Scale;

    /// <summary>Once per frame, with its real duration.</summary>
    public void Update(double real)
    {
        var tier = QualityTier.Of(g.Settings);
        if (!g.Settings.DynamicRes)
        {
            if (_dynamic.Scale < 1) _dynamic.Reset();
        }
        else if (DisplayServer.WindowCanDraw())
        {
            _dynamic.Frame(real, tier);
        }
        // The browser counts in CSS pixels times the density of the screen, at most Dpr. Godot's windows have real pixels.
        double density = Math.Max(1, DisplayServer.ScreenGetScale());
        var scale = Math.Min(density, tier.Dpr) / density * Math.Clamp(g.Settings.Resolution * tier.Scale * _dynamic.Scale, 0.36, 1);
        if (g.Pipeline.FullSize) scale = 1;
        var window = viewport.GetVisibleRect().Size;
        if (tier == _tier && scale == _scale && window == _window) return;

        (_window, _scale) = (window, scale);
        g.Pipeline.Width = Math.Max(1, (int)(window.X * (float)scale));
        g.Pipeline.Height = Math.Max(1, (int)(window.Y * (float)scale));
        viewport.Scaling3DMode = Viewport.Scaling3DModeEnum.Bilinear;
        viewport.Scaling3DScale = (float)scale;
        // Godot would read sharper mipmaps at a lower resolution (log2 of the scale); the browser version does not.
        viewport.TextureMipmapBias = (float)-Math.Log2(scale);
        if (tier == _tier) return;
        _tier = tier;
        viewport.Msaa3D = tier.Msaa switch { >= 4 => Viewport.Msaa.Msaa4X, >= 2 => Viewport.Msaa.Msaa2X, _ => Viewport.Msaa.Disabled };
    }
}
