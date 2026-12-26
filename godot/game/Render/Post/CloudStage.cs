using System.Runtime.InteropServices;
using Echolot.Core.Game;
using Echolot.Core.World;
using Godot;

namespace Echolot.Game.Render.Post;

/// <summary>
/// The clouds as a volume, order 10 (render() in src/render/clouds.ts): a ray through them at a third to a fifth of the size,
/// added up over time at twice that, laid over the scene. Has to be added to the host before AirVeil, which hands the
/// finished picture to everything that is drawn after it.
/// </summary>
public sealed class CloudStage : IPostStage, IRenderPart, IDisposable
{
    public const int Order = 10;
    /// <summary>Pictures after which a replaced texture is freed; until then a material may still show it.</summary>
    private const int Grace = 4;
    private const RenderingDevice.TextureUsageBits Marched = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.StorageBit | RenderingDevice.TextureUsageBits.CanCopyToBit;
    private const RenderingDevice.TextureUsageBits Summed = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.ColorAttachmentBit | RenderingDevice.TextureUsageBits.CanCopyToBit;
    private static readonly string[] Versions = ["venus", "jupiter", "gas"];

    private readonly GameCore g;
    private readonly RenderHost _host;
    private readonly Clouds _clouds;
    private readonly CloudNumbers _numbers;
    private readonly GpuPass[] _march = [.. Versions.Select(v => new GpuPass("clouds_march", PassBlend.Replace, v))];
    // One of each for either sum: they change places in every picture, and a pass whose texture changes makes a new uniform set.
    private readonly GpuPass[] _resolve = [new("clouds_resolve"), new("clouds_resolve")];
    private readonly GpuPass[] _over = Overs("single"), _overEqual = Overs("multisampled"), _overOutlines = Overs("outlines");
    private readonly RetryLoad _load = new(4);
    private readonly Queue<(int Frame, Rid Texture)> _old = [];
    private readonly Rid[] _sum = new Rid[2];
    private ImageTexture? _turbulence, _cells;
    private ImageTexture3D? _noise;
    private Rid _sampler, _buffer, _light, _distance, _blackVolume;
    private Vector2I _marchSize, _sumSize;
    private int _frame, _last;
    private bool _drawn, _expected, _disposed;
    /// <summary>The last sum, if it has another size than the new one.</summary>
    private Rid _carried;
    /// <summary>The first pictures, behind the loading screen, draw all versions once: compiling them later would stop the picture.</summary>
    private int _warmUp = 2;

    public CloudStage(GameCore game, RenderHost host, Clouds clouds)
    {
        (g, _host, _clouds) = (game, host, clouds);
        _numbers = new CloudNumbers(game, clouds);
    }

    /// <summary>Colours of the world, from its globe.</summary>
    private ImageTexture? Map => g.Get<GasSystem>("gas")?.View(_clouds.Id!)?.Map;
    private bool Pictures => _turbulence is not null && _cells is not null && _noise is not null;
    private bool Active => _clouds.Enabled && Pictures && Map is not null;

    public bool Enabled => _warmUp > 0 || _expected;
    /// <summary>Numbers of this picture, for what is drawn over the clouds.</summary>
    public CloudNumbers Numbers => _numbers;

    /// <summary>Clouds that should be there are there, and the picture does not change any more.</summary>
    public bool Ready => CloudLooks.Find(g.World.Ref.Id) is not { } look || g.World.Camera.Length - g.EllipsoidRadius(g.World.Camera) > look.In1
        || _host.Post.Without == Order || (_expected && _numbers.Warmth >= Steady);

    /// <summary>Pictures until the sum stands still, more or less: each new one counts for 8.5 %.</summary>
    private const int Steady = 48;

