using Echolot.Core.Crew;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>Name plates over the heads of the crew (.ptag in src/crew/ui/people.css).</summary>
public sealed partial class TagsPart : Part
{
    private readonly List<TagNode> _nodes = [];

    protected override float FadeIn => 0.3f;

    protected override void Arrange()
    {
        foreach (var node in _nodes) node.Fit(M);
    }

    public void Refresh(Tags? tags)
    {
        On = tags is { On: true };
        if (tags is null || !On) return;
        while (_nodes.Count < tags.Views.Count)
        {
            var node = new TagNode(tags.Views[_nodes.Count]);
            AddChild(node);
            node.Fit(M);
            _nodes.Add(node);
        }
        foreach (var node in _nodes) node.Follow();
    }
}

/// <summary>One plate; its origin is the middle of its lower edge.</summary>
public sealed partial class TagNode(TagView view) : Control
{
    private Metrics _m;
    private Letters _name = null!, _below = null!, _say = null!;
    private Color _color;
    private (string Name, string Color, string Below, string? Phrase, double Arc, bool Air, bool Down, bool Pale, bool Bright) _drawn;

    public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;

    public void Fit(in Metrics m)
    {
        _m = m;
        _name = new Letters(Style.Medium, m.Font(0.98f));
        _below = new Letters(Style.Text, m.Font(0.8f));
        _say = new Letters(Style.Text, m.Font(1.05f));
        QueueRedraw();
    }

    public void Follow()
    {
        Visible = view.Opacity > 0;
        if (!Visible) return;
        if (Modulate.A != (float)view.Opacity) Modulate = new Color(1, 1, 1, (float)view.Opacity);
        var at = new Vector2(MathF.Round((float)view.X, 1), MathF.Round((float)view.Y, 1));
        if (at != Position) Position = at;
        var size = (float)view.Size;
        if (Scale.X != size) Scale = new Vector2(size, size);
        var now = (view.Name, view.Color, view.Below.Text, view.Phrase, view.Arc ?? -1, view.Air, view.Down, view.Pale, view.Bright);
        if (now == _drawn) return;
        if (now.Color != _drawn.Color) _color = new Color(now.Color);
        _drawn = now;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var r = _m.Rem;
        var below = view.Below.Text;
        var line = below.Length > 0 ? 1.35f * r : 0.35f * r;
        float id = 1.15f * r, gap = 0.42f * r, height = 1.18f * r, name = _name.Width(view.Name);
        var left = -(id + gap + name) / 2;
        var middle = new Vector2(left + id / 2, -line - height / 2);
        var ink = view.Down ? Style.GoalInk : view.Pale ? Style.DimHud : view.Bright ? Colors.White : Style.Ink;
        DrawRings(middle, view.Pale ? Style.DimHud : _color);
        if (view.Arc is { } arc)
        {
            DrawArc(middle, 0.75f * r, 0, Mathf.Tau, 40, new Color(Style.Shade, 0.7f), 0.3f * r, true);
            if (arc > 0) DrawArc(middle, 0.75f * r, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * (float)arc, 40, view.Air ? Style.Sig : Style.Ear, 0.16f * r, true);
        }
        Pen.Text(this, _name, Mathf.Round(left + id + gap), _name.Baseline(-line - height, height), view.Name, ink, Halo.Marker);
        if (below.Length > 0) Pen.Text(this, _below, Mathf.Round(-_below.Width(below) / 2), _below.Baseline(-1.26f * r, 0.96f * r), below, view.Air || view.Down ? Style.GoalInk : Style.DimHud, Halo.Marker);
        if (view.Phrase is not { } phrase) return;
        var width = _say.Width(phrase) + 1.4f * r;
        var box = new Rect2(-width / 2, -(below.Length > 0 ? 2.9f : 2) * r - 1.76f * r, width, 1.76f * r);
        DrawRect(box, new Color(Style.Shade, 0.66f));
        DrawRect(new Rect2(box.Position, new Vector2(0.19f * r, box.Size.Y)), _color);
        Pen.Text(this, _say, Mathf.Round(box.Position.X + 0.7f * r), _say.Baseline(box.Position.Y, box.Size.Y), phrase, Style.Ink, Halo.None);
    }

    /// <summary>As many bars as rings on the arm.</summary>
    private void DrawRings(Vector2 middle, Color color)
    {
        float r = _m.Rem, bar = 0.17f * r, step = bar + 0.14f * r, x = middle.X - (view.Rings * step - 0.14f * r) / 2;
        for (var i = 0; i < view.Rings; i++, x += step)
        {
            var box = new Rect2(x, middle.Y - 0.36f * r, bar, 0.72f * r);
            DrawRect(box.Grow(view.Bright ? 0.12f * r : 1), view.Bright ? new Color(color, 0.45f) : new Color(0, 0, 0, 0.45f));
            DrawRect(box, color);
        }
    }
}
