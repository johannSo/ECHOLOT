using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Game;

// Port of the calculating part of src/entities/footprints.ts

/// <summary>Ring of instances for the renderer: every row has Stride floats. The changed rows are marked until Uploaded.</summary>
public sealed class InstanceRing(int capacity, int stride)
{
    public readonly float[] Data = new float[capacity * stride];
    public int Capacity => capacity;
    public int Stride => stride;
    /// <summary>First changed row and number of rows, going around at the end.</summary>
    public int ChangedFrom { get; private set; }
    public int Changed { get; private set; }

    public Span<float> Row(int i) => Data.AsSpan(i * stride, stride);

    public Span<float> Write(int i)
    {
        if (Changed == 0) ChangedFrom = i;
        else if (Changed < capacity && i != (ChangedFrom + Changed) % capacity) AllChanged();   // began anew before the renderer came
        Changed = Math.Min(capacity, Changed + 1);
        return Row(i);
    }

    public void AllChanged() => (ChangedFrom, Changed) = (0, capacity);
    /// <summary>The renderer has copied the changed rows.</summary>
    public void Uploaded() => Changed = 0;
}

/// <summary>Prints in the ground, dust from the boots and the thin beams of the cold gas jets.</summary>
/// <remarks>
/// The Godot side draws Prints at PrintAnchor (textures and shader PV/PF) and Dust at DustAnchor (points, shader DV/DF)
/// with the values below; the particles move in the shader, from their start values and the game time modulo 4096.
/// </remarks>
public sealed class Footprints(GameCore g) : IGameSystem
{
    public const int MaxPrints = 400, MaxDust = 4000;
    private const float Never = -1000;

    public string Name => "footprints";

    /// <summary>Rows: position relative to PrintAnchor (3), direction (3), normal (3), side −1 left / 1 right, strength, time, random (4).</summary>
    public InstanceRing Prints { get; } = new(MaxPrints, 13);
    /// <summary>Rows: position relative to DustAnchor (3), velocity (3), birth, life, size, random (4), opacity, growth, light, 0 dust / 1 gas (4).</summary>
    public InstanceRing Dust { get; } = new(MaxDust, 14);
    public int Count { get; private set; }
    /// <summary>True positions the rows are relative to.</summary>
    public DVec3 PrintAnchor { get; private set; }
    public DVec3 DustAnchor { get; private set; }
    public bool PrintsVisible { get; private set; }
    public bool DustVisible { get; private set; }

    /// <summary>Softness of the ground, 0 = no prints, and dust per step.</summary>
    public double Soft { get; private set; } = 1;
    public double Dusty { get; private set; } = 1;
    /// <summary>Drag of the air on the dust, 1/s, and wind in m/s.</summary>
    public double Drag { get; private set; }
    public DVec3 Wind { get; private set; }
    /// <summary>Colours: single grains, and churned ground around a print.</summary>
    public DVec3 DustColor { get; private set; }
    public DVec3 ChurnColor { get; private set; }

    private int _nextPrint, _nextDust;
    private double _lastDust = -99, _jets;
    private bool _airless = true;

    public GameTask Init()
    {
        ClearDust();
        g.Events.On<StepEvent>("step", OnStep);
        g.Events.On("surface", _ => Setup());
        Setup();
        return GameTask.Completed;
    }

    private void Setup()
    {
        var body = g.World.Ref;
        var style = body.Style ?? "ice";
        (Soft, Dusty) = style switch
        {
            "moon" or "mercury" => (1, 1),
            "callisto" => (0.9, 0.9),
            "miranda" => (0.9, 1),
            "mars" => (0.85, 0.8),
            "enceladus" => (0.95, 1),
            "triton" => (0.6, 0.7),
            "ganymede" => (0.6, 0.6),
            "io" => (0.7, 0.7),
            "titan" => (0.35, 0.12),
            "europa" => (0, 0.25),
            _ => (0.5, 0.4),
        };
        var look = Looks.Get(style);
        var tint = new DVec3(look.Tint[0], look.Tint[1], look.Tint[2]);
        // Single grains scatter more light than the porous ground.
        DustColor = tint * (tint.X < 0.2 ? 5.5 : tint.X < 0.4 ? 2.6 : 1.6);
        ChurnColor = style == "mars" ? new(0.6, 0.53, 0.47) : look.Sss > 0.2 ? new(0.76, 0.82, 0.9) : new(0.44, 0.435, 0.43);
        var pressure = body.Atmo?.P0 ?? 0;
        _airless = pressure < 50;
        Drag = _airless ? 0 : pressure > 1e4 ? 5 : 2.6;
        Clear();
    }

