using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>
/// Port of the calculating part of src/entities/sites/daedalus.ts: low frequency station on the far side of the Moon. A
/// cabin with the rack of the receiver, a field of dipoles below a wire antenna, old tracks of wheels and boots.
/// </summary>
public sealed class DaedalusPlan : SitePlan
{
    /// <summary>Middle of the cabin, middle and turn of the field; dipoles per side and their distance.</summary>
    private const double StationX = 21.75, StationZ = -15.82, FieldX = 63, FieldZ = -74, FieldTurn = 0.42;
    private const int Side = 6;
    private const double Spacing = 8, MastHeight = 9.2;

    /// <summary>Where the model of the cabin stands, in local axes.</summary>
    public DVec3 Station { get; }
    /// <summary>Cables of the cabin laid onto the true ground, in the axes of the model.</summary>
    public MeshData StationCables { get; }
    public List<(DVec3 Pos, DQuat Turn)> Dipoles { get; } = [];
    public MeshData Cables { get; } = new();
    public MeshData Masts { get; } = new();
    public MeshData Wires { get; } = new();
    public MeshData Insulators { get; } = new();
    public GroundPatch Wall { get; }
    public List<TrackStrip> Tracks { get; } = [];
    public List<OldPrint> OldPrints { get; }

    /// <param name="place">Its entry in places.json.</param>
    /// <param name="field">Only for this plan: no other thread may use it.</param>
    /// <param name="model">props/daedalus_station.glb</param>
    public DaedalusPlan(Place place, HeightField field, GlbFile model) : base(place, field)
    {
        var rng = new Rng(41);
        var legs = 0.0;
        foreach (var (x, z) in ((double, double)[])[(-3, -3.6), (3, -3.6), (-3, 1.6), (3, 1.6)]) legs += Ground(StationX + x, StationZ + z);
        var floor = legs / 4 - 0.03;
        Station = new DVec3(StationX, floor, StationZ);
        Solids.Add(new SolidPart(Moved(model.Mesh("collider_station"), Station), Surface.Metal));
        StationCables = Draped(model.Mesh("cables"));

        Antennas(rng);
        Wall = Berm();
        Solids.Add(new SolidPart(Wall.Mesh.ToBvh(), Surface.Regolith));

        // From the old landing place in the southwest past the ship to the station, and on into the field of antennas
        Tracks.Add(Ruts([(-74, 150), (-38, 118), (-20, 84), (-6, 52), (6, 26), (13, 4), (16.6, -6.2)]));
        Tracks.Add(Ruts([(16.6, -6.2), (21, -4), (29, -8), (32.5, -20), (33, -38), (40, -52), (50, -56), (62, -51), (82, -58), (97, -74), (94, -98), (74, -108), (48, -103), (36, -86), (33.5, -62), (33, -38)]));
        Tracks.Add(Ruts([(8, 21), (21, 9), (46, 6), (80, 18), (128, 12)], 0.7));
        OldPrints = Boots(rng);

        ClearRocks(StationX, StationZ, 6.5);
        ClearRocks(StationX - 5, StationZ, 4);
        ClearRocks(0, 90, 14);
        ClearRocks(StationX + 4.7, StationZ - 2.1, 2.5);
        SetAnchor("landing", OnGround(0, 90));
        SetAnchor("rack", new DVec3(StationX + 0.12, floor + 1.38, StationZ + 1.95));
        SetAnchor("view", OnGround(35, -40));
    }

    private static TriBvh Moved(MeshData mesh, in DVec3 by)
    {
        var moved = new MeshData();
        for (var i = 0; i < mesh.Points; i++) moved.AddPoint(mesh.Position(i) + by);
        moved.Indices.AddRange(mesh.Indices);
        return moved.ToBvh();
    }

    /// <summary>Lays the cables of the model onto the true ground, half sunken.</summary>
    private MeshData Draped(MeshData mesh)
    {
        for (var i = 0; i < mesh.Points; i++)
        {
            var p = mesh.Position(i);
            mesh.Positions[i * 3 + 1] = (float)(p.Y + Ground(StationX + p.X, StationZ + p.Z) - Station.Y - 0.006);
        }
        return mesh;
    }

