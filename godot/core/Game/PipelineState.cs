using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>
/// The knobs of the picture that game code turns (public fields of src/render/pipeline.ts). The renderer reads them once
/// per frame and writes back Height, Exposure and whatever else it measures.
/// </summary>
public sealed class PipelineState
{
    public double BloomK = 0.045, Fade = 1;
    public DVec3 FadeColor;
    public double Hurt, ExposureBias = 1;
    /// <summary>Tone near the ground, set by the terrain per body, otherwise 1 and 1.09.</summary>
    public double SceneGain = 1, Contrast = 1.09;
    /// <summary>Texture contrast that bypasses the edge smoothing (only above solid ground).</summary>
    public double KeepGrain;
    public double Vignette = 0.42, Saturation = 1.12, Aberration = 0.0016, AdaptRate = 1.1;
    public DVec3 Lift, Gain = DVec3.One;
    /// <summary>Measure afresh instead of adapting slowly; the renderer clears it.</summary>
    public bool ResetExposure = true;
    public double ExpMin, ExpMax = 1e9;
    /// <summary>Highlight protection by hand: 0 full, 1 off, null = according to the place.</summary>
    public double? Protect;
    /// <summary>Share of ExposureBias the game sets itself (cloud worlds).</summary>
    public double AutoBias = 1;
    /// <summary>Luminance of a white surface in the sun at this place, the reference of the meter.</summary>
    public double RefLum = 3;
    public double SunVisible, FlareK = 1;

    /// <summary>Draw in the full size of the window, whatever the settings say (photo mode while it saves).</summary>
    public bool FullSize;
    /// <summary>Size of the scene picture in pixels, written by the renderer.</summary>
    public int Width = 1280, Height = 720;
    /// <summary>Exposure measured in the last frame, written by the renderer.</summary>
    public double Exposure = 1;
}
