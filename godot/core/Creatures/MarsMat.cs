using Echolot.Core.Maths;

namespace Echolot.Core.Creatures;

/// <summary>Settings of <see cref="MarsMat"/>.</summary>
public sealed record MarsMatOptions
{
    /// <summary>Size of the patch in m.</summary>
    public double Width { get; init; } = 3.2;
    public double Height { get; init; } = 2.4;
    public uint Seed { get; init; } = 9;
    /// <summary>Lays the patch onto a rock: point and normal at u, v (0…1).</summary>
    public required Func<double, double, (DVec3 Pos, DVec3 Normal)> Surface { get; init; }
    public int Segments { get; init; } = 190;
    public int Knobs { get; init; } = 640;
    /// <summary>Seconds in full light until it has retreated, and until it has grown back.</summary>
    public double Retreat { get; init; } = 7;
    public double Regrow { get; init; } = 80;
}

/// <summary>
/// Port of src/entities/creatures/mars_mat.ts without its shaders: the rust veil of Mars, a living film on shaded rock that
/// slowly creeps away from the lamp. Two calls to draw: the veil and the small knobs on its ridges.
/// </summary>
public sealed class MarsMat : ICreature
{
    /// <summary>Cells in which the light is remembered.</summary>
    public const int CellsX = 72, CellsY = 54;
    /// <summary>Light is only added up this often, in s.</summary>
    private const double Step = 0.05;
    private const int KnobSides = 8, KnobRows = 7;

    private readonly double _retreat, _regrow;
    private readonly float[] _values = new float[CellsX * CellsY];
    private readonly float[] _points = new float[CellsX * CellsY * 3], _normals = new float[CellsX * CellsY * 3];
    private double _waiting;

    /// <summary>uSize and uSeed of the shaders.</summary>
    public double Width { get; }
    public double Height { get; }
    public double Seed { get; }
    /// <summary>Position, normal and uv.</summary>
    public MeshData Veil { get; }
    /// <summary>One knob at the origin, 0 … 1.68 high, with normals that are not of unit length.</summary>
    public MeshData Knob { get; }
    /// <summary>Per knob: place and size (4), normal and random number (4), uv in the veil (2).</summary>
    public float[] KnobPlaces { get; }
    public float[] KnobNormals { get; }
    public float[] KnobUvs { get; }

    /// <summary>Retreat 0…255 of every cell for the shaders.</summary>
    public byte[] State { get; } = new byte[CellsX * CellsY];
    /// <summary>Counts up whenever <see cref="State"/> has other numbers than before.</summary>
    public int Changed { get; private set; }
    /// <summary>uTime.</summary>
    public double Time { get; private set; }
    /// <summary>Mean retreat 0…1.</summary>
    public double Exposure { get; private set; }
    public IReadOnlyList<float> Values => _values;
    public IReadOnlyList<float> CellPoints => _points;
    public IReadOnlyList<float> CellNormals => _normals;
    public bool Gone { get; private set; }

    public MarsMat(MarsMatOptions o)
    {
        (Width, Height, Seed) = (o.Width, o.Height, o.Seed * 0.137);
        (_retreat, _regrow) = (o.Retreat, o.Regrow);
        for (var j = 0; j < CellsY; j++)
        {
            for (var i = 0; i < CellsX; i++)
            {
                var (p, n) = o.Surface((i + 0.5) / CellsX, (j + 0.5) / CellsY);
                Put(_points, (j * CellsX + i) * 3, p);
                Put(_normals, (j * CellsX + i) * 3, n);
            }
        }

        var veil = new GeoBuilder(("position", 3), ("normal", 3), ("uv", 2));
        veil.Grid(o.Segments, (int)MathX.Round(o.Segments * o.Height / o.Width), (u, v, _, _, to) =>
        {
            var (p, n) = o.Surface(u, v);
            (to[0], to[1], to[2], to[3], to[4], to[5], to[6], to[7]) = (p.X, p.Y, p.Z, n.X, n.Y, n.Z, u, v);
        });
        Veil = veil.Build();
        Knob = MakeKnob();
        KnobPlaces = new float[o.Knobs * 4];
        KnobNormals = new float[o.Knobs * 4];
        KnobUvs = new float[o.Knobs * 2];
        PlaceKnobs(o);
    }

