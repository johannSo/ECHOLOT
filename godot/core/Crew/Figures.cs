using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>TODO: port of src/crew/figures.ts. Only an empty frame so far.</summary>
public sealed class Figures(GameCore g) : IFigures
{
    private readonly GameCore g = g;

    public string Name => "figures";
    public DVec3? At(int slot) => null;
    public void Play(int slot, string clip) { }
}
