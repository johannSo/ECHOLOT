using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>TODO: port of src/crew/sound.ts. Only an empty frame so far.</summary>
public sealed class CrewSound(GameCore g) : ICrewSound
{
    private readonly GameCore g = g;

    public string Name => "crewsound";
    public void Crew(string name, DVec3? pos = null, int? from = null) { }
    public void Ignition(int holding) { }
    public bool Hush => false;
}
