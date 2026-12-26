using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>TODO: port of src/crew/ropes.ts. Only an empty frame so far.</summary>
public sealed class Ropes(GameCore g) : IRopes
{
    private readonly GameCore g = g;

    public string Name => "ropes";
    public int? Creak => null;
    public void Tighten(int i) { }
    public bool Steady => false;
    public int Hands => 0;
    public Goal? Goal() => null;
    public string? Text() => null;
    public string? Hint() => null;
    public void Begin() { }
    public bool Sync(Storm storm, double dt) => false;
    public void Rule(Storm storm, double a, double dt) { }
    public double Stir(int k) => 0;
}