    /// <summary>Point of the field in local axes; i and j count from its middle.</summary>
    private static (double X, double Z) FieldAt(double i, double j)
    {
        double x = i * Spacing, z = j * Spacing, c = Math.Cos(FieldTurn), s = Math.Sin(FieldTurn);
        return (FieldX + x * c - z * s, FieldZ + x * s + z * c);
    }

    private void Antennas(Rng rng)
    {
        const double half = (Side - 1) / 2.0;
        var posts = new MeshData();
        for (var j = 0; j < Side; j++)
        {
            for (var i = 0; i < Side; i++)
            {
                var (x, z) = FieldAt(i - half, j - half);
                x += (rng.Next() - 0.5) * 0.3;
                z += (rng.Next() - 0.5) * 0.3;
                var up = Normal(x, z, 1.2).Lerp(DVec3.UnitY, 0.4);
                up.X += (rng.Next() - 0.5) * 0.03;
                up.Z += (rng.Next() - 0.5) * 0.03;
                var turn = DQuat.FromUnitVectors(DVec3.UnitY, up.Normalized()) * DQuat.FromAxisAngle(DVec3.UnitY, -FieldTurn + (rng.Next() - 0.5) * 0.06);
                var p = OnGround(x, z, -0.012);
                Dipoles.Add((p, turn));
                posts.Tube(p - new DVec3(0, 0.2, 0), p + new DVec3(0, 1.3, 0), 0.06, 4, withLooks: false);
            }
        }

        // Strands of each row to the station
        for (var j = 0; j < Side; j++)
            Cable(Cables, [FieldAt(half, j - half), FieldAt(0, j - half), FieldAt(-half, j - half), FieldAt(-half - 0.85, j - half + 0.1)], 0.016, j * 3.1);
        Cable(Cables, [FieldAt(-half - 0.85, -half), FieldAt(-half - 1, 0), FieldAt(-half - 0.9, half), (38.4, -50), (33.8, -36), (29.8, -24),
            (StationX + 6.3, StationZ - 4.6), (StationX + 2.6, StationZ - 2.4)], 0.032, 5, 0.2, 0.5);
        Cable(Cables, [FieldAt(-half - 0.8, -half), FieldAt(-half - 0.95, 0.2), FieldAt(-half - 0.8, half), (38.6, -49.6), (34.1, -36.3), (30.2, -24.3),
            (StationX + 6, StationZ - 4.2), (StationX + 2.4, StationZ - 2)], 0.022, 9, 0.24, 0.5);

        WireAntenna(posts);
        Solids.Add(new SolidPart(posts.ToBvh(), Surface.Metal));
    }

    /// <summary>Rhombus of wire between four lattice masts that are stayed to anchors in the ground.</summary>
    private void WireAntenna(MeshData posts)
    {
        const double reach = 3.75;
        var tops = new List<DVec3>();
        foreach (var (i, j) in ((double, double)[])[(0, reach * 1.12), (reach * 1.12, 0), (0, -reach * 1.12), (-reach * 1.12, 0)])
        {
            var (x, z) = FieldAt(i, j);
            var foot = OnGround(x, z);
            var top = foot + new DVec3(0, MastHeight, 0);
            Mast(foot);
            tops.Add(top);
            posts.Tube(foot - new DVec3(0, 0.3, 0), foot + new DVec3(0, 3, 0), 0.2, 5, withLooks: false);
            Stays(foot, new DVec3(x - FieldX, 0, z - FieldZ).Normalized());
        }

        var feed = OnGround(FieldX, FieldZ, 6.6);
        for (var i = 0; i < 4; i++)
        {
            DVec3 a = tops[i], b = tops[(i + 1) % 4];
            var side = new DVec3[21];
            for (var t = 0; t <= 20; t++)
            {
                var k = t / 20.0;
                side[t] = a.Lerp(b, k);
                side[t].Y = a.Y + (b.Y - a.Y) * k - 0.12 - 0.5 * 4 * k * (1 - k);
            }
            Wires.Tube(side, 0.009, 3);
            foreach (var (u, v) in ((double, double)[])[(0.012, 0.024), (0.988, 0.976)])
            {
                DVec3 e = a.Lerp(b, u), f = a.Lerp(b, v);
                e.Y -= 0.14 + 0.02;
                f.Y -= 0.17 + 0.02;
                Insulator(e, f);
            }
            var down = new DVec3[15];
            for (var t = 0; t <= 14; t++)
            {
                var k = t / 14.0;
                down[t] = a.Lerp(feed, k) + new DVec3(0, -0.2 - 0.5 * 4 * k * (1 - k), 0);
            }
            Wires.Tube(down, 0.009, 3);
            Insulator(down[0].Lerp(down[1], 0.2), down[0].Lerp(down[1], 0.38));
        }
        Masts.Lathe([(0, 0.16), (0.09, 0.16), (0.13, 0.1), (0.13, -0.12), (0.1, -0.16), (0.03, -0.17), (0.03, -0.26), (0, -0.26)], feed - new DVec3(0, 0.2, 0), 14);
        Wires.Tube([feed - new DVec3(0, 0.44, 0), new DVec3(FieldX + 0.1, feed.Y * 0.5 + Ground(FieldX, FieldZ) * 0.5, FieldZ), OnGround(FieldX + 0.35, FieldZ)], 0.012, 5);
    }

