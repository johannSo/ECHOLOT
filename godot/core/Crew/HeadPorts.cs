using Echolot.Core.Maths;

namespace Echolot.Core.Crew;

/// <summary>Where a head sits on the hull and how far it turns. Angles in degrees, yaw to the left from ahead.</summary>
/// <param name="Pos">Axes of the ship, m.</param>
/// <param name="Middle">Middle of the swing, Half = half its width.</param>
/// <param name="Low">Lowest pitch, High = highest.</param>
/// <param name="Free">
/// How far the hull reaches into the picture, every 15° of yaw from ahead to the left; mast and stern see freely above it, the
/// belly below it (tools/ship/heads.mjs).
/// </param>
/// <param name="Gear">The same with the landing gear out.</param>
public sealed record HeadPort(DVec3 Pos, double Middle, double Half, double Low, double High, double StartYaw, double StartPitch, IReadOnlyList<double> Free, IReadOnlyList<double>? Gear = null);

/// <summary>Port of PORTS and dirOf in src/crew/heads.ts.</summary>
public static class HeadPorts
{
    private static readonly HeadPort[] Ports =
    [
        new(new(-1.02, 3.09, 6.38), 0, 180, -25, 90, 0, 4,
            [-6, -17, -31, -39, -32, -24, -24, -24, -48, -48, -38, -35, -38, -32, -33, -27, -33, -31, -16, -18, -24, -19, -14, -6]),
        new(new(0, -1.62, -8.2), 0, 180, -90, 15, 0, -35,
            [31, 31, 31, 30, 29, 24, 23, 18, 13, 7, 4, 2, 2, 2, 4, 7, 13, 18, 23, 24, 29, 30, 31, 31],
            [31, 31, 31, 30, 29, 24, 23, 18, 13, -21, -3, -10, 2, -10, -3, -21, 13, 18, 23, 24, 29, 30, 31, 31]),
        new(new(0, 2.3, 7.35), 180, 150, -60, 60, 180, -10,
            [26, 23, -10, -17, -12, -9, -10, -32, -32, -26, -30, -33, -31, -33, -30, -26, -32, -32, -10, -9, -12, -17, 12, 24]),
    ];

    public static HeadPort Of(Head head) => Ports[(int)head];

    /// <summary>Attitude of a head that looks along v with its z axis, upright as far as possible: turn() in src/entities/ship/exterior.ts.</summary>
    public static DQuat Turn(in DVec3 v) => MathX.LookQuat(-v, Math.Abs(v.Y) > 0.98 ? DVec3.UnitZ : DVec3.UnitY);

    /// <summary>Direction in the axes of the ship: yaw to the left, pitch up, rad.</summary>
    public static DVec3 DirOf(double yaw, double pitch) => new(-Math.Sin(yaw) * Math.Cos(pitch), Math.Sin(pitch), -Math.Cos(yaw) * Math.Cos(pitch));
}
