using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>One seat in the lobby, with its lamp on the plumb line (.lob .seat in src/crew/ui/crew.css). Its right edge is the line.</summary>
public sealed partial class SeatPart : Control
{
    private const float LampTime = 0.6f;
    private Metrics _m;
    private Letters _name = null!, _state = null!, _lang = null!;
    private LobbySeat _seat;
    private float _lamp;

    public SeatPart(Action remove)
    {
        MouseFilter = MouseFilterEnum.Pass;
        Remove = new UiButton(UiButton.Look.Link, CrewTexts.Remove, remove);
        AddChild(Remove);
    }

    public UiButton Remove { get; }
    public bool On => _seat.On;

    public void Show(in LobbySeat seat)
    {
        if (seat == _seat) return;
        _seat = seat;
        Place();
        QueueRedraw();
    }

    public void Fit(in Metrics m, float width)
    {
        _m = m;
        _name = new Letters(Style.Text, m.Font(1.36f));
        _state = new Letters(Style.Text, m.Font(0.92f));
        _lang = new Letters(Style.Mono, m.Font(0.74f));
        Size = new Vector2(width, (m.Height <= 620 ? 2.9f : 3.3f) * m.Rem).Round();
        Remove.Fit(m);
        Place();
        QueueRedraw();
    }

    private float NameWidth => _name.Width(_seat.Name) + (_seat.Lang is { Length: > 0 } ? _lang.Width(_seat.Lang) + 1.2f * _m.Rem : 0);

    private void Place()
    {
        if (_name is null) return;
        Remove.Visible = _seat.CanRemove;
        var beside = Mathf.Max(NameWidth, _state.Width(_seat.State ?? "")) + 2.6f * _m.Rem;
        Remove.Position = new Vector2(Mathf.Max(0, Size.X - beside - Remove.Size.X), (Size.Y - Remove.Size.Y) / 2).Round();
    }

    public override void _Process(double delta)
    {
        // The way to remove somebody shows with the mouse on the seat or the keys on it.
        var alpha = Remove.Marked || GetGlobalRect().HasPoint(GetGlobalMousePosition()) ? 1f : 0;
        if (Remove.Modulate.A != alpha) Remove.Modulate = new Color(1, 1, 1, alpha);
        var goal = _seat.On ? 1f : 0;
        if (_lamp == goal) return;
        _lamp = Mathf.MoveToward(_lamp, goal, (float)delta / LampTime);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_seat.Name is null) return;
        float r = _m.Rem, right = Size.X - 1.6f * r, line = _m.Line;
        var two = _seat.State.Length > 0;
        float high = 1.632f * r, low = 1.196f * r, top = (Size.Y - high - (two ? low : 0)) / 2;
        var x = right;
        if (_seat.Lang.Length > 0)
        {
            var w = Mathf.Round(_lang.Width(_seat.Lang) + 0.6f * r);
            var box = new Rect2(Mathf.Round(right - w), Mathf.Round(top + 0.3f * r), w, Mathf.Round(1.05f * r));
            Pen.Frame(this, box, Style.Faint, line);
            Pen.Text(this, _lang, box.Position.X + 0.3f * r, _lang.Baseline(box.Position.Y, box.Size.Y), _seat.Lang, Style.Dim, Halo.None);
            x = box.Position.X - 0.6f * r;
        }
        Pen.Text(this, _name, Mathf.Round(x - _name.Width(_seat.Name)), _name.Baseline(top, high), _seat.Name, _seat.On ? Style.Ink : Style.Faint, Halo.None);
        if (two) Pen.Text(this, _state, Mathf.Round(right - _state.Width(_seat.State)), _state.Baseline(top + high, low), _seat.State, _seat.Ready ? Style.Ink : Style.Dim, Halo.None);
        var middle = new Vector2(Size.X + 0.5f * line, Size.Y / 2);
        var lit = new Color("ffdca8");
        if (_lamp > 0) DrawTextureRect(Glow, new Rect2(middle - Vector2.One * 1.7f * r, Vector2.One * 3.4f * r), false, new Color(1, 1, 1, _lamp));
        DrawCircle(middle, 0.4f * r, Style.Dim.Lerp(lit, _lamp), antialiased: true);
        DrawCircle(middle, 0.4f * r - line, new Color("06080a").Lerp(lit, _lamp), antialiased: true);
    }

    private static readonly GradientTexture2D Glow = Lights.Round(64, (0, new Color(1, 196 / 255f, 120 / 255f, 0.42f)), (0.4f, new Color(1, 196 / 255f, 120 / 255f, 0.42f)), (1, new Color(1, 196 / 255f, 120 / 255f, 0)));
}

/// <summary>Round light spots.</summary>
internal static class Lights
{
    public static GradientTexture2D Round(int size, params (float At, Color Color)[] stops) => new()
    {
        Width = size, Height = size, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1, 0.5f),
        Gradient = new Gradient { Offsets = [.. stops.Select(s => s.At)], Colors = [.. stops.Select(s => s.Color)] },
    };
}

/// <summary>Card of a person: name, who has taken it, and a sentence about them (.lob .cardb).</summary>
public sealed partial class CardButton : PressControl
{
    private readonly Action _pick;
    private Letters _name = null!, _state = null!, _text = null!;
    private List<FlowLine> _lines = [];
    private LobbyCard _card;