    private static void Put(float[] to, int at, in DVec3 v) => (to[at], to[at + 1], to[at + 2]) = ((float)v.X, (float)v.Y, (float)v.Z);

    private static MeshData MakeKnob()
    {
        var b = new GeoBuilder(("position", 3), ("normal", 3));
        b.Grid(KnobSides, KnobRows, (_, _, i, j, to) =>
        {
            double t = (double)j / KnobRows * 2.35, angle = (double)i / KnobSides * 6.2832, r = Math.Sin(2.35 - t);
            var y = 1.3 - (0.62 - Math.Cos(2.35 - t));
            (to[0], to[1], to[2], to[3], to[4], to[5]) = (r * Math.Cos(angle), y, r * Math.Sin(angle), r * Math.Cos(angle), y - 0.68, r * Math.Sin(angle));
        });
        return b.Build();
    }

    /// <summary>Rows of knobs along seams that wander over the veil.</summary>
    private void PlaceKnobs(MarsMatOptions o)
    {
        var random = new Rng(o.Seed);
        var count = o.Knobs;
        for (var k = 0; k < count;)
        {
            double u = 0.18 + 0.64 * random.Next(), v = 0.18 + 0.64 * random.Next(), direction = random.Next() * 6.283;
            var length = 14 + (int)Math.Floor(random.Next() * 34);
            var size = 0.55 + 0.75 * random.Next();
            for (var q = 0; q < length && k < count; q++)
            {
                direction += (random.Next() - 0.5) * 0.7;
                u += Math.Cos(direction) * 0.011 / Width;
                v += Math.Sin(direction) * 0.011 / Height;
                if (u < 0.06 || u > 0.94 || v < 0.06 || v > 0.94) break;
                double uu = u + (random.Next() - 0.5) * 0.012 / Width, vv = v + (random.Next() - 0.5) * 0.012 / Height;
                var (p, n) = o.Surface(uu, vv);
                var middle = Math.Sin(Math.PI * (q + 0.5) / length);
                var x = random.Next();
                Put(KnobPlaces, k * 4, p);
                KnobPlaces[k * 4 + 3] = (float)((0.0034 + 0.0062 * x * x) * size * (0.5 + 0.7 * middle));
                Put(KnobNormals, k * 4, n);
                KnobNormals[k * 4 + 3] = (float)random.Next();
                KnobUvs[k * 2] = (float)uu;
                KnobUvs[k * 2 + 1] = (float)vv;
                k++;
            }
        }
    }

    public void Update(double dt, CreatureContext context)
    {
        Time = context.Time;
        _waiting += dt;
        if (_waiting < Step) return;
        var h = Math.Min(_waiting, 0.5);
        _waiting = 0;
        DVec3 lamp = context.LampPos, direction = context.LampDir;
        double up = h / _retreat, down = h / _regrow, sum = 0;
        var changed = false;
        for (var i = 0; i < _values.Length; i++)
        {
            double light = 0;
            if (context.LampOn)
            {
                double x = _points[i * 3] - lamp.X, y = _points[i * 3 + 1] - lamp.Y, z = _points[i * 3 + 2] - lamp.Z, d = MathX.Hypot(x, y, z) + 1e-4;
                var cosine = (x * direction.X + y * direction.Y + z * direction.Z) / d;
                var facing = -(x * _normals[i * 3] + y * _normals[i * 3 + 1] + z * _normals[i * 3 + 2]) / d;
                light = MathX.Smoothstep(0.90, 0.985, cosine) * Math.Min(1, 6 / (d * d)) * Math.Min(1, Math.Max(0, facing) * 1.6);
            }
            double value = _values[i];
            _values[i] = (float)(light > value ? Math.Min(light, value + up * light) : Math.Max(light, value - down));
            sum += _values[i];
            var state = (byte)MathX.Round(_values[i] * 255.0);
            changed |= state != State[i];
            State[i] = state;
        }
        Exposure = sum / _values.Length;
        if (changed) Changed++;
    }

    public void Dispose() => Gone = true;
}
