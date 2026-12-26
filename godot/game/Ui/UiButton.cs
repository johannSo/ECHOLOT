using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>Anything one can click or choose with the keys. Draws itself according to its look.</summary>
public partial class UiButton : Control, IPress
{
    /// <summary>
    /// Rail: entry of a menu left of the line. List: the same in the logbook, over several lines. Tab: heading of a list.
    /// Segment: one of several values. Plain, Go: button, Go stands out. Choice: answer to a question of the story.
    /// Place: destination on the map. Crumb: way back on the map. Play: plays a recording. Small: a little button beside a text.
    /// Link: underlined text.
    /// </summary>
    public enum Look { Rail, List, Tab, Segment, Plain, Go, Choice, Place, Crumb, Play, Small, Link }

    private Look _look;
    private Letters _text = null!, _small = null!;
    private List<FlowLine> _label = [], _detail = [];
    private Metrics _m;
    private bool _hover, _marked, _checked, _disabled;

    public UiButton(Look look, string label, Action go, string? detail = null)
    {
        _look = look;
        Label = label;
        Go = go;
        Detail = detail;
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        MouseEntered += () => Hover(true);
        MouseExited += () => Hover(false);
    }

    /// <summary>Fit it again after a change.</summary>
    public string Label { get; private set; }

    /// <summary>Changes the text; true if there is anything new.</summary>
    public bool Rename(string label)
    {
        if (label == Label) return false;
        Label = label;
        QueueRedraw();
        return true;
    }

    /// <summary>What one would most likely press now (Go), or not (Plain).</summary>
    public bool Bright
    {
        get => _look == Look.Go;
        set
        {
            if (value == Bright) return;
            _look = value ? Look.Go : Look.Plain;
            QueueRedraw();
        }
    }

    /// <summary>Smaller text below the label, or on the right of a destination.</summary>
    public string? Detail { get; }
    public Action Go { get; }
    /// <summary>The mouse has come over it.</summary>
    public Action? Entered { get; set; }

    /// <summary>The keys would press this one now.</summary>
    public bool Marked
    {
        get => _marked;
        set
        {
            if (value && !_marked && !_disabled) GameUi.SoundOf(this)?.UiMove();
            Change(ref _marked, value);
        }
    }

    /// <summary>The chosen one of a row of segments, tabs or destinations; a recording that is playing.</summary>
    public bool Checked { get => _checked; set => Change(ref _checked, value); }

    public bool Disabled
    {
        get => _disabled;
        set
        {
            Change(ref _disabled, value);
            MouseDefaultCursorShape = value ? CursorShape.Arrow : CursorShape.PointingHand;
        }
    }

    private void Change(ref bool field, bool value)
    {
        if (field == value) return;
        field = value;
        QueueRedraw();
    }

    private void Hover(bool on)
    {
        Change(ref _hover, on);
        if (!on || _disabled) return;
        if (!_marked) GameUi.SoundOf(this)?.UiMove();
        Entered?.Invoke();
    }

