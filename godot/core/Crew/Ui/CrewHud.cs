using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>TODO: port of src/crew/ui/hud.ts. Only an empty frame so far.</summary>
public sealed class CrewHud(GameCore g) : ICrewUi
{
    private readonly GameCore g = g;

    public string Name => "crewui";
    public string? Asking => null;
    public GameTask<bool> Offer(Offer offer) => GameTask.FromResult(false);
    public void Withdraw(string id) { }
    public void Vote(CrewVote? vote) { }
    public void Role(string? text, string? hint = null) { }
    public void Tasks(IReadOnlyList<CrewTask> list) { }
    public void Count(double? seconds) { }
    public void Join(JoinStep? step) { }
    public string? WhoDid(string key) => null;
    public void Keys(double dt) { }
}
