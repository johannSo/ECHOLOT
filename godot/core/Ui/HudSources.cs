using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Ui;

/// <summary>What the display of the Listener shows (src/game/receiver.ts).</summary>
public sealed class ListenerSource
{
    /// <summary>Switched on, and something was to be heard in the last seconds.</summary>
    public required Func<bool> Shown { get; init; }
    /// <summary>Quality of the reception, 0…1.</summary>
    public required Func<double> Level { get; init; }
    /// <summary>Newest values at the end, −1…1; always the same array.</summary>
    public required float[] Wave { get; init; }
    /// <summary>True position of the source, or null: unknown, silent or without direction.</summary>
    public Func<DVec3?> Bearing { get; init; } = () => null;
    /// <summary>A source is being received, however weak; otherwise the noise of the surroundings.</summary>
    public Func<bool> HasSource { get; init; } = () => false;
}

/// <summary>
/// What the HUD reads from systems that are being ported at the same time. Everything may be missing; whoever puts the
/// game together fills it in. Delegates must return the same objects while nothing changes, they are asked every frame.
/// </summary>
public sealed class HudSources
{
    /// <summary>Destination of the story, if it has set one.</summary>
    public Func<TravelTarget?>? Nav { get; set; }
    /// <summary>True position of the thing that F would use now; its marker keeps quiet.</summary>
    public Func<DVec3?>? Using { get; set; }
    public ListenerSource? Listener { get; set; }
    /// <summary>The post that is being set up; close to the ship its word stands in the display of the Listener.</summary>
    public Func<IPlacing?>? Placing { get; set; }
    /// <summary>An own post nearby is working: sentence instead of "noise only".</summary>
    public Func<string?>? Sending { get; set; }
}

/// <summary>A saved game, as the main menu names it. Date is ISO 8601.</summary>
public sealed record SaveSummary(string Title, string Date, bool Done);

/// <summary>What the menus set in motion. Missing parts are left out of the menu or do nothing.</summary>
public sealed class MenuActions
{
    public Func<SaveSummary?> Saved { get; set; } = () => null;
    public Func<GameTask>? NewGame { get; set; }
    public Func<GameTask>? Continue { get; set; }
    /// <summary>Everything open, without the story.</summary>
    public Func<GameTask>? FreeFlight { get; set; }
    /// <summary>Saves the running game, before it is left.</summary>
    public Action? Autosave { get; set; }
    /// <summary>Clears the running game; the menu follows. The browser version reloaded the page here.</summary>
    public Action? LeaveGame { get; set; }
    /// <summary>What outlives the way back to the main menu: the ship one belongs to.</summary>
    public Crew.CrewMemory Memory { get; init; } = new();
    /// <summary>Another way to the net (tests).</summary>
    public Func<Crew.Net.NetWay, Crew.Net.INet>? OpenNet { get; init; }
    /// <summary>Closes the program.</summary>
    public Action? Quit { get; set; }
}
