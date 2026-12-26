using Echolot.Core.Game;
using Echolot.Core.Maths;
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
    private readonly GpuPass[] _sky = EcholotPost.Both("sky"), _compose = EcholotPost.Both("compose", PassBlend.Veil);
    /// <summary>Pictures after which a replaced texture is freed; until then a material may still show it.</summary>
    private const int Grace = 4;

    private readonly Queue<(int Frame, Rid Texture)> _old = [];
    private Rid _light, _transmission;
    private Vector2I _size;
    private Rect2I _cleared;
    private int _frameNo;

    public bool Enabled => Strength > 0 && Region.HasArea();

    /// <summary>Part of the small picture that holds the body and its air. Empty if they are not in view.</summary>
    public Rect2I Region { get; private set; }
    /// <summary>The body with air has set behind the terrain.</summary>
    public bool BelowHorizon { get; set; }

    /// <summary>0…1. Gas giants fade to a shell in their own shader when far away.</summary>
    public double Strength { get; set; } = 1;
    /// <summary>Radius of the globe the body with air is drawn as, if its shader darkens the rim (globe.gdshaderinc); 0 = terrain.</summary>
    public double SoftRim { get; set; }

    /// <summary>Finds the region for this picture. Seen from the Moon the Earth is a small disc, and most of the time not in view at all.</summary>
    internal void Locate(GameCore g, Vector2I low, double aspect)
    {
        Region = default;
        if (g.Atmos is not { } air || BelowHorizon) return;
        var centre = (g.World.BodyPos(air.Body.Id) - g.World.Camera).Rotate(g.View.Quat.Inverse());
        var r = (air.Body.R + air.Params.Top) * 1.001;
        if (centre.Length <= r)
        {
            Region = new Rect2I(Vector2I.Zero, low);
            return;
        }
        if (-centre.Z + r <= 0) return;
        var tan = Math.Tan(g.View.Fov * Math.PI / 360);
        var (left, right) = Extent(centre.X, -centre.Z, r, tan * aspect);
        var (bottom, top) = Extent(centre.Y, -centre.Z, r, tan);
        if (left >= 1 || right <= -1 || bottom >= 1 || top <= -1) return;
        // Two pixels more: compose reads its neighbours, up to 9 of them at the outline of thin things
        const int margin = 2;
        int x0 = Math.Max(0, (int)((left * 0.5 + 0.5) * low.X) - margin), x1 = Math.Min(low.X, (int)((right * 0.5 + 0.5) * low.X) + 1 + margin);
        int y0 = Math.Max(0, (int)((0.5 - top * 0.5) * low.Y) - margin), y1 = Math.Min(low.Y, (int)((0.5 - bottom * 0.5) * low.Y) + 1 + margin);
        Region = new Rect2I(x0, y0, Math.Max(0, x1 - x0), Math.Max(0, y1 - y0));
    }

    /// <summary>Range of a ball in the picture along one axis, -1…1 inside. c: beside the view axis, z: along it, r: radius.</summary>
    internal static (double Low, double High) Extent(double c, double z, double r, double tan)
    {
        var l2 = c * c + z * z - r * r;
        if (l2 <= 0) return (-1, 1);
        var l = Math.Sqrt(l2);
        // Directions of the two tangents; behind the camera the ball reaches beyond the edge.
        double lowZ = z * l + c * r, highZ = z * l - c * r;
        var low = lowZ > 0 ? (c * l - z * r) / lowZ / tan : -1;
        var high = highZ > 0 ? (c * l + z * r) / highZ / tan : 1;
        return (Math.Clamp(low, -1, 1), Math.Clamp(high, -1, 1));
    }

    public void Render(PostFrame f)
    {
        if (f.Game.Atmos is not { } air) return;
        if (!_tables.TryGetValue(air.Body.Id, out var tables)) _tables[air.Body.Id] = tables = Build(f, air);
        PostProfile.Mark("sky");
        var version = f.DepthMultisampled ? 1 : 0;
        var fresh = Textures(f.LowSize);
        var (light, transmission) = (_light, _transmission);
        var whole = Region.Size == f.LowSize;
        if (!whole && (fresh || _cleared != Region))
        {
            // What is left outside from another view would dim rings and auroras.
            Gpu.Rd.TextureClear(light, Colors.Black, 0, 1, 0, 1);
            Gpu.Rd.TextureClear(transmission, Colors.White, 0, 1, 0, 1);
        }
        _cleared = Region;
        _sky[version].Uniforms(0, f.Uniforms).Image(1, light).Image(2, transmission).Texture(3, Gpu.Nearest, f.RawDepth)
            .Texture(4, Gpu.Linear, tables.Transmission).Texture(5, Gpu.Linear, tables.Scattering).Dispatch(Region.Size);
        PostProfile.Mark("compose");
        Rect2? part = whole ? null : new Rect2((Vector2)Region.Position * f.Size / f.LowSize, (Vector2)Region.Size * f.Size / f.LowSize);
        _compose[version].Uniforms(0, f.Uniforms).Texture(1, Gpu.Linear, light).Texture(2, Gpu.Linear, transmission)
            .Texture(3, Gpu.Nearest, f.RawDepth).Draw(f.Target, scissor: part);
        (f.AirLight, f.AirTransmission) = (light, transmission);
    }

    /// <summary>
    /// The two pictures of the air. Ours and not Godot's, which would free them at a change of size while materials (airglow,
    /// rings) still show them. True if they are new.
    /// </summary>
    private bool Textures(Vector2I size)
    {
        _frameNo++;
        while (_old.Count > 0 && _old.Peek().Frame < _frameNo) Gpu.Free(_old.Dequeue().Texture);
        if (size == _size && _light.IsValid) return false;
        if (_light.IsValid)
        {
            _old.Enqueue((_frameNo + Grace, _light));
            _old.Enqueue((_frameNo + Grace, _transmission));
        }
        const RenderingDevice.TextureUsageBits usage = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.StorageBit | RenderingDevice.TextureUsageBits.CanCopyToBit;
        _size = size;
        _light = Gpu.Texture(size.X, size.Y, PostFrame.Half, usage);
        _transmission = Gpu.Texture(size.X, size.Y, PostFrame.Half, usage);
        return true;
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
