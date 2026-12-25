namespace Echolot.Core.Game;

/// <summary>All numbers of the fight with the ice (ICE in src/game/ice.ts).</summary>
public static class IceRules
{
    /// <summary>Seconds of collecting until the collector is full.</summary>
    public const double Fill = 45;
    /// <summary>So much faster once the last piece is gone.</summary>
    public const double Rush = 2;
    /// <summary>After so many seconds it is over, however full.</summary>
    public const double Cap = 75;
    /// <summary>Seconds a piece takes to arrive, from this distance in m.</summary>
    public const double Eta = 8, Far = 450;
    /// <summary>Half opening of the cone in which a piece appears.</summary>
    public const double Cone = 25 * Math.PI / 180;
    /// <summary>Seconds of beam for a chunk and for a block.</summary>
    public const double Small = 0.5, Big = 1.2;
    /// <summary>Radius of a chunk and of a block in m.</summary>
    public const double SmallRadius = 4, BigRadius = 8;
    /// <summary>Loss per hit.</summary>
    public const double Cost = 0.1;
    /// <summary>
    /// Distance in m from the middle of the plume: above the first a break, below the second it goes on (far enough inside
    /// that it does not flip back at once).
    /// </summary>
    public const double Out = 3000, Back = 1400;
    /// <summary>Greatest speed in m/s while the ice is flying: enough to dodge; shooting out only with the boost.</summary>
    public const double Speed = 180;
    /// <summary>Half angle of the beam around its axis (cockpit: the view, outside view: the nose).</summary>
    public const double Aim = 0.14;

    /// <summary>
    /// Second and size of every piece: two waves, the third only for those who still lack ice. What would not arrive before the
    /// end does not start at all.
    /// </summary>
    public static readonly (double T, bool Big)[] Plan =
    [
        (2.5, false), (4.8, false), (7.1, false), (9.6, true), (12.6, false), (14.8, false),
        (21.5, false), (23.9, true), (27.2, false), (30, true), (33.4, false), (36, true),
        (43, false), (47.5, false), (52, true), (57, false), (62, false),
    ];

    /// <summary>First piece of every wave.</summary>
    public static readonly int[] Waves = [0, 6, 12];
}
