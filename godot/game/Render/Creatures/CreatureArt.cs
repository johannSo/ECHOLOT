using System.Runtime.InteropServices;
using Echolot.Core.Game;
using Echolot.Core.Creatures;
using Godot;

namespace Echolot.Game.Render.Creatures;

/// <summary>
/// What all creatures share (src/entities/creatures/flesh.ts and gltfgeo.ts): two pictures of living tissue, and meshes with
/// numbers of their own at every point.
/// </summary>
public static class CreatureArt
{
    private static readonly Shared<ImageTexture> DetailPicture = new(() => Load("creatures/flesh_detail.webp")), NormalPicture = new(() => Load("creatures/flesh_normal.webp"));

    /// <summary>tDetail: veins, spots, fibres.</summary>
    public static GameTask<ImageTexture> Detail() => DetailPicture.Get();
    /// <summary>tNormal: slope in x and y, height in b.</summary>
    public static GameTask<ImageTexture> Normal() => NormalPicture.Get();

    /// <summary>A picture the way up the browser version has it (loadTex); its shaders can then be taken over as they are.</summary>
    public static GameTask<ImageTexture> Load(string path) => Assets.Run(() =>
    {
        using var image = Assets.ReadImage(path, mipmaps: false);
        image.FlipY();
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    });

    /// <summary>The meshes of a model by the name of their node, in the axes of the model (loadGeometries).</summary>
    public static GameTask<Dictionary<string, MeshData>> Geometries(string path) => Assets.Run(() => CreatureModel.Read(Assets.Bytes(path)));

    public static ShaderMaterial Material(string shader, int priority)
    {
        var material = FarMesh.Material(shader);
        material.RenderPriority = priority;
        return material;
    }

    /// <summary>
    /// position, normal and uv go where Godot has them, all others to CUSTOM0, CUSTOM1 … in their order, filled up to four numbers.
    /// Works on every thread.
    /// </summary>
    public static ArrayMesh Mesh(MeshData data)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Godot.Mesh.ArrayType.Max);
        long format = 0;
        var custom = 0;
        foreach (var (name, (size, values)) in data.Attributes)
        {
            switch (name)
            {
                case "position":
                    arrays[(int)Godot.Mesh.ArrayType.Vertex] = MemoryMarshal.Cast<float, Vector3>(values).ToArray();
                    break;
                case "normal":
                    arrays[(int)Godot.Mesh.ArrayType.Normal] = MemoryMarshal.Cast<float, Vector3>(values).ToArray();
                    break;
                case "uv":
                    arrays[(int)Godot.Mesh.ArrayType.TexUV] = MemoryMarshal.Cast<float, Vector2>(values).ToArray();
                    break;
                default:
                    arrays[(int)Godot.Mesh.ArrayType.Custom0 + custom] = Fours(size, values);
                    format |= (long)Godot.Mesh.ArrayCustomFormat.RgbaFloat << ((int)Godot.Mesh.ArrayFormat.FormatCustom0Shift + custom * (int)Godot.Mesh.ArrayFormat.FormatCustomBits);
                    custom++;
                    break;
            }
        }
        var mesh = new ArrayMesh();
        var from = 0;
        foreach (var to in data.Surfaces)
        {
            arrays[(int)Godot.Mesh.ArrayType.Index] = data.Indices[from..to];
            mesh.AddSurfaceFromArrays(Godot.Mesh.PrimitiveType.Triangles, arrays, flags: (Godot.Mesh.ArrayFormat)format);
            from = to;
        }
        return mesh;
    }

    private static float[] Fours(int size, float[] values)
    {
        if (size == 4) return values;
        if (size > 4) throw new ArgumentException($"{size} numbers per point, at most 4 have room");
        var all = new float[values.Length / size * 4];
        for (var i = 0; i < values.Length; i++) all[i / size * 4 + i % size] = values[i];
        return all;
    }
}