    void IRenderPart.FrameDone(double real)
    {
        _frame++;
        while (_old.Count > 0 && _old.Peek().Frame < _frame) Gpu.Free(_old.Dequeue().Texture);
        if (_clouds.Field.Tiles is not null || _clouds.Enabled) Load();
        if (!Active)
        {
            _expected = false;
            _host.Post.CloudVeil = _host.Post.CloudDistance = default;
            return;
        }
        // A picture that was never drawn (window hidden) leaves the sum behind the numbers.
        if (_expected && !_drawn) _clouds.Fresh = true;
        _drawn = false;
        _expected = true;
        Textures();
        if (_clouds.Fresh) _carried = default;
        _last = 1 - _last;
        _numbers.Update(_host.Post.Aspect, (_marchSize.X, _marchSize.Y), _sumSize.Y, Map!.GetWidth(), _host.Seconds);
        (_host.Post.CloudVeil, _host.Post.CloudDistance) = (_sum[_last], _distance);
    }

    private async void Load()
    {
        if (Pictures || !_load.Begin()) return;
        try
        {
            GameTask<ImageTexture> turbulence = Tiles.Turbulence(), cells = Tiles.Clouds();
            var noise = Tiles.Noise();
            (_turbulence, _cells, _noise) = (await turbulence, await cells, await noise);
            _load.End(true);
        }
        catch (Exception e)
        {
            _load.End(false);
            g.Warn("pictures of the clouds", e);
        }
    }

    /// <summary>Pictures of our own: the engine would free its at a change of size, while materials still show them.</summary>
    private void Textures()
    {
        var divisor = CloudNumbers.Divisor(g.Settings.Quality);
        int width = Math.Max(1, g.Pipeline.Width), height = Math.Max(1, g.Pipeline.Height);
        var (w, h) = CloudNumbers.Size(width, height, divisor);
        var (x, y) = CloudNumbers.Size(width, height, divisor / 2.0);
        Vector2I march = new(w, h), sum = new(x, y);
        if (march == _marchSize && sum == _sumSize) return;
        // The sum goes on over a change of size (dynamic resolution).
        _carried = _sum[_last];
        foreach (var texture in (ReadOnlySpan<Rid>)[_light, _distance, _sum[0], _sum[1]])
            if (texture.IsValid) _old.Enqueue((_frame + Grace, texture));
        (_marchSize, _sumSize) = (march, sum);
        _light = Gpu.Texture(w, h, PostFrame.Half, Marched);
        _distance = Gpu.Texture(w, h, RenderingDevice.DataFormat.R32Sfloat, Marched);
        for (var i = 0; i < 2; i++) _sum[i] = Gpu.Texture(x, y, PostFrame.Half, Summed);
    }

    public void Render(PostFrame f)
    {
        if (_disposed) return;
        if (_warmUp > 0) Compile(f);
        if (!_expected) return;
        Write();
        if (Map is not { } map) return;
        PostProfile.Mark("clouds march");
        var version = _clouds.Id switch { "venus" => 0, "jupiter" => 1, _ => 2 };
        March(f, _march[version], Texture(_turbulence!), Texture(_cells!), Texture(_noise!), RenderingServer.TextureGetRdTexture(map.GetRid(), true), _light, _distance)
            .Dispatch(_marchSize);
        PostProfile.Mark("clouds sum");
        var now = _sum[_last];
        var before = _carried.IsValid ? _carried : _sum[1 - _last];
        _carried = default;
        _resolve[_last].Uniforms(0, f.Uniforms).Uniforms(1, _buffer).Texture(2, Gpu.Nearest, _light).Texture(3, Gpu.Nearest, _distance).Texture(4, Gpu.Linear, before).Draw(f.Framebuffer(now));
        PostProfile.Mark("clouds over");
        Over(f, now, _distance, null);
        _drawn = true;
    }

    private static Rid Texture(Texture texture) => RenderingServer.TextureGetRdTexture(texture.GetRid());

    private static GpuPass[] Overs(string version) => [new("clouds_over", PassBlend.Veil, version), new("clouds_over", PassBlend.Veil, version)];

