using System.Runtime.InteropServices;
using Echolot.Core.World;
using Godot;
using TileData = Echolot.Core.World.TileData;

namespace Echolot.Game.Render;

/// <summary>
/// Hands <see cref="DrawRows"/> to the shaders: a texture array of floats in which a vertex shader finds its row by uBase +
/// INSTANCE_ID. Cheaper than moving instances: the transforms of the MultiMesh stay as they are. The rows are spread over
/// layers, so that only the used ones are uploaded.
/// </summary>
public sealed class RowTexture : IDisposable
{
    /// <summary>Rows per layer; the shaders count on it (row &amp; 255, row &gt;&gt; 8).</summary>
    private const int PerLayer = 256;

    private readonly DrawRows _rows;
    private Rid _texture;

    public Texture2DArrayRD Texture { get; } = new();

    public RowTexture(DrawRows rows)
    {
        _rows = rows;
        _texture = GroundTextures.Create(rows.Texels, PerLayer, (rows.Capacity + PerLayer - 1) / PerLayer, RenderingDevice.DataFormat.R32G32B32A32Sfloat);
        Texture.TextureRdRid = _texture;
        // A layer is always uploaded as a whole, also the last one.
        _padded = new float[rows.Texels * PerLayer * 4];
    }

    private readonly float[] _padded;

    public void Upload()
    {
        if (!_texture.IsValid) return;
        var perLayer = _padded.Length;
        var used = _rows.Total * _rows.Texels * 4;
        for (int layer = 0, from = 0; from < used; layer++, from += perLayer)
        {
            var part = _rows.Data.AsSpan(from, Math.Min(perLayer, _rows.Data.Length - from));
            if (part.Length < perLayer)
            {
                part.CopyTo(_padded);
                part = _padded;
            }
            GroundTextures.Rd!.TextureUpdate(_texture, (uint)layer, MemoryMarshal.AsBytes(part));
        }
    }

    public void Dispose() => GroundTextures.Free(Texture, ref _texture);
}

/// <summary>
/// The texture arrays of the terrain: points and normals of all loaded tiles, and the far shadow maps. A finished tile
/// replaces one layer, which takes a fraction of a millisecond.
/// </summary>
public sealed class GroundTextures : ITileStore, IDisposable
{
    private const RenderingDevice.TextureUsageBits Usage =
        RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.CanUpdateBit | RenderingDevice.TextureUsageBits.CanCopyFromBit;

    /// <summary>Null without a graphics card (checks with --headless); then nothing is uploaded, and everything else works.</summary>
    internal static RenderingDevice? Rd => RenderingServer.GetRenderingDevice();

    private Rid _positions, _normals, _shades;

    public Texture2DArrayRD Positions { get; } = new();
    public Texture2DArrayRD Normals { get; } = new();
    public Texture2DArrayRD Shades { get; } = new();

    /// <summary>Layers that fit: as many as wanted, or what the graphics card allows (at least 256).</summary>
    public static int LayersFor(int wanted) => (int)Math.Min((ulong)wanted, Rd?.LimitGet(RenderingDevice.Limit.MaxTextureArrayLayers) ?? 256);

    public GroundTextures(int layers)
    {
        _positions = Create(TileData.PosN, TileData.PosN, layers, RenderingDevice.DataFormat.R32G32B32A32Sfloat);
        _normals = Create(TileData.NrmN, TileData.NrmN, layers, RenderingDevice.DataFormat.R16G16B16A16Sfloat);
        _shades = Create(FarShadows.Size, FarShadows.Size, FarShadows.Maps, RenderingDevice.DataFormat.R32G32Sfloat);
        Positions.TextureRdRid = _positions;
        Normals.TextureRdRid = _normals;
        Shades.TextureRdRid = _shades;
    }

    internal static Rid Create(int width, int height, int layers, RenderingDevice.DataFormat format)
    {
        if (Rd is null) return default;
        var texture = Rd.TextureCreate(new RDTextureFormat
        {
            Width = (uint)width,
            Height = (uint)height,
            ArrayLayers = (uint)layers,
            TextureType = RenderingDevice.TextureType.Type2DArray,
            Format = format,
            UsageBits = Usage,
        }, new RDTextureView());
        if (!texture.IsValid) throw new InvalidOperationException($"no texture array of {width} x {height} x {layers} ({format})");
        return texture;
    }

    /// <summary>The resource lets go first, otherwise it would point to nothing.</summary>
    internal static void Free(Texture2DArrayRD resource, ref Rid texture)
    {
        if (!texture.IsValid) return;
        resource.TextureRdRid = default;
        Rd!.FreeRid(texture);
        texture = default;
    }

    public void Tile(int layer, TileData data)
    {
        if (Rd is null) return;
        Rd.TextureUpdate(_positions, (uint)layer, MemoryMarshal.AsBytes(data.Pos.AsSpan()));
        Rd.TextureUpdate(_normals, (uint)layer, MemoryMarshal.AsBytes(data.Nrm.AsSpan()));
    }

    public void Shade(int map, float[] data) => Rd?.TextureUpdate(_shades, (uint)map, MemoryMarshal.AsBytes(data.AsSpan()));

    /// <summary>Reads one tile back from the graphics card; waits for it. For checks.</summary>
    public (float[] Pos, Half[] Nrm) Read(int layer) =>
        (MemoryMarshal.Cast<byte, float>(Rd!.TextureGetData(_positions, (uint)layer)).ToArray(), MemoryMarshal.Cast<byte, Half>(Rd!.TextureGetData(_normals, (uint)layer)).ToArray());

    public float[] ReadShade(int map) => MemoryMarshal.Cast<byte, float>(Rd!.TextureGetData(_shades, (uint)map)).ToArray();

    public void Dispose()
    {
        Free(Positions, ref _positions);
        Free(Normals, ref _normals);
        Free(Shades, ref _shades);
    }
}
