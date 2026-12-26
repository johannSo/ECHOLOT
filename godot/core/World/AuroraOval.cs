using Echolot.Core.Maths;

namespace Echolot.Core.World;

/// <summary>Port of the class Aurora in src/render/aurora.ts: one of the two ovals of polar light around the magnetic poles of the Earth.</summary>
public sealed class AuroraOval
{
    public static readonly IReadOnlyList<AuroraOval> Both = [new(80.7, -72.7), new(-80.7, 107.3)];

    /// <summary>Magnetic pole and two axes across it, in the axes of the body.</summary>
    public DVec3 Pole { get; }
    public DVec3 Side { get; }
    public DVec3 Other { get; }

    private AuroraOval(double lat, double lon)
    {
        Pole = MathX.LatLonToDir(lat, lon);
        Side = DVec3.UnitZ.Cross(Pole).Normalized();
        Other = Pole.Cross(Side);
    }

    /// <summary>camera: in the axes of the body, distance: from its centre. Behind the curve of the Earth nothing is drawn.</summary>
    public bool Visible(in DVec3 camera, double distance) => distance < 1.6e7 && camera.Dot(Pole) > -2.5e6;

    /// <summary>uK, from the sunlight at the Earth.</summary>
    public static double Brightness(double sun) => sun * 0.0062;
}
