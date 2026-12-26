using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>TODO: port of src/crew/brawl.ts. Only an empty frame so far.</summary>
public sealed class Brawl(GameCore g) : IBrawl
{
    private readonly GameCore g = g;

    public string Name => "brawl";
    public int? Target(string id) => null;
    public bool Owns(string id) => false;
    public double Fill(string id) => 0;
    public Part? Part(string id) => null;
    public string Hint(IMachine machine) => "";
    public void Sync(Prospector x, double dt, bool here) { }
    public bool Live(Prospector x) => false;
    public void Step(Prospector x, double dt, Eva eva) { }
    public double Close(Prospector x) => double.PositiveInfinity;
    public bool Start(Prospector x) => false;
    public void Shoot(Prospector x, double dt) { }
    public void Spill() { }
    public string Label(Prospector x) => "";
}
