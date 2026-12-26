using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>TODO: port of src/crew/mark.ts. Only an empty frame so far.</summary>
public sealed class Mark(GameCore g) : IMark
{
    private readonly GameCore g = g;

    public string Name => "mark";
    public Func<DVec3?>? Landing() => null;
    public bool Take(int from, in DVec3 pos) => false;
    public void Clear() { }
}
