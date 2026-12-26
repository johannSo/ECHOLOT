using Echolot.Core.Crew.Net;

namespace Echolot.Core.Crew;

/// <summary>The ship this game was in last. (Tab in src/crew/ui/lobby.ts.)</summary>
/// <param name="Slot">If all start anew at once, they open the ship one after the other in this order.</param>
public sealed record Berth(string Code, NetWay Way, bool Host = false, bool Started = false, int Slot = 0);

/// <summary>What the main menu does by itself after somebody has cast off alone.</summary>
public enum Solo { New, Continue }

/// <summary>
/// What outlives the way back to the main menu, as the session storage of a browser tab does: one object for the whole time the program
/// runs. The next session goes back aboard with it.
/// </summary>
public sealed class CrewMemory
{
    public Berth? Berth { get; private set; }
    /// <summary>Kept open while there is a berth: a ship at home stays where the others look for it.</summary>
    public INet? Net { get; private set; }
    public Solo? Alone { get; set; }

    /// <summary>The connection for this way: the open one if it is the same.</summary>
    internal INet Open(NetWay way, Func<NetWay, INet> open)
    {
        if (Net is not null && _way == way) return Net;
        Net?.Close();
        _way = way;
        return Net = open(way);
    }

    private NetWay? _way;

    internal void Keep(Berth berth) => Berth = berth;

    /// <summary>Whoever leaves the ship stays outside.</summary>
    public void Forget() => Berth = null;

    /// <summary>The crew has been left: closes what nobody comes back to. A ship at home stops listening.</summary>
    /// <param name="forGood">Also if there is a berth: a journey alone begins, or the program ends.</param>
    /// <param name="wait">See <see cref="INet.Close"/>.</param>
    public void Close(bool forGood = false, int wait = 0)
    {
        if (!forGood && Berth is not null) return;
        Net?.Close(wait);
        Net = null;
        _way = null;
    }
}
