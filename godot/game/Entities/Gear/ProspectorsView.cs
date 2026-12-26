using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Gear;

/// <summary>
/// Draws the prospectors near the camera (late of the class MachineFx in src/entities/schuerfer.ts) and the ring of dust under
/// their hammer. The model is loaded when the first of them comes into sight.
/// </summary>
public sealed class ProspectorsView(GameCore g, RenderHost host, MachineSparks machines) : IRenderPart, IDisposable
{
    /// <summary>Seconds until the model is tried again after an error.</summary>
    private const double Retry = 12;

    private readonly DustRingView _dust = new(host, machines.Dust);
    private readonly List<ProspectorModel> _models = [];
    private Node3D? _source;
    private bool _loading, _gone;
    private double _wait;

    /// <summary>For checks.</summary>
    public IReadOnlyList<ProspectorModel> Models => _models;

    void IRenderPart.FrameDone(double real)
    {
        _wait -= real;
        _dust.Update();
        if (g.Get<Machines>("machines") is not { } all) return;
        for (var i = _models.Count - 1; i >= 0; i--)
        {
            if (Contains(all.List, _models[i].Machine)) continue;
            _models[i].Dispose();
            _models.RemoveAt(i);
        }
        for (var i = 0; i < all.List.Count; i++) Show(all.List[i]);
    }

    private static bool Contains(IReadOnlyList<Prospector> list, Prospector machine)
    {
        for (var i = 0; i < list.Count; i++) if (list[i] == machine) return machine.Placed;
        return false;
    }

    private void Show(Prospector x)
    {
        var near = x.Placed && x.Pos.DistanceTo(g.View.Pos) < MachineSparks.Far;
        ProspectorModel? model = null;
        foreach (var known in _models) if (known.Machine == x) model = known;
        if (model is null)
        {
            if (!near) return;
            if (_source is null)
            {
                Load();
                return;
            }
            _models.Add(model = new ProspectorModel(_source, x));
            host.AddChild(model.Root);
        }
        if (model.Root.Visible != near) model.Root.Visible = near;
        if (!near || machines.Motion(x) is not { } motion) return;
        host.Place(model.Root, x.Pos, x.Quat);
        model.Update(motion, machines.LampColour(x), machines.Brightness(x), g.Pipeline.RefLum, g.World.Ref);
    }

    private async void Load()
    {
        if (_loading || _wait > 0) return;
        _loading = true;
        try
        {
            var loaded = await ModelMaterials.Load(ProspectorModel.File, ProspectorModel.ShaderFor);
            if (_gone) loaded.Free();
            else _source = loaded;
        }
        catch (Exception e)
        {
            g.Warn("prospector", e);   // stays without a picture for now
            _wait = Retry;
        }
        _loading = false;
    }

    /// <summary>Loads the model behind the loading screen; the result compiles its shaders.</summary>
    public async GameTask<Node3D> Sample()
    {
        _loading = true;
        _source ??= await ModelMaterials.Load(ProspectorModel.File, ProspectorModel.ShaderFor);
        _loading = false;
        var sample = (Node3D)_source.Duplicate();
        sample.AddChild(new MeshInstance3D { Mesh = new PlaneMesh(), MaterialOverride = new ShaderMaterial { Shader = ModelMaterials.Shader("machine_contact") } });
        return sample;
    }

    public void Dispose()
    {
        _gone = true;
        foreach (var model in _models) model.Dispose();
        _models.Clear();
        if (GodotObject.IsInstanceValid(_source)) _source?.Free();
        _source = null;
    }
}
