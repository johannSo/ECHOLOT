using Echolot.Core.Game;
using Echolot.Core.World;

namespace Echolot.Game.Render;

/// <summary>
/// Port of the class GasSystem in src/render/gas.ts: gives the worlds of clouds their own pictures. FarBodies tells every view
/// its size in each frame and lets it load what it needs.
/// </summary>
public sealed class GasSystem : IGas
{
    private readonly GasView[] _views;

    public string Name => "gas";

    public GasSystem(GameCore g, RenderHost host, FarBodies bodies)
    {
        _views = [.. GasLooks.All.Select(look => new GasView(g, host, look))];
        foreach (var view in _views) bodies.SetView(view.Id, view);
    }

    /// <summary>With its map, for the picture of the clouds.</summary>
    public GasView? View(string id)
    {
        foreach (var view in _views) if (view.Id == id) return view;
        return null;
    }

    IGasView? IGas.View(string id) => View(id);
}
