using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>
/// Something that covers the game: menu, choice, later map, logbook and photo mode. The top one gets all keys, under the
/// names of the browser (KeyW, ArrowUp, Escape …).
/// </summary>
public abstract partial class MenuScreen : Control, IScreen
{
    private const float FadeIn = 0.28f;
    private float _alpha;

    protected Metrics M { get; private set; }

    protected MenuScreen()
    {
        MouseFilter = MouseFilterEnum.Stop;
        Modulate = Colors.Transparent;
    }

    public virtual bool Pauses => true;
    public virtual bool KeepHud => false;

    /// <summary>Returns true if the key has done something here.</summary>
    public virtual bool Key(string code) => false;
    /// <summary>Esc, or B on the gamepad. Returns true if the screen stays open.</summary>
    public virtual bool Back() => false;
    public virtual void Closed() { }

    /// <summary>1 = normal, less while the whole menu fades out.</summary>
    public float Presence { get; set; } = 1;

    public virtual void Tick(float real)
    {
        _alpha = Mathf.Min(1, _alpha + real / FadeIn);
        var alpha = _alpha * Presence;
        if (Modulate.A != alpha) Modulate = new Color(1, 1, 1, alpha);
    }

    public void Fit(in Metrics m)
    {
        M = m;
        Position = Vector2.Zero;
        Size = new Vector2(m.Width, m.Height);
        Arrange();
        QueueRedraw();
    }

    protected virtual void Arrange() { }
}

/// <summary>Anything one can click or choose with the keys. Draws itself according to its look.</summary>
public sealed partial class UiButton : Control
{
    public enum Look { Rail, Segment, Plain, Go, Choice }

    private readonly Look _look;
    private Letters _text = null!, _small = null!;
    private List<FlowLine> _detail = [];
    private Metrics _m;
    private bool _hover, _marked, _checked;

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

    public string Label { get; }
    public string? Detail { get; }
    public Action Go { get; }
    /// <summary>The mouse has come over it.</summary>
    public Action? Entered { get; set; }

    /// <summary>The keys would press this one now.</summary>
    public bool Marked { get => _marked; set => Change(ref _marked, value); }
    /// <summary>The chosen one of a row of segments.</summary>
    public bool Checked { get => _checked; set => Change(ref _checked, value); }

    private void Change(ref bool field, bool value)
    {
        if (field == value) return;
        field = value;
        QueueRedraw();
    }

    private void Hover(bool on)
    {
        Change(ref _hover, on);
        if (on) Entered?.Invoke();
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) return;
        AcceptEvent();
        Go();
    }

    /// <summary>Sets fonts and size. width: fixed width in px, 0 = as wide as the text.</summary>
    public void Fit(in Metrics m, float width = 0)
    {
        _m = m;
        var r = m.Rem;
        _text = _look switch
        {
            Look.Rail => new Letters(Style.Text, m.Font(1.36f)),
            Look.Segment => new Letters(Style.Text, m.Font(1)),
            Look.Choice => new Letters(Style.Medium, m.Font(1.24f)),
            _ => new Letters(Style.Medium, m.Font(1)),
        };
        _small = new Letters(Style.Text, m.Font(1));
        if (_look == Look.Choice)
        {
            _detail = Detail is null ? [] : RichText.Layout(Detail, width - 2.8f * r, _small, rich: false);
            Size = new Vector2(width, 2.3f * r + 1.24f * 1.45f * r + (_detail.Count > 0 ? 0.3f * r + _detail.Count * 1.4f * r : 0)).Round();
        }
        else
        {
            var (padX, height) = _look switch { Look.Rail => (2.6f, 2.608f), Look.Segment => (1.4f, 0.68f + 1.45f), _ => (2.6f, 1.24f + 1.45f) };
            Size = new Vector2(width > 0 ? width : _text.Width(Label) + padX * r, height * r).Round();
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        float r = _m.Rem, line = _m.Line;
        var box = new Rect2(Vector2.Zero, Size);
        var baseline = _text.Baseline(0, Size.Y);
        var middle = Mathf.Round((Size.X - _text.Width(Label)) / 2);
        switch (_look)
        {
            case Look.Rail:
                var bright = _marked || _hover;
                Pen.Text(this, _text, Mathf.Round(Size.X - 1.6f * r - _text.Width(Label)), baseline, Label, bright ? Style.Ink : Style.Dim, Halo.None);
                var tick = (_marked ? 1.1f : 0.7f) * r;
                DrawRect(new Rect2(Size.X - tick, Mathf.Round(Size.Y / 2), tick, line), _marked ? Style.Sig : Style.Dim);
                break;
            case Look.Segment:
                DrawRect(box, _checked ? Style.Ink : new Color(Style.Shade, 0.5f));
                Pen.Frame(this, box, _checked ? Style.Ink : Style.Faint, line);
                Pen.Text(this, _text, middle, baseline, Label, _checked ? new Color("0a0a0a") : _hover ? Style.Ink : Style.Dim, Halo.None);
                break;
            case Look.Choice:
                DrawRect(box, _marked || _hover ? new Color(28 / 255f, 14 / 255f, 6 / 255f, 0.8f) : new Color(Style.Shade, 0.66f));
                Pen.Frame(this, box, _marked || _hover ? Style.Sig : Style.Faint, line);
                Pen.Text(this, _text, Mathf.Round(1.4f * r), _text.Baseline(1.1f * r, 1.24f * 1.45f * r), Label, Style.Ink, Halo.None);
                Pen.Lines(this, _small, _detail, 1.4f * r, 1.4f * r + 1.24f * 1.45f * r, 1.4f * r, line, Style.Dim, Halo.None);
                break;
            default:
                var go = _look == Look.Go;
                if (go) DrawRect(box, _hover ? new Color("ff9156") : Style.Sig);
                else if (_hover) DrawRect(box, new Color(Style.Ink, 0.12f));
                Pen.Frame(this, box, go ? Style.Sig : Style.Dim, line);
                Pen.Text(this, _text, middle, baseline, Label, go ? new Color("120600") : Style.Ink, Halo.None);
                break;
        }
        // Rail and choices show in other ways which one the keys are on.
        if (_marked && _look is Look.Segment or Look.Plain or Look.Go) Pen.Frame(this, box.Grow(Mathf.Round(0.3f * r)), Style.Sig, line);
    }
}
