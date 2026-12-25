using Echolot.Core.World;
using Godot;

namespace Echolot.Game.Render.Post;

/// <summary>
/// Port of the picture side of src/render/atmosphere.ts and of COMPOSE in pipeline.ts: one stage for the view from space,
/// the sky above the ground and the haze in front of distant land. Draws GameCore.Atmos.
/// </summary>
public sealed class AirStage : IPostStage
{
    private readonly record struct Tables(Rid Transmission, Rid Scattering);

    private readonly Dictionary<string, Tables> _tables = [];
    private readonly GpuPass _sky = new("sky");
    private readonly GpuPass _compose = new("compose", PassBlend.Veil, "single"), _composeMs = new("compose", PassBlend.Veil, "multisampled");

    public bool Enabled => true;

    /// <summary>0…1. Gas giants fade to a shell in their own shader when far away.</summary>
    public double Strength { get; set; } = 1;
    /// <summary>The body with air is drawn as a globe whose shader darkens the rim (globe.gdshaderinc), not as terrain.</summary>
    public bool SoftRim { get; set; }

    public void Render(PostFrame f)
    {
        f.AirLight = f.AirTransmission = default;
        if (f.Game.Atmos is not { } air) return;
        if (!_tables.TryGetValue(air.Body.Id, out var tables)) _tables[air.Body.Id] = tables = Build(f, air);
        PostProfile.Mark("resolve depth");
        var depth = f.Depth;
        PostProfile.Mark("sky");
        var light = f.Texture("airL", PostFrame.Half, f.LowSize);
        var transmission = f.Texture("airT", PostFrame.Half, f.LowSize);
        _sky.Uniforms(0, f.Uniforms).Image(1, light).Image(2, transmission).Texture(3, Gpu.Nearest, depth)
            .Texture(4, Gpu.Linear, tables.Transmission).Texture(5, Gpu.Linear, tables.Scattering).Dispatch(f.LowSize);
        PostProfile.Mark("compose");
        (f.Multisampled ? _composeMs : _compose).Uniforms(0, f.Uniforms).Texture(1, Gpu.Linear, light).Texture(2, Gpu.Linear, transmission)
            .Texture(3, Gpu.Nearest, depth).Draw(f.Target);
        (f.AirLight, f.AirTransmission) = (light, transmission);
    }

    /// <summary>The two tables of a body, made once. The uniforms already hold its values.</summary>
    private static Tables Build(PostFrame f, Atmosphere air)
    {
        const RenderingDevice.TextureUsageBits usage = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.StorageBit;
        var made = new Tables(Gpu.Texture(256, 64, PostFrame.Half, usage), Gpu.Texture(32, 32, PostFrame.Half, usage));
        new GpuPass("lut_t").Uniforms(0, f.Uniforms).Image(1, made.Transmission).Dispatch(new Vector2I(256, 64));
        new GpuPass("lut_m").Uniforms(0, f.Uniforms).Image(1, made.Scattering).Texture(2, Gpu.Linear, made.Transmission).Dispatch(new Vector2I(32, 32));
        return made;
    }
}
