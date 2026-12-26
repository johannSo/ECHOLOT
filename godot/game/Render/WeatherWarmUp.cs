using Echolot.Core.Game;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Compiles particles, sparks, tracks, lightning and ice behind the loading screen (see WarmUp), and not when they are first
/// seen in the middle of a scene. The browser version did it when a machine or the ice was placed.
/// </summary>
public sealed class WeatherWarmUp(RenderHost host, string name, Func<IEnumerable<Node3D>> samples) : IGameSystem
{
    public string Name => name;

    public GameTask Init() => WarmUp.Draw(host, [.. samples()]);
}
