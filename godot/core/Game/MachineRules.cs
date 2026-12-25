namespace Echolot.Core.Game;

/// <summary>
/// All numbers of the prospectors (NUM in src/game/machines.ts) in s, m and m/s. One round: drive, anchor, hammer, listen.
/// </summary>
public static class MachineRules
{
    public const double Drive = 2.5, Anchor = 1, Hammer = 1, Listen = 2;
    /// <summary>Length of the listening after so many hits on the player.</summary>
    public const double Mercy = 3;
    public const int MercyAfter = 3;
    /// <summary>The ring reached nobody: it listens so much longer, so that somebody who steps back instead of jumping wins too.</summary>
    public const double Miss = 2.4;
    /// <summary>Blows while hammering; the last one sets off the ring.</summary>
    public static readonly double[] Blows = [0.3, 0.6, 0.95];
    /// <summary>Break after a hit, and before it moves after waking up.</summary>
    public const double Stun = 0.8, Start = 0.6;
    /// <summary>The horn stays open at most so much longer when the beam is past half already.</summary>
    public const double Grace = 0.5;
    /// <summary>Seconds of beam for a hit, and its reach.</summary>
    public const double Beam = 1.2, Reach = 8;
    /// <summary>Beam while it hammers: forgiven for so long.</summary>
    public const double Jam = 0.15;
    /// <summary>Without the beam the progress falls (per s).</summary>
    public const double Fall = 0.35;
    public const double Speed = 0.9, Accel = 1.4, Turn = 0.75;
    /// <summary>Distance it keeps from the player.</summary>
    public const double Near = 3.2;
    /// <summary>Turning rate of the horn, and while listening.</summary>
    public const double Horn = 2.4, HornListen = 0.6;
    /// <summary>Speed and reach of the ring of dust, and its height.</summary>
    public const double RingSpeed = 9, RingReach = 10, RingHeight = 0.15;
    /// <summary>
    /// Hint to jump: so long before the first right moment (reaction time), at most so long before the last one.
    /// </summary>
    public const double Lead = 0.12, Late = 0.87;
    /// <summary>Speed the ring gives the player, and how much oxygen it costs.</summary>
    public const double Knock = 3, KnockUp = 1.2, Oxygen = 0.15;
    /// <summary>How far it goes from its place, distance to the ship, steepest ground to stand and to drive on (tan).</summary>
    public const double Leash = 30, Ship = 14, Flat = 0.2, Slope = 0.36;
    /// <summary>Further away it rests; from here on it counts as a fight.</summary>
    public const double Far = 130, Fight = 16;
    /// <summary>Wakes by itself (the usual distance).</summary>
    public const double WakeDistance = 25;
    /// <summary>Outline to push with: half length of the axis, radius.</summary>
    public const double Half = 0.4, Radius = 0.68;
    /// <summary>Mouth of the horn from schuerfer.glb: height, turntable ahead of the middle, reach.</summary>
    public const double HornHeight = 1.345, HornAhead = 0.2, HornReach = 0.243;
}