    public virtual void Press()
    {
        if (_disabled) return;
        GameUi.SoundOf(this)?.UiSelect();
        Go();
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) return;
        AcceptEvent();
        Press();
    }

    /// <summary>Sets fonts and size. width: fixed width in px, 0 = as wide as the text; for a list the greatest width.</summary>
    public void Fit(in Metrics m, float width = 0)
    {
        _m = m;
        var r = m.Rem;
        _text = _look switch
        {
            Look.Rail => new Letters(Style.Text, m.Font(1.36f)),
            Look.List => new Letters(Style.Text, m.Font(1.12f)),
            Look.Segment or Look.Tab or Look.Place or Look.Crumb => new Letters(Style.Text, m.Font(1)),
            Look.Choice => new Letters(Style.Medium, m.Font(1.24f)),
            Look.Small => new Letters(Style.Medium, m.Font(0.92f)),
            Look.Link => new Letters(Style.Text, m.Font(0.92f)),
            _ => new Letters(Style.Medium, m.Font(1)),
        };
        _small = new Letters(Style.Text, m.Font(_look switch { Look.List => 0.88f, Look.Place => 0.84f, _ => 1 }));
        Size = (_look switch
        {
            Look.Choice => FitChoice(width),
            Look.List => FitList(width),
            Look.Rail => new Vector2(_text.Width(Label) + 2.6f * r, 2.608f * r),
            Look.Tab => new Vector2(_text.Width(Label), 1.7f * r),
            Look.Segment => new Vector2(width > 0 ? width : _text.Width(Label) + 1.4f * r, 2.13f * r),
            Look.Place => FitPlace(width),
            Look.Crumb => new Vector2(_text.Width(Label) + 1.05f * r, 1.45f * r),
            Look.Play => new Vector2(2.2f * r, 2.2f * r),
            Look.Link => new Vector2(_text.Width(Label), 1.45f * r),
            Look.Small => new Vector2(_text.Width(Label) + 1.6f * r, 1.95f * r),
            _ => new Vector2(width > 0 ? width : _text.Width(Label) + 2.6f * r, (width > 0 ? 3.06f : 2.69f) * r),
        }).Round();
        QueueRedraw();
    }

    private Vector2 FitChoice(float width)
    {
        var r = _m.Rem;
        _label = RichText.Layout(Label, width - 2.8f * r, _text, rich: false);
        _detail = Detail is null ? [] : RichText.Layout(Detail, width - 2.8f * r, _small, rich: false);
        return new Vector2(width, 2.3f * r + _label.Count * 1.24f * 1.45f * r + (_detail.Count > 0 ? 0.3f * r + _detail.Count * 1.4f * r : 0));
    }

    private Vector2 FitList(float width)
    {
        var r = _m.Rem;
        _label = RichText.Layout(Label, width - 2.6f * r, _text, rich: false);
        _detail = Detail is null ? [] : RichText.Layout(Detail, width - 2.6f * r, _small, rich: false);
        return new Vector2(Mathf.Max(Pen.Width(_label), Pen.Width(_detail)) + 2.6f * r, 0.84f * r + _label.Count * 1.4f * r + _detail.Count * 1.1f * r);
    }

    private Vector2 FitPlace(float width)
    {
        var r = _m.Rem;
        var beside = Detail is { Length: > 0 } ? _small.Width(Detail) + r : 0;
        _label = RichText.Layout(Label, width - 1.5f * r - beside, _text, rich: false);
        return new Vector2(width, 0.84f * r + _label.Count * 1.45f * r);
    }

    public override void _Draw()
    {
        float r = _m.Rem, line = _m.Line;
        var box = new Rect2(Vector2.Zero, Size);
        var baseline = _text.Baseline(0, Size.Y);
        var middle = Mathf.Round((Size.X - _text.Width(Label)) / 2);
        var bright = _marked || (_hover && !_disabled);
        switch (_look)
        {
            case Look.Rail:
                Pen.Text(this, _text, Mathf.Round(Size.X - 1.6f * r - _text.Width(Label)), baseline, Label, _disabled ? Style.Faint : bright ? Style.Ink : Style.Dim, Halo.None);
                DrawTick(Size.Y / 2);
                break;
            case Look.List:
                var below = Pen.Lines(this, _text, _label, Size.X - 1.6f * r, 0.42f * r, 1.4f * r, line, bright ? Style.Ink : Style.Dim, Halo.None, 1);
                Pen.Lines(this, _small, _detail, Size.X - 1.6f * r, below, 1.1f * r, line, Style.Dim, Halo.None, 1);
                DrawTick(Size.Y / 2);
                break;
            case Look.Tab:
                Pen.Text(this, _text, 0, _text.Baseline(0, 1.45f * r), Label, _checked || bright ? Style.Ink : Style.Dim, Halo.None);
                if (_checked) DrawRect(new Rect2(0, Size.Y - line, Size.X, line), Style.Sig);
                break;
            case Look.Segment:
                DrawRect(box, _checked ? Style.Ink : new Color(Style.Shade, 0.5f));
                Pen.Frame(this, box, _checked ? Style.Ink : Style.Faint, line);
                Pen.Text(this, _text, middle, baseline, Label, _checked ? new Color("0a0a0a") : _hover ? Style.Ink : Style.Dim, Halo.None);
                break;
            case Look.Choice:
                DrawRect(box, bright ? new Color(28 / 255f, 14 / 255f, 6 / 255f, 0.8f) : new Color(Style.Shade, 0.66f));
                Pen.Frame(this, box, bright ? Style.Sig : Style.Faint, line);
                var y = Pen.Lines(this, _text, _label, 1.4f * r, 1.1f * r, 1.24f * 1.45f * r, line, Style.Ink, Halo.None);
                Pen.Lines(this, _small, _detail, 1.4f * r, y + 0.3f * r, 1.4f * r, line, Style.Dim, Halo.None);
                break;
            case Look.Place:
                DrawPlace(bright);
                break;
            case Look.Crumb:
                var arrow = bright ? Style.Ink : Style.Dim;
                float tip = 0.12f * r, back = 0.42f * r, mid = 0.725f * r;
                DrawPolyline([new Vector2(back, mid - 0.3f * r), new Vector2(tip, mid), new Vector2(back, mid + 0.3f * r)], arrow, 0.084f * r, true);
                Pen.Text(this, _text, 1.05f * r, baseline, Label, bright ? Style.Ink : Style.Dim, Halo.None);
                break;
            case Look.Link:
                Pen.Text(this, _text, 0, _text.Baseline(0, Size.Y), Label, bright ? Style.Ink : Style.Dim, Halo.None);
                DrawRect(new Rect2(0, Size.Y - line, Size.X, line), Style.Faint);
                break;
            case Look.Play:
                if (_hover || _checked) DrawRect(box, Style.Ink);
                Pen.Frame(this, box, _hover || _checked ? Style.Ink : Style.Faint, line);
                var c = Size / 2;
                Triangle(c + new Vector2(-0.32f, -0.4f) * r, c + new Vector2(0.4f, 0) * r, c + new Vector2(-0.32f, 0.4f) * r, _hover || _checked ? Colors.Black : Style.Ink);
                break;
            default:
                var go = _look == Look.Go;
                var alpha = _disabled ? 0.45f : 1;
                if (go) DrawRect(box, new Color(_hover && !_disabled ? new Color("ff9156") : Style.Sig, alpha));
                else if (_hover && !_disabled) DrawRect(box, new Color(Style.Ink, 0.12f));
                Pen.Frame(this, box, go ? new Color(Style.Sig, alpha) : Style.Dim, line);
                Pen.Text(this, _text, middle, baseline, Label, go ? new Color("120600") : new Color(Style.Ink, alpha), Halo.None);
                break;
        }
        // Rail, list and choices show in other ways which one the keys are on.
        if (_marked && _look is not (Look.Rail or Look.List or Look.Choice)) Pen.Frame(this, box.Grow(Mathf.Round(0.3f * r)), Style.Sig, line);
    }

    private void DrawTick(float y)
    {
        var tick = (_marked ? 1.1f : 0.7f) * _m.Rem;
        DrawRect(new Rect2(Size.X - tick, Mathf.Round(y), tick, _m.Line), _marked ? Style.Sig : Style.Dim);
    }

    private void DrawPlace(bool bright)
    {
        var r = _m.Rem;
        var point = new Vector2(0.32f, 1.14f) * r;
        Pen.Diamond(this, point, 0.31f * r, _checked ? Style.Sig : Style.Dim);
        if (!_checked) Pen.Diamond(this, point, 0.31f * r - 1.4f * _m.Line, new Color(6 / 255f, 7 / 255f, 8 / 255f));
        Pen.Lines(this, _text, _label, 1.3f * r, 0.42f * r, 1.45f * r, _m.Line, _checked || bright ? Style.Ink : Style.Dim, Halo.None);
        if (Detail is { Length: > 0 }) Pen.Text(this, _small, Mathf.Round(Size.X - 0.2f * r - _small.Width(Detail)), _small.Baseline(0.42f * r, 1.43f * r), Detail, Style.Dim, Halo.None);
    }

    private static readonly Vector2[] Three = new Vector2[3];

    private void Triangle(Vector2 a, Vector2 b, Vector2 c, Color color)
    {
        (Three[0], Three[1], Three[2]) = (a, b, c);
        Pen.Shape(this, Three, color);
    }
}
