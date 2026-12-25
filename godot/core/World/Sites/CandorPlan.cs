using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>
/// Port of the calculating part of src/entities/sites/candor.ts: overhang at the head of a step in Candor Chasma. The
/// opening looks south; the living veil hangs on the back wall.
/// </summary>
public sealed class CandorPlan : SitePlan
{
    /// <summary>Where the model of the overhang stands.</summary>
    private const double MiddleX = -70, MiddleZ = -60;
    /// <summary>Lower edges of the layers of the shoulder: hard ones form steps, soft ones run out as slopes.</summary>
    private static readonly double[] Layers = [0, 1.1, 3.9, 4.8, 7.6, 8.5, 9.7, 12.6, 15.5];

    private const double WetRadius = 1.8;

    private readonly TriBvh _shell, _floor;

    public static readonly SiteRockLook ScreeLook = new()
    {
        Mean = 0.17, Tint = 0.62, Gain = 1, Dust = 0.75, Foot = 0.16, Bump = 1.1, Rough = 0.95, Specular = 0.1, Layers = (0.15, 0.62),
    };
    public static readonly SiteRockLook RubbleLook = new() { Mean = 0.15, Tint = 0.62, Dust = 0.75, Foot = 0.13 };
    /// <summary>Walls and ceiling, with the wet place around the seep.</summary>
    public SiteRockLook RockLook => ScreeLook with { Dust = 0.85, Foot = 0.5, Layers = (0.55, 0.62), Wet = (Seep.X, Seep.Y, Seep.Z, WetRadius) };

    /// <summary>Height of the model in the axes of the place.</summary>
    public double ModelY { get; }
    /// <summary>Light inside of the overhang.</summary>
    public OccVolume Volume { get; }
    /// <summary>One mesh per material: walls with ceiling and the wet place, and the scree at their foot.</summary>
    public RockMesh[] Rock { get; }
    public RockMesh[] Scree { get; }
    /// <summary>Where water once seeped out of the wall.</summary>
    public DVec3 Seep { get; }
    public GroundPatch Sand { get; }
    public List<RockTile> Rubble { get; }
    public WallFilm Film { get; }
    /// <summary>Share of the sky at the film.</summary>
    public double FilmOpen { get; }
    public MarsMatOptions FilmOptions => new()
    {
        Width = WallFilm.Width, Height = WallFilm.Height, Surface = Film.Surface, Seed = 63, Retreat = 20, Regrow = 90, Segments = 160, Knobs = 520,
    };

    /// <param name="place">Its entry in places.json.</param>
    /// <param name="field">Only for this plan: no other thread may use it.</param>
    /// <param name="model">props/mars_overhang.glb</param>
    /// <param name="rocks">props/rocks_mars.glb</param>
    /// <param name="light">sites/candor_occ.bin</param>
    public CandorPlan(Place place, HeightField field, GlbFile model, GlbFile rocks, byte[] light) : base(place, field)
    {
        ModelY = (Ground(MiddleX, MiddleZ) + Ground(MiddleX - 15, MiddleZ) + Ground(MiddleX + 15, MiddleZ)) / 3 - 0.25;
        var at = new DVec3(MiddleX, ModelY, MiddleZ);
        Volume = new OccVolume(light, (56, 21, 44), new DVec3(-28, -2, -26), new DVec3(28, 19, 18),
            [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, at.X, at.Y, at.Z, 1], Quat);

        _shell = Bare(model.Mesh("collider"), at).ToBvh();
        _floor = Bare(model.Mesh("floor"), at).ToBvh();
        var walls = model.Meshes("rock");
        Rock = [.. walls.Select(m => OnRock(m.Moved(at)))];
        Scree = [.. model.Meshes("talus").Select(m => OnRock(m.Moved(at)))];
        var wall = new MeshData();
        foreach (var m in walls) wall.Append(Bare(m, at));
        var (seep, turn) = model.Stand("mat_anchor_2");
        Seep = seep + at;

        // One piece of ground carries the floor of the overhang and wedges of sand all around its foot.
        Sand = Patch(MiddleX - 52, MiddleZ - 28, 104, 45, 0.5, Height, hole: Hole);
        Solids.Add(new SolidPart(Sand.Mesh.ToBvh(), Surface.Sand));
        Solids.Add(new SolidPart(_shell, Surface.Rock));
        ClearRocks(MiddleX, MiddleZ - 9, 15.5);
        ClearRocks(MiddleX - 13, MiddleZ - 9, 11);
        ClearRocks(MiddleX + 13, MiddleZ - 9, 11);
        Rubble = Rocks(new RockSet(rocks), Blocks(), fineFrom: 0.7);

        Film = new WallFilm(wall.ToBvh(), Seep, DVec3.UnitZ.Rotate(turn) * -1);
        FilmOpen = Math.Max(0.012, Volume.Open(Film.Middle.AddScaled(Film.Out, 0.8)));
        SetAnchor("landing", OnGround(0, 0));
        const double x = MiddleX - 1, z = MiddleZ - 1;
        SetAnchor("overhang", new DVec3(x, Down(_shell, x, z) ?? Ground(x, z), z));
        SetAnchor("biofilm", Film.Middle);
    }