    public void Clear() => Count = _nextPrint = 0;

    public void OnRef(string from, string to)
    {
        Clear();
        _lastDust = -99;
    }

    private void ClearDust()
    {
        for (var i = 0; i < MaxDust; i++) Dust.Row(i)[6] = Never;
        Dust.AllChanged();
    }

    /// <summary>The anchor follows, so that floats stay exact.</summary>
    private void Rebase(in DVec3 p)
    {
        if (Count > 0 && PrintAnchor.DistanceToSq(p) < 4e6) return;
        if (Count > 0)
        {
            var d = PrintAnchor - p;
            for (var i = 0; i < Count; i++)
            {
                var row = Prints.Row(i);
                row[0] = (float)(row[0] + d.X);
                row[1] = (float)(row[1] + d.Y);
                row[2] = (float)(row[2] + d.Z);
            }
            Prints.AllChanged();
            _lastDust = -99;
        }
        PrintAnchor = p;
    }

    /// <summary>Sets a print: true position, direction of walking, normal of the ground.</summary>
    public void Add(in DVec3 pos, in DVec3 dir, in DVec3 normal, bool left, double strength)
    {
        if (g.Terrain is not { } terrain) return;
        Rebase(pos);
        var i = _nextPrint;
        _nextPrint = (i + 1) % MaxPrints;
        Count = Math.Min(MaxPrints, Count + 1);
        var random = 0.2 + g.Rng.Next() * 0.8;
        var row = Prints.Write(i);
        Put(row, 0, pos * ((g.World.Ref.R + terrain.HeightAt(pos)) / pos.Length) - PrintAnchor);
        Put(row, 3, dir);
        Put(row, 6, normal);
        Put(row, 9, left ? -1 : 1, strength, g.Time, left ? -random : random);
    }

    private static void Put(Span<float> row, int at, in DVec3 v) => (row[at], row[at + 1], row[at + 2]) = ((float)v.X, (float)v.Y, (float)v.Z);
    private static void Put(Span<float> row, int at, double a, double b, double c, double d) =>
        (row[at], row[at + 1], row[at + 2], row[at + 3]) = ((float)a, (float)b, (float)c, (float)d);

    /// <summary>A step, also of another player (phase G). Moves the point of the event onto the ground.</summary>
    public void OnStep(StepEvent e)
    {
        if (e.Surface is Surface.Metal or Surface.Rock || e.Kind == StepKind.Ladder || g.Terrain is not { } terrain) return;
        var up = e.Pos.Normalized();
        e.Pos = e.Pos.WithLength(g.World.Ref.R + terrain.HeightAt(e.Pos));
        var normal = terrain.NormalAt(e.Pos, 0.22);
        if (Soft > 0 && normal.Dot(up) > 0.84 && e.Kind is StepKind.Walk or StepKind.Lope or StepKind.Land)
        {
            var angle = (g.Rng.Next() - 0.5) * 0.12 + (e.Foot == Foot.L ? 0.1 : -0.1);
            var dir = (e.Dir * Math.Cos(angle)).AddScaled(e.Dir.Cross(up), -Math.Sin(angle));
            Add(e.Pos, dir, normal, e.Foot == Foot.L, Soft * (0.86 + 0.14 * e.Power));
        }
        if (Dusty > 0) Kick(e, up, normal);
    }

