using Echolot.Core;
using Echolot.Core.Game;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// English labels on ship, suit, gear and sites: port of src/render/labelsEn.ts. The models carry German writing in their
/// pictures; import/pack_pictures.gd writes each such picture in both languages. Here the contents of a picture change
/// with the language, so everything that shows it follows at once, also while the game runs.
/// </summary>
public static class Labels
{
    /// <summary>What pack_pictures.gd notes at such a picture: the name of its two files.</summary>
    private static readonly StringName File = "labels";
    /// <summary>The language a picture shows now; without it German.</summary>
    private static readonly StringName Shows = "label_shows";
    private static readonly StringName[] Maps = [ModelMaterials.AlbedoMap, ModelMaterials.OrmMap, ModelMaterials.NormalMap, ModelMaterials.EmissiveMap];

    /// <summary>
    /// Pictures with writing by the path of their model. Only their numbers: whoever shows a picture keeps it, and it goes with
    /// the last of them.
    /// </summary>
    private static readonly Dictionary<string, HashSet<ulong>> Known = [];

    /// <summary>Gives a model that has just been loaded the labels of the present language.</summary>
    public static async GameTask Apply(string path, Node3D root)
    {
        foreach (var node in root.FindChildren("*", nameof(MeshInstance3D), true, false))
        {
            var mesh = ((MeshInstance3D)node).Mesh;
            for (var i = 0; i < (mesh?.GetSurfaceCount() ?? 0); i++)
            {
                foreach (var picture in Pictures(mesh!.SurfaceGetMaterial(i)))
                {
                    if (!Known.TryGetValue(path, out var known)) Known[path] = known = [];
                    known.Add(picture.GetInstanceId());
                }
            }
        }
        if (Known.ContainsKey(path)) await Show(path);
    }

    /// <summary>Pictures with writing in a material of ours.</summary>
    internal static IEnumerable<ImageTexture> Pictures(Material? material)
    {
        if (material is not ShaderMaterial ours) yield break;
        foreach (var map in Maps)
            if (ours.GetShaderParameter(map).AsGodotObject() is ImageTexture picture && picture.HasMeta(File)) yield return picture;
    }

    /// <summary>The language such a picture shows now.</summary>
    internal static Lang Language(ImageTexture picture) => (Lang)picture.GetMeta(Shows, (int)Lang.De).AsInt32();

    /// <summary>Changes all pictures that are loaded to the present language.</summary>
    public static async GameTask Refresh()
    {
        foreach (var path in Known.Keys.ToArray())
        {
            Known[path].RemoveWhere(id => !GodotObject.IsInstanceIdValid(id));
            if (Known[path].Count == 0) Known.Remove(path);
            else await Show(path);
        }
    }

    private static async GameTask Show(string path)
    {
        while (true)
        {
            var language = Loc.Lang;
            var wrong = Wrong(path, language);
            if (wrong.Count == 0) return;
            var files = wrong.ConvertAll(p => p.GetMeta(File).AsString());
            var images = await Assets.Run(() => files.ConvertAll(file => Read(file, language)));
            for (var i = 0; i < wrong.Count; i++)
            {
                using var image = images[i];
                wrong[i].SetImage(image);
                wrong[i].SetMeta(Shows, (int)language);
            }
            // The language may have changed again meanwhile.
        }
    }

    private static List<ImageTexture> Wrong(string path, Lang language)
    {
        var found = new List<ImageTexture>();
        foreach (var id in Known[path])
            if (GodotObject.IsInstanceIdValid(id) && GodotObject.InstanceFromId(id) is ImageTexture p && Language(p) != language) found.Add(p);
        return found;
    }

    internal static Image Read(ImageTexture picture, Lang language) => Read(picture.GetMeta(File).AsString(), language);

    /// <summary>Works on every thread.</summary>
    private static Image Read(string file, Lang language)
    {
        var path = $"res://assets/labels_en/{file}.{(language == Lang.En ? "en" : "de")}.res";
        return ResourceLoader.Load<Image>(path, cacheMode: ResourceLoader.CacheMode.Ignore) ?? throw new System.IO.FileNotFoundException(path);
    }
}

/// <summary>Changes the labels as soon as the language has changed (main menu, settings).</summary>
public sealed class LabelsView(GameCore g) : IRenderPart
{
    /// <summary>Nothing at first: a session that ended in the middle of a change may have left pictures in the other language.</summary>
    private Lang? _shown;
    private bool _busy;

    void IRenderPart.FrameDone(double real)
    {
        if (_shown != Loc.Lang && !_busy) Change();
    }

    private async void Change()
    {
        _busy = true;
        _shown = Loc.Lang;
        try
        {
            await Labels.Refresh();
        }
        catch (StageCancelled)
        {
            // the program ends
        }
        catch (Exception e)
        {
            g.Warn("labels", e);   // the old ones stay
        }
        _busy = false;
    }
}