    private void Stays(in DVec3 foot, in DVec3 outwards)
    {
        foreach (var angle in (double[])[0, 1.9, -1.9])
        {
            double c = Math.Cos(angle), s = Math.Sin(angle);
            var anchor = OnGround(foot.X + (outwards.X * c - outwards.Z * s) * 5.4, foot.Z + (outwards.X * s + outwards.Z * c) * 5.4);
            var eye = anchor + new DVec3(0, 0.1, 0);
            foreach (var height in angle == 0 ? (double[])[MastHeight - 0.25, MastHeight * 0.55] : [MastHeight - 0.25])
            {
                var above = foot + new DVec3(0, height, 0);
                Wires.Tube(above, eye, 0.007, 3);
                Masts.Tube(eye.Lerp(above, 0.1), eye.Lerp(above, 0.14), 0.018, 6);
            }
            Masts.Tube(anchor + new DVec3(0, 0.16, 0), anchor - new DVec3(0, 0.2, 0), 0.02, 6);
            Plate(anchor + new DVec3(0, 0.02, 0), 0.2, 0.035);
        }
    }

    /// <summary>Three-sided mast with braces, plates at foot and head, and a tip.</summary>
    private void Mast(DVec3 foot)
    {
        var fields = (int)MathX.Round(MastHeight / 0.42);
        for (var k = 0; k < 3; k++)
        {
            Masts.Tube(At(k, -0.05), At(k, MastHeight), 0.017, 6);
            for (var i = 0; i < fields; i++)
            {
                double h = 0.1 + i * (MastHeight - 0.2) / fields, next = 0.1 + (i + 1) * (MastHeight - 0.2) / fields;
                Masts.Tube(At(k, h), At(k + 1, next), 0.007, 4);
                if (i % 2 == 0) Masts.Tube(At(k, h), At(k + 1, h), 0.007, 4);
            }
        }
        Plate(foot + new DVec3(0, 0.03, 0), 0.36, 0.05);
        Plate(foot + new DVec3(0, MastHeight, 0), 0.22, 0.03);
        Masts.Lathe([(0, 0.34), (0.012, 0.33), (0.02, 0.06), (0.055, 0.04), (0.055, 0), (0, 0)], foot + new DVec3(0, MastHeight, 0), 10);
        for (var k = 0; k < 3; k++) Masts.Tube(At(k, 0.02, 1.7), At(k, 0.42), 0.012, 5);

        DVec3 At(int k, double height, double spread = 1)
        {
            var angle = k / 3.0 * Math.PI * 2 + 0.3;
            return foot + new DVec3(Math.Cos(angle) * 0.17 * spread, height, Math.Sin(angle) * 0.17 * spread);
        }
    }

    private void Plate(in DVec3 center, double r, double h) => Masts.Lathe([(0, h / 2), (r * 0.96, h / 2), (r, h * 0.3), (r, -h / 2), (0, -h / 2)], center, 12);