    /// <summary>Without air dust follows exact parabolas, in air it is slowed down and drifts away.</summary>
    private void Kick(StepEvent e, in DVec3 up, in DVec3 normal)
    {
        if (g.Get<Eva>("eva") is not { } eva) return;
        var rng = g.Rng;
        var gravity = eva.Grav;
        var size = e.Kind switch { StepKind.Land => 1.7, StepKind.Jump => 1.5, StepKind.Lope => 1, StepKind.Scuff => 1.2, _ => 0.55 };
        var count = (int)MathX.Round((_airless ? 210 : 34) * Dusty * size * (0.4 + e.Power));
        double light = eva.ClearRay(e.Pos.AddScaled(up, 0.25), g.World.SunDir, 40) < 39 ? 0 : 1;
        var speed = e.Vel.Length;
        var forward = speed > 0.2 ? e.Vel.AddScaled(up, -e.Vel.Dot(up)).Normalized() : e.Dir;
        var side = forward.Cross(up);
        var radial = e.Kind is StepKind.Land or StepKind.Jump;
        // Slower in low gravity: the dust does not fly out of sight.
        var fastest = (_airless ? 0.42 + 0.34 * Math.Sqrt(gravity) : 0.7) * (0.6 + 0.9 * e.Power);
        for (var i = 0; i < count; i++)
        {
            var angle = rng.Next() * 6.283;
            var w = (rng.Next() + rng.Next() + rng.Next()) / 1.5 - 1;
            var rise = 0.16 + 0.75 * rng.Next() * rng.Next();
            var dir = radial ? (forward * Math.Cos(angle)).AddScaled(side, Math.Sin(angle)) : (forward * 0.9).AddScaled(side, w * 0.95).Normalized();
            var from = e.Pos.AddScaled(dir, radial ? 0.12 : 0.1 + 0.08 * rng.Next()).AddScaled(side, radial ? 0 : w * 0.05).AddScaled(normal, 0.012);
            var v = fastest * (0.35 + 0.95 * rng.Next());
            var velocity = (dir * (v * Math.Cos(rise))).AddScaled(up, v * Math.Sin(rise));
            if (!radial) velocity = velocity.AddScaled(forward, 0.12 * speed);
            var fine = i % 3 != 0;
            if (_airless)
            {
                var life = Math.Min(9, (2 * velocity.Dot(up) + 0.02) / gravity + 0.02);
                Emit(from, velocity, life, fine ? 0.014 + 0.022 * rng.Next() : 0.003 + 0.004 * rng.Next(), fine ? 0.2 : 0.9, fine ? 0.11 : 0, light, 0);
            }
            else
            {
                Emit(from, velocity, fine ? 1.1 + 1.4 * rng.Next() : 0.35, fine ? 0.07 + 0.09 * rng.Next() : 0.004 + 0.004 * rng.Next(), fine ? 0.05 : 0.7, fine ? 0.22 : 0, light, 0);
            }
        }
    }

    private void Emit(in DVec3 pos, in DVec3 velocity, double life, double size, double opacity, double growth, double light, double kind)
    {
        if (g.Time - _lastDust > 12)
        {
            DustAnchor = pos;
            _nextDust = 0;
            ClearDust();
        }
        _lastDust = g.Time;
        var i = _nextDust;
        _nextDust = (i + 1) % MaxDust;
        var row = Dust.Write(i);
        Put(row, 0, pos - DustAnchor);
        Put(row, 3, velocity);
        Put(row, 6, g.Time % 4096, life, size, g.Rng.Next());
        Put(row, 10, opacity, growth, light, kind);
    }

    /// <summary>Cold gas: short beams of ice crystals, hardly visible.</summary>
    private void Jets(double dt)
    {
        if (g.Get<Eva>("eva") is not { Active: true } e || e.Jet.LengthSq < 0.03) return;
        var rng = g.Rng;
        _jets += dt * 150 * Math.Min(1, e.Jet.Length * 1.6);
        var side = e.Face.Cross(e.Up);
        var jet = e.Jet.Normalized();
        while (_jets > 1)
        {
            _jets--;
            var s = rng.Next() < 0.5 ? -1 : 1;
            var from = e.Pos.AddScaled(e.Up, 1.32 - 0.2 * jet.Dot(e.Up)).AddScaled(e.Face, -0.33).AddScaled(side, s * 0.24);
            var v = jet * -(7 + 6 * rng.Next());
            v.X += rng.Next() - 0.5;
            v.Y += rng.Next() - 0.5;
            v.Z += rng.Next() - 0.5;
            Emit(from, v + e.Vel, 0.16 + 0.14 * rng.Next(), 0.018, 0.07, 0.9, 1, 1);
        }
    }

    public void Late(double dt)
    {
        Jets(dt);
        PrintsVisible = Count > 0 && g.SurfaceReady && g.World.Camera.DistanceTo(PrintAnchor) < 3500;
        DustVisible = g.Time - _lastDust < 10;
        if (!DustVisible) return;
        var up = DustAnchor.Normalized();
        Wind = _airless ? DVec3.Zero : new DVec3(up.Z, 0, -up.X).Normalized() * (g.World.Ref.Id == "titan" ? 0.4 : 1.6);
    }
}
