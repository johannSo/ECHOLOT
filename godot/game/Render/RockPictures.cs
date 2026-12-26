using Echolot.Core.Game;
using Godot;

namespace Echolot.Game.Render;

/// <summary>The pictures of a model with rocks; its points come from core/World/GlbFile. They live as long as a material holds them.</summary>
/// <param name="Orm">Occlusion and roughness, if the model has them.</param>
public sealed record RockPictures(Texture2D Color, Texture2D Normal, Texture2D? Orm)
{
    /// <summary>Of every surface below the named node, in the order of the file; without a name those of the first mesh.</summary>
    public static async GameTask<RockPictures[][]> Load(string path, params string?[] nodes)
    {
        var model = await Assets.Model(path);
        var found = Array.ConvertAll(nodes, name => Of(model, name, path));
        model.Free();
        Assets.Release(path);
        return found;
    }

    private static RockPictures[] Of(Node model, string? name, string path)
    {
        var node = name is null ? model : model.FindChild(name, true, false);
        var instance = node as MeshInstance3D ?? node?.FindChildren("*", nameof(MeshInstance3D), true, false).FirstOrDefault() as MeshInstance3D;
        if (instance?.Mesh is not { } mesh) throw new InvalidDataException($"{path} lacks {name ?? "a mesh"}");
        var made = new RockPictures[mesh.GetSurfaceCount()];
        for (var i = 0; i < made.Length; i++)
        {
            if (mesh.SurfaceGetMaterial(i) is not BaseMaterial3D from) throw new InvalidDataException($"{path}: no material on surface {i} of {instance.Name}");
            made[i] = new RockPictures(from.AlbedoTexture, from.NormalTexture, from.GetTexture(BaseMaterial3D.TextureParam.Roughness) ?? from.GetTexture(BaseMaterial3D.TextureParam.AmbientOcclusion));
        }
        return made;
    }
}