    private void Insulator(in DVec3 a, in DVec3 b)
    {
        Insulators.Tube(a, b, 0.012, 6);
        for (var i = 0; i < 4; i++) Insulators.Tube(a.Lerp(b, 0.15 + 0.22 * i), a.Lerp(b, 0.24 + 0.22 * i), 0.034, 8);
    }

    /// <summary>Wall of regolith against the dust from the engines at the old landing place in the northwest.</summary>
    private GroundPatch Berm()
    {
        const double radius = 15.5, cx = StationX - 1, cz = StationZ;
        for (var a = 2.95; a < 4.4; a += 0.2) ClearRocks(cx + Math.Cos(a) * radius, cz + Math.Sin(a) * radius, 2.6);
        return Patch(cx - 20.5, cz - 20.5, 21, 26, 0.3, (x, z, ground) =>
        {
            // Ends slightly below the terrain, so that the seam is hidden.
            var edge = Math.Min(1, Math.Min(Math.Min(x - cx + 20.5, cx + 0.5 - x), Math.Min(z - cz + 20.5, cz + 5.5 - z)));
            var h = Height(x, z);
            return ground + h - 0.05 * (1 - MathX.Smoothstep(0.02, 0.1, Math.Abs(h) * Math.Max(0, edge)));
        });

        static double Bumps(double x, double z) =>
            Math.Sin(x * 1.1 + Math.Sin(z * 0.9) * 1.4) * 0.5 + Math.Sin(z * 1.9 - x * 0.7 + 1) * 0.3 + Math.Sin(x * 3.7 + z * 2.9) * 0.2;

        static double Height(double x, double z)
        {
            var a = Math.Atan2(z - cz, x - cx);
            if (a < 0) a += Math.PI * 2;
            var d = MathX.Hypot(x - cx, z - cz) - radius - 0.7 * Math.Sin(a * 7);
            double k = MathX.Smoothstep(2.82, 3.15, a) * MathX.Smoothstep(4.5, 4.05, a), w = 1.75 + 0.3 * Math.Sin(a * 11 + 1), f = Math.Max(0, 1 - Math.Abs(d) / w);
            return k * (1.35 + 0.16 * Bumps(x * 0.6, z * 0.6)) * (f * f * (3 - 2 * f) * 0.45 + f * 0.55) + 0.05 * k * f * Bumps(x * 1.15 + 4, z * 1.15)
                - 0.13 * k * MathX.Smoothstep(3.6, 2.4, d) * MathX.Smoothstep(1.2, 2.2, d);
        }
    }

    private List<OldPrint> Boots(Rng rng)
    {
        static (double, double) Beside(double i, double j)
        {
            var (x, z) = FieldAt(i, j);
            return (x + 1.2, z + 0.9);
        }

        // Many steps in front of the rack
        var single = new (double, double, double)[9];
        for (var i = 0; i < single.Length; i++)
        {
            double a = i * 2.4 + rng.Next(), d = 0.35 + 0.16 * i;
            single[i] = (StationX + 0.3 + Math.Cos(a) * d * 1.2, StationZ + 3.5 + Math.Abs(Math.Sin(a)) * d, rng.Next() < 0.7 ? (rng.Next() - 0.5) * 0.9 : rng.Next() * 6.28);
        }
        return Prints(
        [
            [(17.6, -4.6), (20, -8.6), (21.6, -11.4)],
            [(22.4, -11.2), (27.5, -10.6), (29.5, -14), (28.2, -19), (25, -22.5)],
            [(20.9, -11.2), (16.8, -11), (13.8, -13.6), (12.4, -17), (13, -21.4), (18, -23.4), (25, -22.5)],
            [(34.6, -40), Beside(-2.5, 2.5), Beside(-1.5, 2.5), Beside(-0.5, 2.5), Beside(0.5, 2.5), Beside(0.5, 1.5), Beside(-0.5, 1.5), Beside(-1.5, 1.5), Beside(-2.5, 1.5), (35, -56)],
            [(34.6, -40), (35, -38.4), (30, -27), (29.6, -14)],
        ], single, rng);
    }
}
