using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>TODO: port of src/crew/pings.ts. Only an empty frame so far.</summary>
public sealed class Pings(GameCore g) : IPings
{
    private readonly GameCore g = g;

    public string Name => "pings";
    void IPings.Mark() { }
    public void Phrase(int i) { }
}
