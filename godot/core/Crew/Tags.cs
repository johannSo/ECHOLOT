using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>TODO: port of src/crew/tags.ts. Only an empty frame so far.</summary>
public sealed class Tags(GameCore g) : ITags
{
    private readonly GameCore g = g;

    public string Name => "tags";
    public double Level(int slot) => 0;
}
