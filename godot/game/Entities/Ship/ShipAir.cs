using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Render.Post;
using Godot;

namespace Echolot.Game.Entities.Ship;

/// <summary>
/// The soft things in the air around the ship: light cones in haze, dust of a landing, glow of the entry. Port of the class
/// ShipFx in src/entities/ship/fx.ts (render, scene "soft"). All of them are drawn into one picture of half size, one over the
/// other, which is then laid over the scene. A stage of the picture chain, active only while there is something.
/// </summary>
public sealed class ShipAir : IPostStage
{
    private readonly GameCore g;
    private readonly EntryGas _gas;
    private readonly LampCones _cones;
    private readonly GpuPass _soften = new("soften", PassBlend.Veil);
    /// <summary>Behind the loading screen everything is drawn once: compiling it later would stop the picture.</summary>
    private int _warmUp = 2;

    public LandingDust Dust { get; }
    public bool Enabled => _warmUp > 0 || Dust.Visible || _gas.Visible || _cones.Visible;

    public ShipAir(GameCore game, ShipSystems systems, GroundMark mark, EntryGlow entry)
    {
        g = game;
        var repeat = Gpu.Make(rd => rd.SamplerCreate(new RDSamplerState
        {
            MagFilter = RenderingDevice.SamplerFilter.Linear, MinFilter = RenderingDevice.SamplerFilter.Linear, MipFilter = RenderingDevice.SamplerFilter.Linear,
            RepeatU = RenderingDevice.SamplerRepeatMode.Repeat, RepeatV = RenderingDevice.SamplerRepeatMode.Repeat, RepeatW = RenderingDevice.SamplerRepeatMode.Repeat, MaxLod = 8,
        }));
        var noise = Gpu.Make(rd => rd.TextureCreate(new RDTextureFormat
        {
            Width = TileNoise.Size, Height = TileNoise.Size, Depth = TileNoise.Size, TextureType = RenderingDevice.TextureType.Type3D,
            Format = RenderingDevice.DataFormat.R8G8Unorm, UsageBits = RenderingDevice.TextureUsageBits.SamplingBit,
        }, new RDTextureView(), [TileNoise.Create()]));
        Dust = new LandingDust(game, systems, mark, noise, repeat);
        _gas = new EntryGas(game, entry, noise, repeat);
        _cones = new LampCones(game);
    }

    /// <summary>Call in Late, after dust and lamps.</summary>
    /// <param name="ship">True position at which the ship is drawn.</param>
    /// <param name="lamps">Strength of its landing lights, 0…1.</param>
    public void Late(in DVec3 ship, double lamps)
    {
        var place = ship - g.World.Camera;
        _gas.Late(place);
        _cones.Late(place, lamps);
    }

    public void Render(PostFrame f)
    {
        var compile = _warmUp > 0;
        if (compile) _warmUp--;
        PostProfile.Mark("ship air");
        if (Dust.Visible || compile) Dust.Upload();
        var low = f.Texture("ship air", PostFrame.Half, new Vector2I(Math.Max(2, f.Size.X / 2), Math.Max(2, f.Size.Y / 2)));
        var target = f.Framebuffer(low);
        var list = Gpu.Rd.DrawListBegin(target, RenderingDevice.DrawFlags.ClearColorAll, Clear);
        if (compile)
        {
            Gpu.Rd.DrawListEnableScissor(list, new Rect2(0, 0, 1, 1));
            _cones.Draw(f, list, target);
            Dust.Compile(f, list, target);
            _gas.Draw(f, list, target);
            Gpu.Rd.DrawListDisableScissor(list);
        }
        if (_cones.Visible) _cones.Draw(f, list, target);
        if (Dust.Visible) Dust.Draw(f, list, target);
        if (_gas.Visible) _gas.Draw(f, list, target);
        Gpu.Rd.DrawListEnd();
        _soften.Texture(1, Gpu.Linear, low).Texture(2, Gpu.Nearest, f.Depth);
        if (Dust.Visible || _gas.Visible || _cones.Visible) _soften.Draw(f.Target);
        else _soften.Draw(f.Target, scissor: new Rect2(0, 0, 1, 1));
    }

    private static readonly Color[] Clear = [new(0, 0, 0, 0)];
}
