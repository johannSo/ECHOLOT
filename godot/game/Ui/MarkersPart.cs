using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>Draws the markers of <see cref="Markers"/>. A marker that only moves is not drawn again.</summary>
public sealed partial class MarkersPart(Markers markers) : Part
{
    private readonly List<MarkerNode> _nodes = [];
    private readonly ProgradeRing _ring = new();
    private int _version = -1;

    /// <summary>Without the ring that shows where the ship is flying: it belongs to the pilot.</summary>
    public bool HideFlight { get; set; }

    public override void _Ready() => AddChild(_ring);

    protected override void Arrange()
    {
        _ring.Fit(M);
        foreach (var node in _nodes) node.Fit(M);
    }

    public override void Tick(float real)
    {
        base.Tick(real);
        _ring.Tick(real);
    }

    public void Refresh(float real)
    {
        On = true;
        if (markers.ListVersion != _version)
        {
            _version = markers.ListVersion;
            for (var i = _nodes.Count - 1; i >= 0; i--)
            {
                if (markers.Views.Contains(_nodes[i].View)) continue;
                _nodes[i].QueueFree();
                _nodes.RemoveAt(i);
            }
            foreach (var view in markers.Views)
            {
                if (_nodes.Exists(n => n.View == view)) continue;
                var node = new MarkerNode(view);
                AddChild(node);
                node.Fit(M);
                _nodes.Add(node);
            }
        }
        foreach (var node in _nodes) node.Follow(real);
        _ring.Follow(markers);
        if (HideFlight) _ring.On = false;
    }
}

/// <summary>Label, plumb line and point of one marker; its origin is the point itself.</summary>
public sealed partial class MarkerNode(MarkerView view) : Control
{
    private readonly Arrow _arrow = new();
    private GaugeRing? _gauge;
    private Metrics _m;
    private Letters _name = null!, _distance = null!;
    private string _nameText = "", _distanceText = "";
    private MarkerEdge _edge;
    private double _up, _radius, _opacity = -1;
    private bool _quiet, _target, _below;
    /// <summary>A mark of a player: a ring closes in on it when it is new.</summary>
    private float _fresh;

