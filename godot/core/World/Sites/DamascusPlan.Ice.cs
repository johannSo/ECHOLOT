using Echolot.Core.Maths;
using static Echolot.Core.World.Sites.IceNoise;

namespace Echolot.Core.World.Sites;

/// <summary>The ice inside of the crevice: walls, snow on the floor, fallen blocks and the cushions of frost around the fans.</summary>
public sealed partial class DamascusPlan
{
    /// <summary>A fallen block in the axes of the crevice.</summary>
    private readonly record struct FallenBlock(double X, double Z, double Radius);

    /// <summary>Heaps at the foot of the walls; the middle stays free.</summary>
    private List<FallenBlock> Fallen()
    {
        var random = new IceRng(91);
        var blocks = new List<FallenBlock>();
        for (var i = 0; i < 420; i++)
        {
            var side = random.Next() < 0.5 ? 0 : 1;
            var z = 27 - 50 * random.Next();
            if (Noise(z / 3.5, side * 13 + 2) < -0.15 - 0.3 * random.Next()) continue;
            var radius = 0.035 + 0.42 * Math.Pow(random.Next(), 5);
            var width = _wall.Width(side, z, CreviceSnow.Height(z) + 0.3);
            var small = radius < 0.12;
            var away = Math.Max((small ? 0.3 : 1.0) + radius, width - 0.15 - (small ? 2.2 : 0.9) * Math.Pow(random.Next(), 1.5));
            if (away > width + 0.15) continue;
            blocks.Add(new FallenBlock(_snow.Middle(z) + (side == 1 ? away : -away), z, radius));
        }
        foreach (var (away, z, radius) in ((double, double, double)[])[(-1.75, -2.3, 0.55), (-2.3, -1.4, 0.35), (1.95, -2.5, 0.6), (2.6, -1.5, 0.4), (1.75, -3.4, 0.3),
            (2.5, -3.6, 0.45), (-1.8, 9.5, 0.4), (1.9, 14, 0.45)])
            blocks.Add(new FallenBlock(_snow.Middle(z) + away, z, radius));
        return blocks;
    }

    private (CreviceMesh Wall, CreviceMesh Frost, MeshData Floor) BuildIce(List<FallenBlock> fallen, MeshData solid)
    {
        CreviceMesh wall = new(new MeshData(), []), frost = new(new MeshData(), []);
        var floor = _wall.Floor([.. fallen.Where(b => b.Radius > 0.18).Select(b => new DVec3(b.X, b.Z, b.Radius))]);
        var covers = new List<ReliefSheet>();
        for (var side = 0; side < 2; side++) covers.Add(AddWall(side, wall, solid));
        AddFallen(fallen, floor, wall, solid);

        floor.Shade([1, 3], 1.2);
        var cover = floor.Strip(0, floor.Rows - 1, 0.02);
        for (var q = 0; q < cover.Dust.Length; q++) cover.Dust[q] = (float)Smooth(21, 29, cover.Positions[q * 3 + 2]);
        covers.Add(cover);
        var ground = Set(floor.Pieces(10000)[0].Mesh);
        Append(frost, ground, floor.Sky, null);

        // Snow around with the shader of the terrain: bulge and entrance run into the ground without a seam.
        var brightness = Brightness(0, 0) * 0.6;
        foreach (var c in covers)
        {
            c.Place(new DVec3(MiddleX, Base, MiddleZ), Turn);
            Snow.AddRange(c.Ground(p => ToWorld(p), BodyRadius, brightness, 10000));
        }

        foreach (var f in Fans) Append(frost, Cushion(f.Position, f.Normal, 0.09 + 0.10 * f.Size, f.Position.X * 7.1), null, null);
        Darken(wall);
        return (wall, frost, ground);
    }

    /// <summary>A mesh from the axes of the crevice to those of the place.</summary>
    private MeshData Set(MeshData mesh) => mesh.Placed(new DVec3(MiddleX, Base, MiddleZ), Turn, DVec3.One);

    private static void Append(CreviceMesh to, MeshData mesh, IReadOnlyList<float>? light, IReadOnlyList<float>? frost)
    {
        to.Mesh.Append(mesh);
        for (var i = 0; i < mesh.Points; i++)
        {
            to.Look.Add(light?[i] ?? 1);
            to.Look.Add(frost?[i] ?? 0);
        }
    }

    /// <summary>Frost on everything level, at the lip and around the vents. Returns the snow at the upper edge.</summary>
    private ReliefSheet AddWall(int side, CreviceMesh wall, MeshData solid)
    {
        var sheet = _wall.Sheet(side).Settle(2, 0.45, 0.78, 0.35).Shade([1, 3, 8], 1.3);
        for (var q = 0; q < sheet.Dust.Length; q++)
        {
            var p = sheet.Position(q);
            double hollow = sheet.Hollow[q], up = sheet.Normals[q * 3 + 1];
            var vent = _wall.Vent(p.X, p.Y, p.Z) * Smooth(-0.55, 0.35, Noise(p.Z / 1.1, p.Y / 1.6, 7 + side) + 0.5 * up - 0.6 * hollow);
            sheet.Dust[q] = (float)Math.Max(Math.Max(sheet.Dust[q], vent), 0.85 * Smooth(0.25, 0.7, Noise(p.Z / 3.1, p.Y / 2.2, 15 + side) - 0.5 * hollow));
        }
        var columns = sheet.Columns;
        var cover = sheet.Strip(0, 36, 0.02);
        for (var q = 0; q < cover.Dust.Length; q++)
        {
            var edge = sheet.Positions[(25 * columns + q % columns) * 3 + 1];
            cover.Dust[q] = (float)(Smooth(1.5, 0.1, edge + 0.95 - cover.Positions[q * 3 + 1] - (q < 20 * columns ? 9 : 0)) * (q < 36 * columns ? 1 : 0));
        }
        foreach (var piece in sheet.Pieces(75))
        {
            var mesh = Set(piece.Mesh);
            Append(wall, mesh, sheet.Cut(sheet.Sky, 1, piece), sheet.Cut(sheet.Dust, 1, piece));
            AddSolid(solid, mesh);
        }
        return cover;
    }

