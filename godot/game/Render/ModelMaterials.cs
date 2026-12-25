using Echolot.Core.Game;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Gives imported models our own materials: every StandardMaterial3D becomes a ShaderMaterial with one of the variants of
/// shaders/standard.gdshader, which look like three.js' MeshStandardMaterial. One new material per source material, shared
/// by all copies of a model. It carries the name of its source, so <see cref="Find"/> works with the names in the GLB.
/// </summary>
/// <remarks>
/// Usage: <c>var node = await ModelMaterials.Load("props/knocker.glb");</c> Materials with effects of their own name a shader
/// in <c>own</c>; it gets the same maps and factors, so it can include standard.gdshaderinc.
/// </remarks>
public static class ModelMaterials
{
    /// <summary>Names of the uniforms, for code that changes a material while the game runs.</summary>
    public static readonly StringName Color = "uColor", AlbedoMap = "uAlbedoMap", OrmMap = "uOrmMap", NormalMap = "uNormalMap", EmissiveMap = "uEmissiveMap",
        Emissive = "uEmissive", Roughness = "uRoughness", Metalness = "uMetalness", NormalScale = "uNormalScale", AoStrength = "uAoStrength", MirrorGain = "uMirrorGain", Cut = "uCut";

    /// <summary>Occlusion that does not share the picture with roughness and metal. Only own shaders read it.</summary>
    public static readonly StringName OcclusionMap = "uOcclusionMap";

    /// <summary>Where a source material remembers what it became.</summary>
    private static readonly StringName Converted = "echolot_material";

    private static readonly Dictionary<string, Shader> Shaders = [];

    public static Shader Shader(string file)
    {
        if (!Shaders.TryGetValue(file, out var shader)) Shaders[file] = shader = Assets.Keep<Shader>($"res://shaders/{file}.gdshader");
        return shader;
    }

    /// <summary>A new copy of a model with our materials.</summary>
    /// <param name="path">Below assets/.</param>
    /// <param name="own">Shader file (without folder and extension) for a material name, or null for the standard one.</param>
    public static async GameTask<Node3D> Load(string path, Func<string, string?>? own = null)
    {
        var root = await Assets.Model(path);
        Apply(root, own);
        try
        {
            await Labels.Apply(path, root);
        }
        catch (StageCancelled)
        {
            throw;   // the program ends
        }
        catch (Exception e)
        {
            GD.PushWarning($"{path}: labels stay German: {e.Message}");
        }
        return root;
    }

    /// <summary>Converts all materials below a node. Meshes are shared between copies, so this happens once per model.</summary>
    public static void Apply(Node node, Func<string, string?>? own = null)
    {
        if (node is MeshInstance3D { Mesh: { } mesh })
        {
            for (var i = 0; i < mesh.GetSurfaceCount(); i++)
                if (mesh.SurfaceGetMaterial(i) is BaseMaterial3D source) mesh.SurfaceSetMaterial(i, From(source, own?.Invoke(source.ResourceName)));
        }
        foreach (var child in node.GetChildren()) Apply(child, own);
    }

    /// <summary>Our version of an imported material, always the same one for the same source.</summary>
    public static ShaderMaterial From(BaseMaterial3D source, string? shader = null)
    {
        if (source.HasMeta(Converted)) return (ShaderMaterial)source.GetMeta(Converted).AsGodotObject();
        var made = Convert(source, shader);
        source.SetMeta(Converted, made);
        return made;
    }

    /// <summary>A copy with another shader that includes standard.gdshaderinc, for one user of a model that others show as well.</summary>
    public static ShaderMaterial Copy(ShaderMaterial source, string shader)
    {
        var made = (ShaderMaterial)source.Duplicate();
        made.Shader = Shader(shader);
        return made;
    }

    /// <summary>A material without pictures. The colour is given as in CSS (sRGB), like three's.</summary>
    public static ShaderMaterial Plain(uint rgb, double metalness, double roughness)
    {
        var made = new ShaderMaterial { Shader = Shader("standard") };
        var color = Godot.Color.Color8((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb).SrgbToLinear();
        made.SetShaderParameter(Color, new Vector4(color.R, color.G, color.B, 1));
        made.SetShaderParameter(Metalness, (float)metalness);
        made.SetShaderParameter(Roughness, (float)roughness);
        return made;
    }

    /// <summary>All of ours with this name (the name in the GLB) below a node, each once.</summary>
    public static List<ShaderMaterial> Find(Node node, string name)
    {
        var found = new List<ShaderMaterial>();
        Collect(node, name, found);
        return found;
    }

    private static void Collect(Node node, string name, List<ShaderMaterial> found)
    {
        if (node is MeshInstance3D { Mesh: { } mesh } instance)
        {
            for (var i = 0; i < mesh.GetSurfaceCount(); i++)
                if (instance.GetActiveMaterial(i) is ShaderMaterial m && m.ResourceName == name && !found.Contains(m)) found.Add(m);
        }
        foreach (var child in node.GetChildren()) Collect(child, name, found);
    }

    /// <summary>File of the shader for the alpha mode and the sides of a material.</summary>
    private static string Variant(BaseMaterial3D m)
    {
        var twoSided = m.CullMode == BaseMaterial3D.CullModeEnum.Disabled;
        return m.Transparency switch
        {
            BaseMaterial3D.TransparencyEnum.Disabled => twoSided ? "standard_double" : "standard",
            BaseMaterial3D.TransparencyEnum.AlphaScissor => "standard_cut",
            _ => twoSided ? "standard_blend_double" : "standard_blend",
        };
    }

    private static ShaderMaterial Convert(BaseMaterial3D m, string? shader)
    {
        var made = new ShaderMaterial { ResourceName = m.ResourceName, Shader = Shader(shader ?? Variant(m)) };
        var color = m.AlbedoColor.SrgbToLinear();
        made.SetShaderParameter(Color, new Vector4(color.R, color.G, color.B, color.A));
        made.SetShaderParameter(Roughness, m.Roughness);
        made.SetShaderParameter(Metalness, m.Metallic);
        Map(made, AlbedoMap, m.AlbedoTexture);

        // glTF packs roughness (g) and metal (b) into one picture. Occlusion (r) only counts if the material names that picture for it.
        var orm = m.RoughnessTexture ?? m.MetallicTexture;
        var occlusion = m.AOEnabled ? m.AOTexture : null;
        Map(made, OrmMap, orm);
        made.SetShaderParameter(AoStrength, occlusion is not null && occlusion == orm ? 1f : 0f);
        if (occlusion is not null && occlusion != orm)
        {
            if (shader is null) GD.PushWarning($"{m.ResourceName}: occlusion in a picture of its own needs an own shader");
            else Map(made, OcclusionMap, occlusion);
        }

        if (m.NormalEnabled && m.NormalTexture is { } normal)
        {
            Map(made, NormalMap, normal);
            made.SetShaderParameter(NormalScale, m.NormalScale);
        }
        if (m.EmissionEnabled)
        {
            var glow = m.Emission.SrgbToLinear() * m.EmissionEnergyMultiplier;
            made.SetShaderParameter(Emissive, new Vector3(glow.R, glow.G, glow.B));
            Map(made, EmissiveMap, m.EmissionTexture);
        }
        if (m.Transparency == BaseMaterial3D.TransparencyEnum.AlphaScissor) made.SetShaderParameter(Cut, m.AlphaScissorThreshold);
        return made;
    }

    private static void Map(ShaderMaterial m, StringName name, Texture2D? picture)
    {
        if (picture is not null) m.SetShaderParameter(name, picture);
    }
}
