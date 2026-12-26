using Echolot.Core.Crew.Net;
using Echolot.Core.Game;

namespace Echolot.Core.Crew;

/// <summary>How somebody joins.</summary>
/// <param name="Code">Five letters.</param>
/// <param name="Open">This player opens the ship and becomes its host.</param>
/// <param name="Key">Secret key by which the own slot is found again; null = a new one.</param>
/// <param name="Real">Running time in ms; null = the clock of the computer. Only for tests; a loop link never asks it.</param>
/// <param name="Wall">Time of day in ms since 1970; null = the clock of the computer.</param>
public sealed record JoinOptions(string Code, string Name, bool Open = false, string? Key = null, Func<double>? Real = null, Func<double>? Wall = null);

/// <summary>
/// Payload of the event "crew". Kinds: join, back, lost, host (Slot leads now), seat (Free = nobody has it), pilot_lost, out (removed),
/// end (Why = how the connection ended).
/// </summary>
public sealed record CrewEvent(string Kind, int Slot, bool? Free = null, LinkEnd? Why = null);

/// <summary>TODO: port of src/crew/index.ts: holds slots, clock, keys and the parts together (CREW.md 3.3). The order of the systems stands only here.</summary>
public sealed partial class CrewSystem
{
    public string Name => "crew";

    /// <summary>Creates the crew, enters it as g.Crew and hooks in all parts; there is no way back to solo play in this game.</summary>
    public static GameTask<CrewSystem> Install(GameCore g, ILink link, JoinOptions options) => throw new NotImplementedException();
}
