using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>TODO: port of src/crew/icecrew.ts. Only an empty frame so far.</summary>
public sealed class IceCrew(GameCore g) : IIceCrew
{
    private readonly GameCore g = g;

    public string Name => "icecrew";
    public Head? Free => null;
    public string? Sky() => null;
    public double Fill(int slot) => 0;
    public IReadOnlyList<IceWave> Plan => [];
    public IReadOnlyList<IceRay> Rays => [];
    public DVec3? Muzzle => null;
    public void Begin(IceFight fight) { }
    public void Step(IceFight fight, double dt) { }
    public void Shoot(IceFight fight, IcePiece piece, double dt) { }
    public string Where(IcePiece piece) => "";
    public string? Hint(IceFight fight) => null;
}