    private static MeshData Bare(MeshData mesh, in DVec3 by)
    {
        var bare = new MeshData();
        for (var i = 0; i < mesh.Points; i++) bare.AddPoint(mesh.Position(i) + by);
        bare.Indices.AddRange(mesh.Indices);
        return bare;
    }

    /// <summary>Height of a mesh below the ceiling of the overhang.</summary>
    private double? Down(TriBvh mesh, double x, double z) =>
        mesh.RaycastFirst(new DVec3(x, ModelY + 6, z), -DVec3.UnitY, 0, double.PositiveInfinity, out var hit) ? hit.Point.Y : null;

    // ---------- Ground ----------

    /// <summary>Below 1 = inside. Behind and beside it the slope runs against the rock as a shoulder, in between (within the wall) there is a gap.</summary>
    private static double Inside(double x, double z) => Math.Pow(Math.Abs(x) / 17, 2.6) + (z < 0 ? Math.Pow(-z / 15.5, 2.6) : 0);

    private static bool Hole(double x, double z)
    {
        var q = Inside(x - MiddleX, z - MiddleZ);
        return z < MiddleZ + 1.5 && q > 1.2 && q < 1.5;
    }

    private static double Bumps(double a, double b) =>
        Math.Sin(a * 0.31 + Math.Sin(b * 0.27) * 1.7) * 0.6 + Math.Sin(a * 0.83 - b * 0.61 + 2) * 0.28 + Math.Sin(b * 1.7 + a * 0.4) * 0.12;

    /// <summary>Height of the shoulder above the model. No layer runs through, clefts break the steps.</summary>
    private static double Shoulder(double x, double z)
    {
        double n = Bumps(x, z), aside = Math.Max(0, Math.Abs(x) - 20);
        var h = 13.6 * MathX.Smoothstep(5.5 - aside * 0.12 + n * 2.2, -17 + n * 2, z) * MathX.Smoothstep(37, 0, aside + n * 3);
        if (h < 0.05) return h;
        var s = MathX.Saturate((h + 0.5 * Bumps(x * 0.3, z * 0.3) + 0.3 * Bumps(x * 1.25 + 4, z * 1.25)) / 15.4) * 15.4;
        var i = 0;
        while (s >= Layers[i + 1]) i++;
        var thickness = Layers[i + 1] - Layers[i];
        var hard = thickness > 1.5;
        var side = MathX.Smoothstep(-0.3, 0.3, Bumps(x * 0.5 + i * 5, z * 0.2));
        double gap = 5 + i * 37 % 5, q = (x + 0.25 * z) / gap + i * 0.37 + 0.12 * Bumps(z, i * 3);
        var cleft = hard ? MathX.Smoothstep(0.75, 0.2, Math.Abs(q - MathX.Round(q)) * gap) : 0;
        double t = (s - Layers[i]) / thickness, u = Math.Max(0, t - 0.2 * cleft);
        h += thickness * ((hard ? MathX.Smoothstep(0, 0.25, u) : MathX.Smoothstep(0.1, 0.9, u)) - t) * (hard ? 0.35 + 0.5 * side : 0.3 * side) * MathX.Smoothstep(0.4, 2.5, h);
        return Math.Max(0, h);
    }

