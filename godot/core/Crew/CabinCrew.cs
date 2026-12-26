using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>TODO: port of src/crew/cabincrew.ts. Only an empty frame so far.</summary>
public sealed class CabinCrew(GameCore g) : ICabinCrew
{
    private readonly GameCore g = g;

    public string Name => "cabincrew";
    public DVec3 Eye(int slot) => default;
}
