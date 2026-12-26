using Echolot.Game.Render.Post;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// A copy of what a small viewport shows, with mip levels, which Godot's viewports do not have. Without them lettering
/// seen from afar flickers. Colours stay encoded as sRGB; the shader that reads them decodes.
/// </summary>
public sealed class MipPicture
{
    private const RenderingDevice.TextureUsageBits Usage = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.StorageBit
        | RenderingDevice.TextureUsageBits.CanCopyToBit;

    private readonly Vector2I _size;
    private readonly GpuPass[] _passes;
    private readonly Rid[] _levels;
    private readonly Callable _copy;
    private Rid _source;

    public Texture2Drd Texture { get; }

    public MipPicture(int width, int height, int levels = 5)
    {
        _size = new Vector2I(width, height);
        _copy = Callable.From(Copy);
        if (!Gpu.Present)
        {
            (_levels, _passes, Texture) = ([], [], new Texture2Drd());
            return;
        }
        var whole = Gpu.Keep(Gpu.Rd.TextureCreate(new RDTextureFormat
        {
            Width = (uint)width, Height = (uint)height, Mipmaps = (uint)levels, Format = RenderingDevice.DataFormat.R8G8B8A8Unorm, UsageBits = Usage,
        }, new RDTextureView()));
        Gpu.Rd.TextureClear(whole, Colors.Black, 0, (uint)levels, 0, 1);
        _levels = new Rid[levels];
        _passes = new GpuPass[levels];
        for (var i = 0; i < levels; i++)
        {
            _levels[i] = Gpu.Rd.TextureCreateSharedFromSlice(new RDTextureView(), whole, 0, (uint)i);
            _passes[i] = new GpuPass("mip");
        }
        Texture = Gpu.ForMaterials(whole);
    }

    /// <summary>Takes over what the viewport has drawn in the last frame. Runs before anything of this frame is drawn.</summary>
    public void TakeFrom(Rid viewportTexture)
    {
        if (!Gpu.Present) return;
        _source = viewportTexture;
        RenderingServer.CallOnRenderThread(_copy);
    }

    private void Copy()
    {
        var source = RenderingServer.TextureGetRdTexture(_source);
        if (!source.IsValid) return;
        Span<float> constants = stackalloc float[4];
        for (var i = 0; i < _levels.Length; i++)
        {
            constants[0] = i == 0 ? 1 : 0;
            _passes[i].Texture(0, Gpu.Nearest, i == 0 ? source : _levels[i - 1]).Image(1, _levels[i])
                .Dispatch(new Vector2I(Math.Max(1, _size.X >> i), Math.Max(1, _size.Y >> i)), constants);
        }
    }
}