    public MarkerView View { get; } = view;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _arrow.Color = View.Kind is "goal" or "target" or "gauge" ? Style.Sig : View.Color is { } color ? new Color(color) : Style.Ink;
        AddChild(_arrow);
        if (View.Kind == "gauge") AddChild(_gauge = new GaugeRing());
    }

    public void Fit(in Metrics m)
    {
        _m = m;
        _name = new Letters(View.Kind == "body" ? Style.Text : Style.Medium, m.Font(0.95f));
        _distance = new Letters(Style.Mono, m.Font(0.82f));
        _arrow.Radius = m.Rem / 2;
        _arrow.QueueRedraw();
        _gauge?.Fit(m);
        QueueRedraw();
    }

    public void Follow(float real)
    {
        var v = View;
        if (v.Opacity != _opacity)
        {
            _opacity = v.Opacity;
            Visible = _opacity > 0;
            Modulate = new Color(1, 1, 1, (float)_opacity);
        }
        if (!Visible) return;
        if (View.Kind == "crew" && _fresh < CloseIn)
        {
            _fresh = Mathf.Min(CloseIn, _fresh + real);
            QueueRedraw();
        }
        if (_gauge is not null)
        {
            // What comes back from the edge of the picture stands there as it is, without fading.
            var step = _gauge.Visible ? real : 1;
            _gauge.Visible = v.Edge == MarkerEdge.None;
            if (_gauge.Visible) _gauge.Follow(v, step);
        }
        var at = new Vector2(MathF.Round((float)v.X, 1), MathF.Round((float)v.Y, 1));
        if (at != Position) Position = at;
        if (v.Edge != MarkerEdge.None && Mathf.Abs(_arrow.Rotation - (float)v.Turn) > 0.004f) _arrow.Rotation = (float)v.Turn;
        if (ReferenceEquals(v.Name, _nameText) && ReferenceEquals(v.Distance.Text, _distanceText) && v.Edge == _edge && v.Up == _up && v.Radius == _radius && v.Quiet == _quiet && v.Target == _target && v.Below == _below) return;
        (_nameText, _distanceText, _edge, _up, _radius, _quiet, _target, _below) = (v.Name, v.Distance.Text, v.Edge, v.Up, v.Radius, v.Quiet, v.Target, v.Below);
        _arrow.Visible = _edge != MarkerEdge.None;
        if (View.Kind == "body") _arrow.Color = _target ? Style.Sig : Style.Ink;
        QueueRedraw();
    }

    private float NameHeight => 0.95f * 1.25f * _m.Rem;
    private float DistanceHeight => _distanceText.Length > 0 ? 0.82f * 1.3f * _m.Rem : 0;

    public override void _Draw()
    {
        var r = _m.Rem;
        var body = View.Kind == "body";
        // In the picture a gauge has only its ring, see GaugeRing.
        if (View.Kind == "gauge" && _edge == MarkerEdge.None)
        {
            if (View.Titled) Pen.Text(this, _name, Mathf.Round(-_name.Width(_nameText) / 2), _name.Baseline(-2.2f * (float)_radius - 1.35f * r - NameHeight, NameHeight), _nameText, Style.Ink, Halo.Marker);
            return;
        }
        if (_edge == MarkerEdge.None)
        {
            if (body) DrawArc(Vector2.Zero, (float)_radius, 0, Mathf.Tau, Mathf.Clamp((int)_radius * 2, 24, 128), _target ? Style.Sig : Style.Faint, _m.Line, true);
            else DrawPoint();
        }
        if (_quiet) return;
        float height = NameHeight + DistanceHeight;
        switch (_edge)
        {
            case MarkerEdge.Right: Label(-1.2f * r, -1.1f * r, 1); break;
            case MarkerEdge.Left: Label(1.2f * r, -1.1f * r, 0); break;
            case MarkerEdge.Top: Label(0, r, 0.5f); break;
            case MarkerEdge.Bottom: Label(0, -r - height, 0.5f); break;
            case MarkerEdge.None when body: Label((float)_radius + 0.55f * r, -0.62f * r, 0); break;
            case MarkerEdge.None when _below: Label(0, 3.1f * r + (float)_up, 0.5f); break;
            default: Label(0, -3.1f * r - (float)_up - height, 0.5f); break;
        }
    }

    private const float CloseIn = 0.5f;

    private void DrawPoint()
    {
        var r = _m.Rem;
        var color = View.Kind switch { "goal" => Style.Sig, "life" => Style.Ear, "crew" when View.Color is { } own => new Color(own), _ => Style.Ink };
        var length = 2.9f * r + (float)_up;
        var line = _m.Line;
        var top = _below ? 0 : -length;
        DrawRect(new Rect2(-line / 2 - 1, top, line + 2, length), new Color(0, 0, 0, 0.22f));
        DrawRect(new Rect2(-line / 2, top, line, length), new Color(color, 0.8f));
        if (View.Kind == "crew")
        {
            DrawCircle(Vector2.Zero, 0.35f * r, new Color(Style.Shade, 0.45f));
            DrawArc(Vector2.Zero, 0.3f * r, 0, Mathf.Tau, 24, color, Mathf.Max(1.5f, 0.11f * r), true);
            var left = 1 - _fresh / CloseIn;
            if (left > 0) DrawArc(Vector2.Zero, (0.35f + 1.6f * left * left) * r, 0, Mathf.Tau, 40, color, Mathf.Max(1, 0.15f * r * left), true);
            return;
        }
        if (View.Kind == "life")
        {
            DrawArc(Vector2.Zero, 0.34f * r, 0, Mathf.Tau, 24, new Color(0, 0, 0, 0.3f), line + 2, true);
            DrawArc(Vector2.Zero, 0.34f * r, 0, Mathf.Tau, 24, color, line, true);
            return;
        }
        Pen.Diamond(this, Vector2.Zero, 0.31f * r + 1.5f, new Color(0, 0, 0, 0.3f));
        Pen.Diamond(this, Vector2.Zero, 0.31f * r, View.Kind == "target" ? Style.Sig : color);
    }

    private static readonly Color GoalBack = new(3 / 255f, 4 / 255f, 5 / 255f, 0.42f);

    private void Label(float x, float top, float align)
    {
        float name = _name.Width(_nameText), distance = Pen.NumberWidth(_distance, _distanceText), width = Mathf.Max(name, distance), r = _m.Rem;
        if (View.Kind == "goal")
        {
            // Can be read in front of bright ice as well.
            DrawStyleBox(Back(r), new Rect2(x - align * width, top, width, NameHeight + DistanceHeight).Grow(0.15f * r));
        }
        Pen.Text(this, _name, Mathf.Round(x - align * name), _name.Baseline(top, NameHeight), _nameText, View.Kind == "goal" ? Style.GoalInk : Style.Ink, Halo.Marker);
        if (_distanceText.Length > 0) Pen.Number(this, _distance, Mathf.Round(x - align * distance), _distance.Baseline(top + NameHeight, DistanceHeight), _distanceText, Style.DimHud, Halo.Marker);
    }

    private static StyleBoxFlat? _back;

    /// <summary>Dark patch that fades out around the label.</summary>
    private static StyleBoxFlat Back(float rem)
    {
        // The shadow also fills the middle, but only if there is one to be drawn.
        _back ??= new StyleBoxFlat { BgColor = new Color(GoalBack, 0), ShadowColor = GoalBack };
        _back.SetCornerRadiusAll((int)(0.3f * rem));
        _back.ShadowSize = (int)(0.55f * rem);
        return _back;
    }

    /// <summary>Points in the direction where the marker would be.</summary>
    private sealed partial class Arrow : Control
    {
        private static readonly Vector2[] Shape = [new(1, 0), new(-0.625f, 0.75f), new(-0.25f, 0), new(-0.625f, -0.75f)];
        public float Radius = 8;
        public Color Color = Style.Ink;

        public Arrow()
        {
            MouseFilter = MouseFilterEnum.Ignore;
            Visible = false;
        }

        public override void _Draw()
        {
                // The arrow is notched, therefore two triangles.
            Half(1, new Color(0, 0, 0, 0.3f), 1.15f);
            Half(3, new Color(0, 0, 0, 0.3f), 1.15f);
            Half(1, Color, 1);
            Half(3, Color, 1);
        }

        private readonly Vector2[] _half = new Vector2[3];

        private void Half(int corner, Color color, float grow)
        {
            (_half[0], _half[1], _half[2]) = (Shape[0] * Radius * grow, Shape[corner] * Radius * grow, Shape[2] * Radius * grow);
            Pen.Shape(this, _half, color);
        }
    }
}

/// <summary>Where the ship is flying: a ring with three short lines.</summary>
public sealed partial class ProgradeRing : Part
{
    public void Follow(Markers markers)
    {
        On = markers.ProgradeOn;
        if (!On) return;
        var at = new Vector2(MathF.Round((float)markers.ProgradeX, 1), MathF.Round((float)markers.ProgradeY, 1));
        if (at != Position) Position = at;
    }

    public override void _Draw()
    {
        var u = Mathf.Max(1, M.Rem / 16);
        Color dark = new(0, 0, 0, 0.35f);
        for (var pass = 0; pass < 2; pass++)
        {
            var (color, width) = pass == 0 ? (dark, 3.4f * u) : (Style.Ink, 1.4f * u);
            DrawArc(Vector2.Zero, 7 * u, 0, Mathf.Tau, 32, color, width, true);
            DrawLine(new Vector2(-15, 0) * u, new Vector2(-7, 0) * u, color, width, true);
            DrawLine(new Vector2(7, 0) * u, new Vector2(15, 0) * u, color, width, true);
            DrawLine(new Vector2(0, -15) * u, new Vector2(0, -7) * u, color, width, true);
        }
    }
}