    private GpuPass March(PostFrame f, GpuPass pass, Rid turbulence, Rid cells, Rid noise, Rid map, Rid light, Rid distance)
    {
        if (!_sampler.IsValid) _sampler = Gpu.Keep(Gpu.Rd.SamplerCreate(new RDSamplerState
        {
            MagFilter = RenderingDevice.SamplerFilter.Linear,
            MinFilter = RenderingDevice.SamplerFilter.Linear,
            MipFilter = RenderingDevice.SamplerFilter.Linear,
            MaxLod = 16,
            RepeatU = RenderingDevice.SamplerRepeatMode.Repeat,
            RepeatV = RenderingDevice.SamplerRepeatMode.Repeat,
            RepeatW = RenderingDevice.SamplerRepeatMode.Repeat,
        }));
        return pass.Uniforms(0, f.Uniforms).Uniforms(1, _buffer).Texture(2, _sampler, turbulence).Texture(3, _sampler, cells).Texture(4, _sampler, noise)
            .Texture(5, Gpu.Repeat, map).Image(6, light).Image(7, distance);
    }

    /// <summary>With several samples per pixel in two draws, the second one for the outlines.</summary>
    private void Over(PostFrame f, Rid sum, Rid distance, Rect2? part)
    {
        if (!f.DepthMultisampled)
        {
            Over(_over[_last], f, sum, distance, part);
            return;
        }
        Over(_overEqual[_last], f, sum, distance, part);
        Over(_overOutlines[_last], f, sum, distance, part);
    }

    private void Over(GpuPass pass, PostFrame f, Rid sum, Rid distance, Rect2? part) => pass
        .Uniforms(0, f.Uniforms).Uniforms(1, _buffer).Texture(2, Gpu.Linear, sum).Texture(3, Gpu.Nearest, distance).Texture(4, Gpu.Nearest, f.RawDepth)
        .Draw(f.Target, scissor: part);

    private void Write()
    {
        var bytes = MemoryMarshal.AsBytes<System.Numerics.Vector4>(_numbers.Rows);
        if (_buffer.IsValid) Gpu.Rd.BufferUpdate(_buffer, 0, (uint)bytes.Length, bytes);
        else _buffer = Gpu.Keep(Gpu.Rd.UniformBufferCreate((uint)bytes.Length, bytes));
    }

    /// <summary>Every shader once with tiny pictures. The last one covers a single pixel with clear air.</summary>
    private void Compile(PostFrame f)
    {
        _warmUp--;
        if (!_buffer.IsValid) Write();
        Rid light = Gpu.Texture(8, 8, PostFrame.Half, Marched), distance = Gpu.Texture(8, 8, RenderingDevice.DataFormat.R32Sfloat, Marched), sum = Gpu.Texture(8, 8, PostFrame.Half, Summed);
        if (!_blackVolume.IsValid)
        {
            _blackVolume = Gpu.Keep(Gpu.Rd.TextureCreate(new RDTextureFormat
            {
                Width = 1, Height = 1, Depth = 1, TextureType = RenderingDevice.TextureType.Type3D, Format = RenderingDevice.DataFormat.R8Unorm,
                UsageBits = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.CanCopyToBit,
            }, new RDTextureView()));
            Gpu.Rd.TextureClear(_blackVolume, Colors.Black, 0, 1, 0, 1);
        }
        foreach (var version in Versions)
            March(f, new GpuPass("clouds_march", PassBlend.Replace, version), Gpu.Black, Gpu.Black, _blackVolume, Gpu.Black, light, distance).Dispatch(1, 1);
        new GpuPass("clouds_resolve").Uniforms(0, f.Uniforms).Uniforms(1, _buffer).Texture(2, Gpu.Nearest, light).Texture(3, Gpu.Nearest, distance).Texture(4, Gpu.Linear, light)
            .Draw(f.Framebuffer(sum));
        Gpu.Rd.TextureClear(sum, Colors.Black, 0, 1, 0, 1);
        Over(f, sum, distance, new Rect2(0, 0, 1, 1));
        foreach (var texture in (ReadOnlySpan<Rid>)[light, distance, sum]) _old.Enqueue((_frame + Grace, texture));
    }

    /// <summary>What it holds on the graphics card is freed with the picture (Gpu.Shutdown); the pictures of structure are shared.</summary>
    public void Dispose()
    {
        _disposed = true;
        _expected = false;
        _warmUp = 0;
        _host.Post.CloudVeil = _host.Post.CloudDistance = default;
    }
}
