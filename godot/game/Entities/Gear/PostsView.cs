using Echolot.Core.Game;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Gear;

/// <summary>
/// Draws the listening posts near the camera (<see cref="Posts.Views"/>), the preview of the one being placed, and ropes and
/// anchors of a mast in the storm: the picture of src/game/posts.ts.
/// </summary>
public sealed class PostsView(GameCore g, RenderHost host) : IDisposable
{
    private readonly List<PostModel> _models = [];
    private readonly PostPreview _preview = new();
    private readonly MastRigView _rig = new();

    /// <summary>For checks.</summary>
    public IReadOnlyList<PostModel> Models => _models;
    public PostPreview Preview => _preview;
    public MastRigView Rig => _rig;

    /// <summary>Whether the model of the posts is needed now.</summary>
    public static bool Needed(GameCore g) => g.Get<Posts>("posts") is { } posts && (posts.Views.Count > 0 || posts.Session is not null);

    /// <param name="copy">Makes a copy of a node of the model.</param>
    public void Update(Func<string, Node3D?> copy)
    {
        // As bright to the eye as the displays of the cockpit (eyeL in posts.ts).
        var bright = Math.Min(1 / Math.Max(1e-9, g.Pipeline.Exposure), g.Pipeline.RefLum * 3);
        foreach (var model in _models) model.Seen = false;
        if (g.Get<Posts>("posts") is { } posts)
        {
            for (var i = 0; i < posts.Views.Count; i++) Show(posts.Views[i], copy, bright);
            _preview.Update(g, host, posts, copy, bright);
        }
        _rig.Update(host, g.Get<Storm>("storm")?.Rig, copy);
        for (var i = _models.Count - 1; i >= 0; i--)
        {
            if (_models[i].Seen) continue;
            _models[i].Dispose();
            _models.RemoveAt(i);
        }
    }

    private void Show(PostView view, Func<string, Node3D?> copy, double bright)
    {
        PostModel? model = null;
        foreach (var known in _models) if (known.View == view) model = known;
        if (model is null)
        {
            if (copy(view.Kind) is not { } body) return;
            _models.Add(model = new PostModel(body, view));
            host.AddChild(model.Root);
        }
        model.Seen = true;
        host.Place(model.Root, view.Foot, view.Turn);
        model.Update(g.Time, bright);
    }

    /// <summary>What would otherwise be compiled when the first post is placed, set up or tied down.</summary>
    public IEnumerable<Node3D> Samples(Func<string, Node3D?> copy)
    {
        foreach (var kind in (string[])["antenne", "posten", "mast"])
        {
            if (copy(kind) is not { } body) continue;
            foreach (var mesh in PostModel.Meshes(body)) if (mesh.GetActiveMaterial(0) is ShaderMaterial own) mesh.MaterialOverride = PostModel.Bending(own, kind);
            yield return body;
        }
        if (copy("posten") is { } ghost) yield return _preview.Dress(ghost);
        yield return new MeshInstance3D { Mesh = new SphereMesh(), MaterialOverride = new ShaderMaterial { Shader = ModelMaterials.Shader("post_lamp") } };
        yield return _rig.Ropes();
    }

    public void Dispose()
    {
        foreach (var model in _models) model.Dispose();
        _models.Clear();
        _preview.Dispose();
        _rig.Dispose();
    }
}
