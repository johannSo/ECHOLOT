using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Crew;

/// <summary>One of the others on foot, for the picture: figure, how much of it is to be seen, load, and measuring beam.</summary>
public sealed class Friend
{
    internal Friend(Who who, FigurePose pose) => (Who, Pose) = (who, pose);

    public Who Who { get; }
    public FigurePose Pose { get; }
    /// <summary>Slot at the moment.</summary>
    public int Slot { get; internal set; }
    /// <summary>Name and air, for the display on the chest.</summary>
    public string Name { get; internal set; } = "";
    public double O2 { get; internal set; } = 1;
    /// <summary>To be drawn in this frame.</summary>
    public bool Visible { get; internal set; }
    /// <summary>Faded in, 0…1 (uCv).</summary>
    public double Seen => Show * Clear;
    /// <summary>Index in <see cref="CrewTables.Carry"/>.</summary>
    public int Carry { get; internal set; }
    /// <summary>Beam to a machine, built only when it first burns.</summary>
    public Sparks? Ray { get; internal set; }

    /// <summary>There, 0…1.</summary>
    internal double Show;
    /// <summary>0…1: steps out of the picture when it stands right in front of the camera.</summary>
    internal double Clear = 1;
    internal bool Was;
    internal CrewBody? Body;
    internal DVec3 AimAt;

    // Steps
    internal double Phase, FallSpeed;
    internal bool Air;

    // An animation that plays once
    internal string? Clip;
    internal double ClipT, ClipLength;
}
