using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story.Coop;

/// <summary>
/// Port of the class LightRing in src/story/crew/ringe.ts: a circle of light on the ice (CREW.md 9.2). Whoever steps into it says
/// by that what they want; the more stand in it, the brighter it is. It lies on the terrain without lighting it.
/// </summary>
/// <remarks>
/// The Godot side draws every ring in <see cref="StorySystem.Rings"/>: a strip of <see cref="Parts"/> × 7 points around
/// <see cref="At"/>, additive, without writing depth, seen from both sides.
/// </remarks>
public sealed class LightRing : IDisposable
{
    public const int Parts = 128;
    /// <summary>The points across: distance from the line, −1…1.</summary>
    public static readonly IReadOnlyList<double> Across = [-1, -0.45, -0.15, 0, 0.15, 0.45, 1];
    /// <summary>Half the width of the strip, m.</summary>
    private const double Width = 0.55;

    private readonly GameCore g;
    private readonly Func<DVec3?> _pos;
    private readonly double _r, _over;
    private double _shown;

    /// <param name="pos">True place; may be known only later.</param>
    /// <param name="over">So high the place lies above the surface, m.</param>
    public LightRing(GameCore game, Func<DVec3?> pos, double r, DVec3 color, double over = 0)
    {
        g = game;
        _pos = pos;
        _r = r;
        _over = over;
        Color = color;
        g.Get<StorySystem>("story")?.Rings.Add(this);
    }

    public DVec3 Color { get; }
    /// <summary>It lies on the terrain; <see cref="Points"/> and <see cref="At"/> do not change any more.</summary>
    public bool Made { get; private set; }
    /// <summary>True place of the middle.</summary>
    public DVec3 At { get; private set; }
    /// <summary>
    /// Points relative to <see cref="At"/>, x y z, (<see cref="Parts"/> + 1) rows of 7. Row i has the angle i / Parts · 2π.
    /// </summary>
    public float[] Points { get; private set; } = [];
    public bool Visible => _shown > 0.01;
    /// <summary>Brightness of the light, times the reference brightness of the picture (uL).</summary>
    public double Light => g.Pipeline.RefLum * 0.5 * _shown;
    /// <summary>How many stand in it, 0…1 (uW).</summary>
    public double Glow { get; private set; }
    /// <summary>Own clock, s (uT).</summary>
    public double Time { get; private set; }

    /// <summary>Lays the circle onto the terrain.</summary>
    private void Build(in DVec3 p)
    {
        if (g.Terrain is not { } terrain) return;
        var radius = g.World.Ref.R;
        At = p;
        // The clear ice is a surface of its own above the terrain.
        var least = p.Length - _over;
        var (east, north) = MathX.EastNorth(p.Normalized());
        var points = new float[(Parts + 1) * Across.Count * 3];
        var n = 0;
        for (var i = 0; i <= Parts; i++)
        {
            var a = (double)i / Parts * Math.PI * 2;
            foreach (var w in Across)
            {
                var d = _r + w * Width;
                var q = p.AddScaled(east, Math.Sin(a) * d).AddScaled(north, Math.Cos(a) * d);
                q = q.WithLength(Math.Max(radius + terrain.HeightAt(q), least) + 0.03) - p;
                points[n++] = (float)q.X;
                points[n++] = (float)q.Y;
                points[n++] = (float)q.Z;
            }
        }
        Points = points;
        Made = true;
    }

    /// <summary>Per frame.</summary>
    /// <param name="n">So many stand in it; a little more for whoever has claimed it for good.</param>
    /// <param name="on">Shown at all.</param>
    public void Update(double dt, double n, bool on = true)
    {
        if (!Made)
        {
            if (_pos() is not { } p) return;
            Build(p);
            if (!Made) return;
        }
        Time += dt;
        _shown = MathX.Damp(_shown, on ? 1 : 0, 2, dt);
        Glow = MathX.Damp(Glow, Math.Min(1, n * 0.45), 3, dt);
    }

    public void Dispose() => g.Get<StorySystem>("story")?.Rings.Remove(this);
}
