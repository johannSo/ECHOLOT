using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>TODO: port of src/crew/heads.ts. Only an empty frame so far.</summary>
public sealed class Heads(GameCore g) : IHeads
{
    private readonly GameCore g = g;

    public string Name => "heads";
    public bool On => false;
    public bool Cabin => false;
    public void Seat(bool on) { }
    public DVec3? Chase { get; set; }
    public HeadPose? Pose(int slot) => null;
    public double Boost(string what, int? slot = null) => 1;
    public void Target(Func<DVec3?>? pos, string? label = null) { }
    public Head? Head => null;
    public void Go(Head head) { }
    public void Cut() { }
    public bool Sees(in DVec3 p, Head head) => false;
    public Head? Seer(in DVec3 p) => null;
    public bool Locked { get; set; }
}
