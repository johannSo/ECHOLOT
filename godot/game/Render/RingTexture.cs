using System.Runtime.InteropServices;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Rows of sixteen floats that a vertex shader reads with ringRow() of shaders/ring.gdshaderinc. Only layers of 256 rows
/// with changes are uploaded.
/// </summary>
public sealed class RingTexture : IDisposable
{
    public const int Floats = 16;
    /// <summary>Rows per layer; the shader counts on it.</summary>
    private const int PerLayer = 256;

    private readonly float[] _data;
    private readonly bool[] _changed;
    private Rid _texture;

    public Texture2DArrayRD Texture { get; } = new();

    public RingTexture(int capacity)
    {
        // The engine does not take an array of one layer.
        var layers = Math.Max(2, (capacity + PerLayer - 1) / PerLayer);
        _data = new float[layers * PerLayer * Floats];
        _changed = new bool[layers];
        Array.Fill(_changed, true);
        if (GroundTextures.Rd is null) return; // without graphics (checks)
        _texture = GroundTextures.Create(Floats / 4, PerLayer, layers, RenderingDevice.DataFormat.R32G32B32A32Sfloat);
        Texture.TextureRdRid = _texture;
    }

    /// <summary>For writing; counts as changed.</summary>
    public Span<float> Row(int i)
    {
        _changed[i / PerLayer] = true;
        return _data.AsSpan(i * Floats, Floats);
    }

    public void Upload()
    {
        if (!_texture.IsValid) return;
        for (var layer = 0; layer < _changed.Length; layer++)
        {
            if (!_changed[layer]) continue;
            _changed[layer] = false;
            GroundTextures.Rd!.TextureUpdate(_texture, (uint)layer, MemoryMarshal.AsBytes(_data.AsSpan(layer * PerLayer * Floats, PerLayer * Floats)));
        }
    }

    public void Dispose() => GroundTextures.Free(Texture, ref _texture);
}
