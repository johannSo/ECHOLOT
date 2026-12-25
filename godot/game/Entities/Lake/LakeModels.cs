using Echolot.Core.Game;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Lake;

/// <summary>Models that look different in the water. Others may show them as well: the capsule also stands on the ice.</summary>
public static class LakeModels
{
    /// <summary>A copy of a model with labels in the present language, without its colliders.</summary>
    public static async GameTask<Node3D> Load(string path)
    {
        var model = await ModelMaterials.Load(path);
        Assets.Release(path);
        foreach (var node in model.FindChildren("collider*", nameof(MeshInstance3D), true, false)) node.Free();
        return model;
    }

    /// <summary>Gives every mesh of a copy a material of its own, with the pictures and numbers of the model.</summary>
    /// <param name="kit">Frees them.</param>
    /// <param name="model">The copy.</param>
    /// <param name="shader">File and render priority for the name of a material.</param>
    /// <returns>The materials by their names.</returns>
    public static Dictionary<string, ShaderMaterial> Dress(LakeKit kit, Node3D model, Func<string, (string Shader, int Priority)> shader)
    {
        var made = new Dictionary<string, ShaderMaterial>();
        foreach (var node in model.FindChildren("*", nameof(MeshInstance3D), true, false))
        {
            var mesh = LakeKit.Settle((MeshInstance3D)node);
            if (mesh.Mesh.GetSurfaceCount() != 1) throw new InvalidDataException($"{mesh.Name} has {mesh.Mesh.GetSurfaceCount()} surfaces");
            var source = (ShaderMaterial)mesh.Mesh.SurfaceGetMaterial(0);
            var name = source.ResourceName;
            if (!made.TryGetValue(name, out var material))
            {
                var (file, priority) = shader(name);
                made[name] = material = kit.Wet(ModelMaterials.Copy(source, file), priority);
            }
            mesh.MaterialOverride = material;
        }
        return made;
    }
}
