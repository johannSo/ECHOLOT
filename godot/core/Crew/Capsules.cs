using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>TODO: port of src/crew/capsules.ts. Only an empty frame so far.</summary>
public sealed class Capsules(GameCore g) : ICapsules
{
    private readonly GameCore g = g;

    public string Name => "capsules";
    public DVec3? At(int slot) => null;
    public void Arc(DVec3? center, double radius = 0) { }
    public double Ahead(in DVec3 from, in DVec3 dir, double max) => max;
    public void Lift(int slot, double seconds) { }
    public bool Settled => true;
}
