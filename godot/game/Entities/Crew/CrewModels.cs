using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Core.World.Sites;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Crew;

/// <summary>Skinned mesh with the skin that fits it.</summary>
public sealed record SkinnedPart(Mesh Mesh, Skin Skin);

/// <summary>
/// What all figures of the others share (kit() in src/crew/figure.ts): loaded once, copied for every person. Nothing of it is loaded
/// before a crew exists.
/// </summary>
public sealed class CrewModels
{
    private const string Figure = "astronaut/astronaut_lod1.glb", Seated = "astronaut/astronaut_seat.glb", Shade = "astronaut/astronaut_shade.glb";

    public required FigureModel Model { get; init; }
    /// <summary>The whole figure with its skeleton, without the player of its animations.</summary>
    public required Node3D Template { get; init; }
    public required Mesh Soft { get; init; }
    public required Mesh Hard { get; init; }
    /// <summary>Hard parts for the cabin at arm's length: finer, without the backpack.</summary>
    public SkinnedPart? HardSeated { get; private init; }
    /// <summary>Coarse mesh only for the shadow.</summary>
    public SkinnedPart? Caster { get; private init; }
    public Node3D? Scanner { get; private init; }

    private sealed record Parts(FigureModel Model, MeshInput Soft, MeshInput Hard, MeshInput? Seated);
    private sealed record MeshInput(MeshData Data, List<float> Rest);

    public static async GameTask<CrewModels> Load()
    {
        // Loaders of the browser version that fail only leave their part out.
        var figure = ModelMaterials.Load(Figure);
        var scanner = Optional("astronaut/scanner.glb");
        var seated = Optional(Seated);
        var shade = Optional(Shade);
        var parts = await Assets.Run(Read);
        var template = await figure;
        Find<AnimationPlayer>(template, "AnimationPlayer").Free();
        foreach (var node in template.FindChildren("*", nameof(Node3D), true, false).Cast<Node3D>()) node.Visible = true;
        var seat = await seated;
        return new CrewModels
        {
            Model = parts.Model,
            Template = template,
            Soft = Build(parts.Soft),
            Hard = Build(parts.Hard),
            HardSeated = parts.Seated is { } fine && Skinned(seat) is { Skin: { } skin } ? new SkinnedPart(Build(fine), skin) : null,
            Caster = Skinned(await shade) is { Skin: { } fits } caster ? new SkinnedPart(caster.Mesh, fits) : null,
            Scanner = await scanner,
        };
    }

    private static async GameTask<Node3D?> Optional(string path)
    {
        try
        {
            return await ModelMaterials.Load(path);
        }
        catch (Exception e) when (e is not StageCancelled)
        {
            GD.PushWarning($"{path}: {e.Message}");
            return null;
        }
    }

    private static Parts Read()
    {
        var bytes = Assets.Bytes(Figure);
        using var file = new GlbFile(bytes);
        MeshInput? seated = null;
        try
        {
            using var seat = new GlbFile(Assets.Bytes(Seated));
            seated = Input(seat.Mesh("suit_hard"));
        }
        catch (IOException)
        {
            // Coarser, then.
        }
        return new Parts(new FigureModel(bytes, Assets.Bytes("astronaut/clips.json")), Input(file.Mesh("suit_soft")), Input(file.Mesh("suit_hard")), seated);
    }

    /// <summary>Every point brings its place in the rest pose along: the marks are painted there.</summary>
    private static MeshInput Input(MeshData mesh) => new(mesh, RestPlaces(mesh));

    internal static List<float> RestPlaces(MeshData mesh)
    {
        var (scale, offset) = mesh.Bind;
        List<float> rest = new(mesh.Points * 4);
        for (var i = 0; i < mesh.Points; i++)
        {
            var p = mesh.Position(i);
            rest.AddRange([(float)(p.X * scale.X + offset.X), (float)(p.Y * scale.Y + offset.Y), (float)(p.Z * scale.Z + offset.Z), 0]);
        }
        return rest;
    }

    private static ArrayMesh Build(MeshInput input) => input.Data.ToGodot(tangents: true, custom0: input.Rest);

    private static MeshInstance3D? Skinned(Node3D? root) =>
        root?.FindChildren("*", nameof(MeshInstance3D), true, false).Cast<MeshInstance3D>().FirstOrDefault(n => n.Skin is not null);

    internal static T Find<T>(Node model, string name) where T : Node =>
        model.FindChild(name, true, false) as T ?? throw new InvalidDataException("the figure lacks " + name);

    /// <summary>Linear colour from "#RRGGBB".</summary>
    public static Vector3 Linear(string color)
    {
        var c = new Color(color).SrgbToLinear();
        return new Vector3(c.R, c.G, c.B);
    }

    /// <summary>Skin of each person, times the painted one: four helmets should not hold the same face four times.</summary>
    public static readonly IReadOnlyList<DVec3> SkinColour = [new(1, 1, 1), new(1.06, 0.93, 0.86), new(0.36, 0.25, 0.19), new(0.8, 0.66, 0.54)];

    public static Vector4 SkinOf(Who who)
    {
        var c = SkinColour[(int)who];
        return new Vector4((float)c.X, (float)c.Y, (float)c.Z, 1);
    }

    public void Free()
    {
        Template.Free();
        Scanner?.Free();
    }
}