    /// <summary>New height at x, z, where the terrain has the height before.</summary>
    private double Height(double x, double z, double before)
    {
        double lx = x - MiddleX, lz = z - MiddleZ;
        var room = Inside(lx, lz) < 1.33;
        var floor = room ? Down(_floor, x, z) : null;
        var edge = Math.Min(1, Math.Min(Math.Min(lx + 52, 52 - lx), Math.Min(lz + 28, 17 - lz)) / 4);
        var y = before - 0.1;
        if (!room) y = Math.Max(y, ModelY + Shoulder(lx, lz) * MathX.Saturate(edge));
        if (floor is { } f) y = before - 0.05 + (f - before + 0.05) * MathX.Smoothstep(11, 4, lz);
        if (!room && lz < -2) return y;
        // A wedge of sand against the foot of the rock
        var distance = _shell.ClosestPoint(new DVec3(x, Math.Max(y, before) + 0.5, z), 5, out var hit, alsoBeyond: true) ? hit.Distance : 5;
        var n = 0.5 + 0.5 * Bumps(x * 1.3, z);
        return Math.Max(y, before - 0.06 + (0.1 + 0.5 * n) * Math.Exp(-Math.Pow(distance / (1.3 + 2 * n), 1.4)) * MathX.Saturate(edge));
    }

    // ---------- Blocks ----------

    /// <summary>Blocks in front of the opening and at its flanks: large ones close to the rock.</summary>
    private List<RockItem> Blocks()
    {
        var rng = new Rng(77);
        var items = new List<RockItem>();

        // Slabs that fell to the foot of the right shoulder and the left edge of the opening
        ReadOnlySpan<double> places = [21, 27, 36];
        for (var i = 0; i < 34; i++)
        {
            var x = MiddleX + places[i % 3] + (rng.Next() + rng.Next() - 1) * 6;
            var z = MiddleZ + 10;
            while (z > MiddleZ - 4 && Height(x, z, Ground(x, z)) - Ground(x, z) < 0.45) z -= 0.4;
            var south = z + 2.6 * Math.Pow(rng.Next(), 1.7);
            var size = 0.7 + 2.1 * Math.Pow(rng.Next(), 1.8);
            Lay(x, south, size, i % 4 != 0 ? 0.32 + 0.14 * rng.Next() : 0.7);
        }
        foreach (var (x, z, size) in ((double, double, double)[])[(-16.5, 3.6, 2.4), (-18.6, 5.2, 1.7), (-15, 6.6, 1.3), (-20.8, 3.9, 2.0)])
            Lay(MiddleX + x, MiddleZ + z, size, 0.36);
        for (var side = -1; side <= 1; side += 2)
        {
            for (var i = 0; i < 26; i++)
            {
                var q = rng.Next();
                var x = MiddleX + side * (22 + 22 * q) + (rng.Next() - 0.5) * 3;
                var z = MiddleZ + 3 + 9 * rng.Next();
                Lay(x, z, 0.35 + 1.9 * Math.Pow(rng.Next(), 3));
            }
        }
        for (var i = 0; i < 44; i++)
        {
            double a = (rng.Next() - 0.5) * 44, q = rng.Next();
            Lay(MiddleX + a, MiddleZ + 2 + 13 * q * q + Math.Abs(a) * 0.1, 0.25 + 1.5 * Math.Pow(rng.Next(), 3.2));
        }
        Lay(MiddleX - 13.5, MiddleZ + 5.5, 2.6);
        Lay(MiddleX - 10.6, MiddleZ + 6.6, 1.3);
        Lay(MiddleX + 17.5, MiddleZ + 4.5, 2.1);
        return items;

        void Lay(double x, double z, double size, double flat = 0)
        {
            // The way in stays free.
            if (Math.Abs(x - (MiddleX + 6)) < 5.5 && z > MiddleZ - 4) return;
            foreach (var other in items) if (MathX.Hypot(other.X - x, other.Z - z) < (other.Size + size) * 0.45) return;
            double before = Ground(x, z), y = Height(x, z, before);
            // On the wedge of sand, not below it
            if (y - before > 1.6) return;
            var turn = rng.Next() * 6.28;
            var variant = (int)Math.Floor(rng.Next() * 8);
            var sink = flat != 0 ? 0.02 + 0.05 * rng.Next() : 0.14 + 0.16 * rng.Next();
            items.Add(new RockItem(x, z, size, turn, variant, sink, flat != 0 ? flat : 0.75 + 0.3 * rng.Next(), y));
        }
    }
}