    private static void AddSolid(MeshData solid, MeshData mesh)
    {
        var bare = new MeshData();
        bare.Positions.AddRange(mesh.Positions);
        bare.Indices.AddRange(mesh.Indices);
        solid.Append(bare);
    }

    private void AddFallen(List<FallenBlock> fallen, ReliefSheet floor, CreviceMesh wall, MeshData solid)
    {
        MeshData[] large = new MeshData[6], small = new MeshData[3];
        for (var i = 0; i < large.Length; i++) large[i] = Lump(i + 1);
        for (var i = 0; i < small.Length; i++) small[i] = Lump(i + 7, 14, 10, 6);
        for (var i = 0; i < fallen.Count; i++)
        {
            var b = fallen[i];
            var y = HeightOf(floor, b.X, b.Z);
            var size = new DVec3(b.Radius * (0.85 + 0.5 * (i * 0.37 % 1)), b.Radius * (0.7 + 0.4 * (i * 0.61 % 1)), b.Radius * (0.9 + 0.4 * (i * 0.83 % 1)));
            var mesh = (b.Radius > 0.2 ? large[i % 6] : small[i % 3])
                .Placed(new DVec3(b.X, y + size.Y * 0.12, b.Z), DQuat.FromEuler(0.5 * Math.Sin(i * 3.1), i * 2.4, 0.5 * Math.Cos(i * 1.7)), size);
            float[] light = new float[mesh.Points], frost = new float[mesh.Points];
            for (var q = 0; q < light.Length; q++)
            {
                var p = mesh.Position(q);
                light[q] = (float)(0.45 + 0.55 * Smooth(y - 0.05, y + b.Radius * 0.7, p.Y));
                frost[q] = (float)Math.Max(Smooth(0.35, 0.8, mesh.Normals[q * 3 + 1] + 0.35 * Noise(p.X * 4, p.Y * 4, p.Z * 4)), Smooth(y + 0.22 * b.Radius, y, p.Y));
            }
            mesh = Set(mesh);
            Append(wall, mesh, light, frost);
            if (b.Radius > 0.28) AddSolid(solid, mesh);
        }
    }

    /// <summary>Height of the snow at its next point.</summary>
    private static double HeightOf(ReliefSheet floor, double x, double z)
    {
        double height = -99, nearest = 9;
        for (var q = 0; q < floor.Dust.Length; q++)
        {
            double dx = floor.Positions[q * 3] - x, dz = floor.Positions[q * 3 + 2] - z, d = dx * dx + dz * dz;
            if (d >= nearest) continue;
            nearest = d;
            height = floor.Positions[q * 3 + 1];
        }
        return height;
    }

    /// <summary>Less light where a fan is rooted.</summary>
    private void Darken(CreviceMesh wall)
    {
        for (var i = 0; i < wall.Mesh.Points; i++)
        {
            var p = wall.Mesh.Position(i);
            var light = 1.0;
            foreach (var f in Fans)
            {
                var e = p.DistanceTo(f.Position) / (0.35 + 0.35 * f.Size);
                if (e < 1) light = Math.Min(light, 0.35 + 0.65 * e);
            }
            wall.Look[i * 2] = (float)(wall.Look[i * 2] * light);
        }
    }

    /// <summary>Port of polster: a flat, uneven dome of frost on the wall around the root of a fan.</summary>
    private static MeshData Cushion(in DVec3 at, in DVec3 normal, double radius, double seed)
    {
        const int around = 9, rows = 3;
        DVec3 t = DVec3.UnitY.Cross(normal).Normalized(), b = normal.Cross(t);
        var mesh = new MeshData();
        for (var j = 0; j <= rows; j++)
        {
            for (var i = 0; i < around; i++)
            {
                double a = (double)i / around * 6.283, f = (double)j / rows, h = Math.Cos(f * 1.65);
                var w = radius * Math.Sin(f * 1.65) * (1 + 0.35 * Math.Sin(a * 2 + seed) + 0.2 * Math.Sin(a * 5 + seed * 3));
                mesh.AddPoint(at + t * (Math.Cos(a) * w) + b * (Math.Sin(a) * w * 1.25) + normal * (radius * 0.62 * h - 0.02));
                var n = (t * (Math.Cos(a) * f) + b * (Math.Sin(a) * f) + normal * (1.15 - f)).Normalized();
                mesh.Normals.AddRange([(float)n.X, (float)n.Y, (float)n.Z]);
            }
        }
        for (var j = 0; j < rows; j++)
        {
            for (var i = 0; i < around; i++)
            {
                int x = j * around + i, y = j * around + (i + 1) % around;
                mesh.Indices.AddRange([x, x + around, y, y, x + around, y + around]);
            }
        }
        return mesh;
    }
}