    public CardButton(Who who, Action pick) => (_card, _pick) = (new LobbyCard(who, "", false, false), pick);

    protected override void Go() => _pick();

    public void Show(in LobbyCard card)
    {
        if (card == _card) return;
        _card = card;
        Disabled = card.Disabled;
        QueueRedraw();
    }

    /// <summary>Returns the height it needs; Stretch gives it the one of its row.</summary>
    public float Fit(in Metrics m, float width)
    {
        M = m;
        _name = new Letters(Style.Big, m.Font(1.5f));
        _state = new Letters(Style.Text, m.Font(0.92f));
        _text = new Letters(Style.Text, m.Font(0.96f));
        _lines = RichText.Layout(CrewTexts.LineOf(_card.Who), width - 2 * m.Rem, _text, rich: false);
        Size = new Vector2(width, Mathf.Ceil(0.8f * m.Rem + 1.725f * m.Rem + 0.35f * m.Rem + _lines.Count * TextLine + 0.9f * m.Rem));
        QueueRedraw();
        return Size.Y;
    }

    private float TextLine => 0.96f * 1.4f * M.Rem;

    public void Stretch(float height) => Size = new Vector2(Size.X, height);

    public override void _Draw()
    {
        float r = M.Rem, left = r;
        var box = new Rect2(Vector2.Zero, Size);
        var taken = Disabled && !_card.Mine;
        DrawRect(box, _card.Mine ? new Color(28 / 255f, 14 / 255f, 6 / 255f, 0.8f) : new Color(3 / 255f, 4 / 255f, 5 / 255f, 0.55f));
        if (Hovered && !Disabled) DrawRect(box, new Color(Style.Ink, 0.08f));
        Pen.Frame(this, box, _card.Mine ? Style.Sig : Style.Faint, M.Line);
        var name = CrewTables.FullName[(int)_card.Who];
        var baseline = _name.Baseline(0.8f * r, 1.725f * r);
        Pen.Text(this, _name, left, baseline, name, taken ? new Color(Style.Ink, 0.5f) : Style.Ink, Halo.None);
        var state = _state.Fitting(_card.State, Size.X - 3 * r - _name.Width(name));
        Pen.Text(this, _state, Mathf.Round(Size.X - r - _state.Width(state)), baseline, state, _card.Mine ? Style.Sig : taken ? Style.Ink : Style.Dim, Halo.None);
        Pen.Lines(this, _text, _lines, left, 2.875f * r, TextLine, M.Line, taken ? new Color(Style.Dim, Style.Dim.A * 0.5f) : Style.Dim, Halo.None);
        DrawMark();
    }
}

/// <summary>One of the journeys to choose from (.lob .dest button).</summary>
public sealed partial class TripButton : PressControl
{
    private readonly LobbyTrip _trip;
    private readonly Action _choose;
    private Letters _text = null!, _small = null!;
    private List<FlowLine> _label = [], _detail = [];
    private bool _checked;

    public TripButton(LobbyTrip trip, Action choose) => (_trip, _choose) = (trip, choose);

    public string Id => _trip.Id;

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            QueueRedraw();
        }
    }

    protected override void Go() => _choose();

    public void Fit(in Metrics m, float width)
    {
        M = m;
        _text = new Letters(Style.Text, m.Font(1.05f));
        _small = new Letters(Style.Text, m.Font(0.92f));
        _label = RichText.Layout(_trip.Label, width - 1.5f * m.Rem, _text, rich: false);
        _detail = RichText.Layout(_trip.Detail, width - 1.5f * m.Rem, _small, rich: false);
        Size = new Vector2(width, 0.64f * m.Rem + _label.Count * 1.5f * m.Rem + _detail.Count * 1.3f * m.Rem).Round();
        QueueRedraw();
    }

    public override void _Draw()
    {
        var r = M.Rem;
        var point = new Vector2(0.32f, 1.07f) * r;
        Pen.Diamond(this, point, 0.31f * r, _checked ? Style.Sig : Style.Dim);
        if (!_checked) Pen.Diamond(this, point, 0.31f * r - 1.4f * M.Line, new Color(6 / 255f, 7 / 255f, 8 / 255f));
        var y = Pen.Lines(this, _text, _label, 1.3f * r, 0.32f * r, 1.5f * r, M.Line, _checked || Hovered || Marked ? Style.Ink : Style.Dim, Halo.None);
        Pen.Lines(this, _small, _detail, 1.3f * r, y, 1.3f * r, M.Line, Style.Dim, Halo.None);
        DrawMark();
    }
}

/// <summary>Copies something and says so for a moment.</summary>
public sealed partial class CopyButton : UiButton
{
    private const double SaysSo = 2.2;
    private readonly string _label;
    private double _left;

    public CopyButton(string label, Func<string> text) : base(Look.Small, label, () => DisplayServer.ClipboardSet(text())) => _label = label;

    public override void Press()
    {
        base.Press();
        _left = SaysSo;
        if (Rename(CrewTexts.Copied)) Changed?.Invoke();
    }

    /// <summary>It has another width now.</summary>
    public Action? Changed { get; set; }

    public override void _Process(double delta)
    {
        if (_left <= 0 || (_left -= delta) > 0) return;
        if (Rename(_label)) Changed?.Invoke();
    }
}
