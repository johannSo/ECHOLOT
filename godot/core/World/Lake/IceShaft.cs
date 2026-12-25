using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World.Sites;
using static Echolot.Core.Game.DiveLayout;

namespace Echolot.Core.World.Lake;

/// <summary>
/// Port of the mesh in the class Shaft of src/entities/dive/ceiling.ts: the irregular tube the capsule has melted. Below it
/// ends in a real hole in the ceiling; above, the layers of the ice run past in the shader.
/// </summary>
public sealed class IceShaft
{
    public const double Top = 46;
    private const double From = -1.1;
    private const int Around = 72, Along = 150;

    /// <summary>Lower end: the capsule leaves the shaft here.</summary>
    public double Bottom { get; }
    public MeshData Mesh { get; } = new();

    public IceShaft(IceUnderside ice)
    {
        Bottom = ice.HeightAt(0, 0) + 0.2;
        for (var j = 0; j <= Along; j++)
        {
            for (var i = 0; i <= Around; i++) AddPoint(i / (double)Around * Math.PI * 2, 1 - (float)(j / (double)Along));
        }
        for (var i = 0; i < Around; i++)
        {
            for (var j = 0; j < Along; j++)
            {
                int a = j * (Around + 1) + i, b = a + Around + 1;
                Mesh.Indices.AddRange([a, b, a + 1, b, b + 1, a + 1]);
            }
        }
        Mesh.ComputeNormals();
        for (var j = 0; j <= Along; j++)
        {
            int a = j * (Around + 1), b = a + Around;
            var seam = (Mesh.Normal(a) + Mesh.Normal(b)).Normalized();
            Mesh.SetNormal(a, seam);
            Mesh.SetNormal(b, seam);
        }
    }

    /// <param name="turn">Angle around the axis.</param>
    /// <param name="h">0 below … 1 above; the points lie closer together below.</param>
    private void AddPoint(double turn, double h)
    {
        // The cylinder of the browser version is made of single precision numbers, and the angle is taken from them.
        var a = Math.Atan2((float)Math.Sin(turn), (float)Math.Cos(turn));
        var y = From + (Top - From) * h * h * (1.35 - 0.35 * h);
        double ca = Math.Cos(a), sa = Math.Sin(a);
        var flare = Math.Exp(-Math.Max(0, y - From) * 0.9);
        var r = IceUnderside.ShaftR + 0.10 * Math.Sin(3 * a + y * 0.7) + 0.07 * Math.Sin(5 * a - y * 1.9) + 0.22 * Fbm(ca * 1.5 + 9, sa * 1.5 + y * 0.8, 4)
            + flare * (1.5 + 0.5 * Fbm(ca * 2 + 3, sa * 2, 3));
        Mesh.AddPoint(new DVec3(sa * r, y, ca * r));
        Mesh.Uvs.AddRange([(float)(a / 6.2832 * 5), (float)(y / 2.6)]);
    }
}
