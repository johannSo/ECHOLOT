using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>TODO: port of src/crew/finds.ts. Only an empty frame so far.</summary>
public sealed class Finds(GameCore g) : IFinds
{
    private readonly GameCore g = g;

    public string Name => "finds";
    private readonly HashSet<FindId> _found = [];
    public IReadOnlySet<FindId> Found => _found;
    public FindId? Current => null;
    public GameTask<bool> Start(FindId id, double seconds) => GameTask.FromResult(false);
    public void Stop() { }
    public double CruiseSeconds(IReadOnlyList<string> lines, int finds) => 22;
}
