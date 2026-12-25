using Echolot.Core.Maths;

namespace Echolot.Core.World;

/// <summary>
/// Port of the far shadows of Terrain in src/render/terrain.ts: three height maps of shadow edges around the camera, since
/// mountains throw shadows that are kilometres long. Decides when a map is due and answers how much sun a point gets.
/// </summary>
public sealed class FarShadows
{
    public const int Maps = 3;
    /// <summary>Points along an edge of a map.</summary>
    public const int Size = 384;

    private sealed class Patch
    {
        public double Half;
        public DVec3 Center, East, North, Sun;
        public float[]? Data;
        public bool Busy;
    }

    private readonly Patch[] _patches = new Patch[Maps];
    private readonly double _radius;

    /// <summary>Radius of the sun's disc in rad.</summary>
    public double SunAngle { get; private set; } = 0.00465;

    public FarShadows(double radius)
    {
        _radius = radius;
        double[] halves = [6000, 48000, Math.Min(400000, radius * 0.55)];
        for (var k = 0; k < Maps; k++) _patches[k] = new Patch { Half = Math.Min(halves[k], radius * 0.55) };
    }

    /// <summary>Centre of map k relative to the camera, and R/half for the shader; 0 = no map yet.</summary>
    public (DVec3 Center, double Scale) Origin(int k, in DVec3 camera)
    {
        var p = _patches[k];
        return p.Data is null ? (DVec3.Zero, 0) : (p.Center - camera, _radius / p.Half);
    }

    public (DVec3 East, DVec3 North, DVec3 Up) Axes(int k) => (_patches[k].East, _patches[k].North, _patches[k].Center / _radius);

    /// <summary>Requests what is due, coarse maps first: the finer ones take the shadows from outside from them.</summary>
    public void Update(WorldModel world, in DVec3 camera, TileWorkers workers)
    {
        var sun = world.SunDir;
        SunAngle = 0.00465 * (1.496e11 / world.SunDist);
        var distance = camera.Length;
        var below = camera * (_radius / distance);
        var wait = false;
        for (var k = Maps - 1; k >= 0; k--)
        {
            var p = _patches[k];
            if (!p.Busy && !wait)
            {
                double moved = 9, turned = 9;
                if (p.Data is not null)
                {
                    moved = below.DistanceTo(p.Center) / p.Half;
                    turned = 1 - p.Sun.Dot(sun);
                }
                if ((moved > 0.32 || turned > 6e-6) && (k == Maps - 1 || distance - _radius < p.Half * 3))
                {
                    var up = below.Normalized();
                    var (east, north) = MathX.EastNorth(up);
                    p.Busy = true;
                    workers.Request(new ShadeJob(k, Size, p.Half, up, east, north, sun));
                }
            }
            wait |= p.Busy;
            // A jump in time: shadows of the old sun (such as night) are worse than none.
            if (p.Data is not null && 1 - p.Sun.Dot(sun) > 1e-3) p.Data = null;
        }
        Settled = !wait;
    }

    /// <summary>No map is due or being built.</summary>
    public bool Settled { get; private set; }

    /// <summary>Takes a finished map; whoever draws uploads its data.</summary>
    public void Take(ShadeData shade)
    {
        var job = shade.Job;
        var p = _patches[job.K];
        p.Busy = false;
        p.Center = job.Up * _radius;
        p.East = job.East;
        p.North = job.North;
        p.Sun = job.Sun;
        p.Data = shade.Data;
    }

    /// <summary>Share of the sun 0…1 that mountains leave at a true position.</summary>
    public double SunLit(in DVec3 pos)
    {
        var length = pos.Length;
        foreach (var p in _patches)
        {
            if (p.Data is not { } data) continue;
            double x = pos.Dot(p.East) / length * _radius / p.Half * 0.5 + 0.5, y = pos.Dot(p.North) / length * _radius / p.Half * 0.5 + 0.5;
            if (x < 0.02 || y < 0.02 || x > 0.98 || y > 0.98 || pos.Dot(p.Center) < 0) continue;
            double a = x * Size - 0.5, b = y * Size - 0.5;
            int i = (int)Math.Floor(a), j = (int)Math.Floor(b), o = (j * Size + i) * 2;
            double fx = a - i, fy = b - j;
            double Sample(int c) => (data[o + c] * (1 - fx) + data[o + 2 + c] * fx) * (1 - fy)
                + (data[o + Size * 2 + c] * (1 - fx) + data[o + Size * 2 + 2 + c] * fx) * fy;
            var z = pos.Dot(p.Center) / _radius - _radius;
            var tolerance = 0.3 + p.Half * 0.1 / Size;
            var blur = Sample(1) * SunAngle + 0.5 * tolerance;
            var v = MathX.Saturate((z - Sample(0) + tolerance) / (2 * blur) + 0.5);
            return v * v * (3 - 2 * v);
        }
        return 1;
    }
}
