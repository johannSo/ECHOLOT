using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>TODO: port of src/crew/repair.ts. Only an empty frame so far.</summary>
public sealed class Repair(GameCore g) : IRepair
{
    private readonly GameCore g = g;

    public string Name => "repair";
    void IRepair.Offer(RepairKind kind, IReadOnlyList<int> slots) { }
    public bool Busy => false;
    public RepairMark? Mark => null;
    public void Keys(double dt) { }
}
