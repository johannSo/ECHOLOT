using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>Ring on a prospector that fills up while the beam works, and above it a pip for every hit it needs (.gr and .pp in src/ui/style.css).</summary>
public sealed partial class GaugeRing : Control
{
    private const float FadeTime = 0.18f, GrowTime = 0.22f, PipTime = 0.25f;
    private static readonly Color Back = new(3 / 255f, 4 / 255f, 5 / 255f, 0.6f), Rim = new(3 / 255f, 4 / 255f, 5 / 255f, 0.45f), Full = new("fff2dd");
    private readonly Pips _pips = new();
    private readonly Circle _circle = new();
    private float _open, _alpha;

    public GaugeRing()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _circle.Scale = new Vector2(1.25f, 1.25f);
        _circle.Modulate = Colors.Transparent;
        AddChild(_circle);
        AddChild(_pips);
    }

    public void Fit(in Metrics m)
    {
        (_circle.M, _pips.M) = (m, m);
        _circle.QueueRedraw();
        _pips.QueueRedraw();
    }

    /// <summary>For tests: how full a pip is drawn, 0…1.</summary>
    public float PipFull(int pip) => _pips.FullOf(pip);

    public void Follow(MarkerView v, float real)
    {
        if (v.Radius != _circle.Radius || v.Fill != _circle.Fill)
        {
            (_circle.Radius, _circle.Fill) = (v.Radius, v.Fill);
            _circle.QueueRedraw();
        }
        _pips.Follow(v, real);
        var goal = v.Open ? 1 : 0;
        if (_open == goal && _alpha == goal) return;
        _open = Mathf.MoveToward(_open, goal, real / GrowTime);
        _alpha = Mathf.MoveToward(_alpha, goal, real / FadeTime);
        var scale = 1 + 0.25f * Mathf.Pow(1 - _open, 3);
        _circle.Scale = new Vector2(scale, scale);
        _circle.Modulate = new Color(1, 1, 1, _alpha);
    }

    private sealed partial class Circle : Control
    {
        public Metrics M;
        public double Radius, Fill;

        public Circle() => MouseFilter = MouseFilterEnum.Ignore;

        public override void _Draw()
        {
            // The circle has 42 % of the width of its box.
            var radius = 0.84f * (float)Radius;
            var points = Mathf.Clamp((int)(radius * Mathf.Tau / 5), 24, 160);
            DrawArc(Vector2.Zero, radius, 0, Mathf.Tau, points, Back, 0.5f * M.Rem, true);
            DrawArc(Vector2.Zero, radius, 0, Mathf.Tau, points, Style.DimHud, M.Line, true);
            if (Fill <= 0) return;
            var part = Mathf.Min(1, (float)Fill);
            DrawArc(Vector2.Zero, radius, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * part, Mathf.Max(3, (int)(points * part)), Style.Sig.Lerp(Full, 0.7f * part), 0.28f * M.Rem, true);
        }
    }

    private sealed partial class Pips : Control
    {
        public Metrics M;
        private int _count, _lit;
        private double _radius;
        private float[] _full = [];

        public Pips() => MouseFilter = MouseFilterEnum.Ignore;

        /// <summary>A hit fills its pip within a quarter of a second; only the border changes at once.</summary>
        public void Follow(MarkerView v, float real)
        {
            var changed = v.Pips != _count || v.PipsOn != _lit || v.Radius != _radius;
            var fresh = v.Pips != _count;
            if (_full.Length < v.Pips) _full = new float[v.Pips];
            (_count, _lit, _radius) = (v.Pips, v.PipsOn, v.Radius);
            for (var i = 0; i < _count; i++)
            {
                var goal = i < _lit ? 1 : 0;
                if (_full[i] == goal) continue;
                _full[i] = fresh ? goal : Mathf.MoveToward(_full[i], goal, real / PipTime);
                changed = true;
            }
            if (changed) QueueRedraw();
        }

        public float FullOf(int pip) => _full[pip];

        public override void _Draw()
        {
            float r = M.Rem, step = 1.12f * r, border = Mathf.Max(1.5f, 0.1f * r);
            var half = 0.31f * Mathf.Sqrt2 * r;
            // Above the funnel: below it would lie on the lamp.
            var at = new Vector2(-(_count - 1) * step / 2, -2.2f * (float)_radius - 0.61f * r);
            for (var i = 0; i < _count; i++)
            {
                Edge(at, half + 0.05f * Mathf.Sqrt2 * r, 0.1f * r, Rim);
                if (_full[i] >= 1) Pen.Diamond(this, at, half, Style.Sig);
                else
                {
                    // The picture shows through.
                    Pen.Diamond(this, at, half - border * Mathf.Sqrt2, Back.Lerp(Style.Sig, _full[i]));
                    Edge(at, half - border / 2 * Mathf.Sqrt2, border, i < _lit ? Style.Sig : Style.Ink);
                }
                at.X += step;
            }
        }

        private readonly Vector2[] _edge = new Vector2[6];

        private void Edge(Vector2 at, float half, float width, Color color)
        {
            // Starts in the middle of a side, so that all four corners are joined.
            (_edge[0], _edge[1], _edge[2]) = (at + new Vector2(half / 2, -half / 2), at + new Vector2(half, 0), at + new Vector2(0, half));
            (_edge[3], _edge[4], _edge[5]) = (at + new Vector2(-half, 0), at + new Vector2(0, -half), _edge[0]);
            DrawPolyline(_edge, color, width, true);
        }
    }
}
