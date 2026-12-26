using System.Runtime.InteropServices;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// A small picture of floats, four per texel, that a shader reads with texelFetch: numbers that many materials share or that
/// belong to single points. Without a graphics card (checks) it only holds the numbers.
/// </summary>
public sealed class FloatPicture : IDisposable
{
    private Rid _texture;

    public Texture2Drd Texture { get; } = new();
    /// <summary>Rows after rows.</summary>
    public float[] Values { get; }

    /// <param name="width">Texels per row.</param>
    /// <param name="height">Rows.</param>
    /// <param name="values">What is uploaded, if somebody else owns the numbers.</param>
    public FloatPicture(int width, int height, float[]? values = null)
    {
        Values = values ?? new float[width * height * 4];
        if (Values.Length != width * height * 4) throw new ArgumentException($"{Values.Length} numbers for {width} x {height} texels");
        if (GroundTextures.Rd is not { } rd) return;
        _texture = rd.TextureCreate(new RDTextureFormat
        {
            Width = (uint)width,
            Height = (uint)height,
            Format = RenderingDevice.DataFormat.R32G32B32A32Sfloat,
            UsageBits = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.CanUpdateBit,
        }, new RDTextureView());
        Texture.TextureRdRid = _texture;
    }

    public void Upload()
    {
        if (_texture.IsValid) GroundTextures.Rd!.TextureUpdate(_texture, 0, MemoryMarshal.AsBytes(Values.AsSpan()));
    }

    public void Dispose()
    {
        if (!_texture.IsValid) return;
        // The resource lets go first, otherwise it would point to nothing.
        Texture.TextureRdRid = default;
        GroundTextures.Rd!.FreeRid(_texture);
        _texture = default;
    }
}
