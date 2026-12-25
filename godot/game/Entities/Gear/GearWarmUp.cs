using Echolot.Core.Game;
using Echolot.Game.Render;

namespace Echolot.Game.Entities.Gear;

/// <summary>
/// Compiles prospectors, posts, their preview, ropes and the folding antenna behind the loading screen (see WarmUp), and not
/// when the first of them is seen.
/// </summary>
public sealed class GearWarmUp(RenderHost host, Things things, ProspectorsView prospectors) : IGameSystem
{
    public string Name => "gearWarmUp";

    public async GameTask Init() => await WarmUp.Draw(host, [.. await things.Samples(), await prospectors.Sample()]);
}
