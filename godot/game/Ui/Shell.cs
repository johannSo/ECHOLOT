using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>Entry of a menu.</summary>
public sealed record MenuItem(string Id, string Label, Action Go, string? Hint = null);

/// <summary>
/// Port of src/ui/shell.ts, the frame of all menus: the plumb line, the entries on its left, the content (a
/// <see cref="Pane"/>) on its right. The bob hangs at the chosen entry.
/// </summary>
public partial class Shell : MenuScreen
{
    private const string TitleText = "ECHOLOT";
    private readonly bool _title;
    private readonly List<MenuItem> _items = [];
    private readonly List<UiButton> _buttons = [];
    private readonly Bob _bob = new();
    private SegmentRow? _extra;
    private Pane? _pane;
    private int _current;
    private bool _onExtra;
    private float _lotX, _railTop, _bobY = -1, _bobGoal;
    private Letters _mark = null!, _hint = null!, _head = null!, _small = null!;
    private float _stem;

    /// <param name="title">The main menu: with the name of the game, over an open picture.</param>
    public Shell(bool title)
    {
        _title = title;
        AddChild(_bob);
    }

    /// <summary>Large heading left of the line and lines below it (pause menu).</summary>
    public string Heading { get; init; } = "";
    public IReadOnlyList<string> HeadingLines { get; init; } = [];
    /// <summary>Small text at the lower right.</summary>
    public string Foot { get; init; } = "";

    public Pane? Open => _pane;
    public string CurrentId => _items[_current].Id;

    public void SetItems(IEnumerable<MenuItem> items, SegmentRow? extra = null)
    {
        foreach (var item in items)
        {
            var index = _items.Count;
            var button = new UiButton(UiButton.Look.Rail, item.Label, () =>
            {
                Select(index);
                item.Go();
            });
            button.Entered = () => { if (_pane is null) Select(index); };
            _items.Add(item);
            _buttons.Add(button);
            AddChild(button);
        }
        _extra = extra;
        if (extra is not null) AddChild(extra);
        _buttons[0].Marked = true;
    }

    /// <summary>Opens an entry as if it had been chosen.</summary>
    public void Choose(string id)
    {
        var i = _items.FindIndex(x => x.Id == id);
        if (i < 0) return;
        Select(i);
        _items[i].Go();
    }

    private void Select(int index)
    {
        if (_onExtra) LeaveExtra();
        if (index != _current) _buttons[_current].Marked = false;
        _current = index;
        _buttons[index].Marked = true;
        _bobGoal = _buttons[index].Position.Y + _buttons[index].Size.Y / 2;
        QueueRedraw();
    }

    private void LeaveExtra()
    {
        _onExtra = false;
        _extra?.Mark(-1);
    }

    /// <summary>Shows a page on the right, or none.</summary>
    public void ShowPane(Pane? pane)
    {
        _pane?.QueueFree();
        _pane = pane;
        if (pane is not null)
        {
            AddChild(pane);
            FitPane();
        }
        QueueRedraw();
    }

    private void FitPane()
    {
        var left = _lotX + (_title ? 4.8f : 2.6f) * M.Rem;
        _pane!.Position = new Vector2(Mathf.Round(left), Mathf.Round(0.12f * M.Height));
        _pane.Fit(M, Mathf.Min(50 * M.Rem, M.Width - left - 3 * M.Rem));
    }

    protected override void Arrange()
    {
        float r = M.Rem, mark = (M.Width <= 1080 ? 7.4f : 9.4f) * r;
        _mark = new Letters(Style.Big, Mathf.RoundToInt(mark));
        _hint = new Letters(Style.Text, M.Font(1));
        _head = new Letters(Style.Big, M.Font(3.6f));
        _small = new Letters(Style.Text, M.Font(0.9f));
        var spacing = 0.035f * _mark.Size;
        // The line hangs from the middle of the stem of the T, in all menus at the same place.
        var last = _mark.Width("T") + spacing;
        _stem = MarkWidth(TitleText[..^1]) + (last - spacing) / 2;
        _lotX = Mathf.Round(Mathf.Max(2.4f * r, 0.055f * M.Width) + _stem);
        _railTop = _title ? (M.Height <= 620 ? 0.09f : 0.13f) * M.Height + 0.8f * mark + (M.Height <= 620 ? 1.4f : 3.2f) * r : 0.12f * M.Height + 9.6f * r;
        var y = Mathf.Round(_railTop);
        foreach (var button in _buttons)
        {
            button.Fit(M);
            button.Position = new Vector2(_lotX - button.Size.X, y);
            y += button.Size.Y;
        }
        if (_extra is not null)
        {
            _extra.Fit(M, 11.1f * r);
            _extra.Position = new Vector2(_lotX - 1.6f * r - _extra.Size.X, M.Height - 0.8f * M.Edge - _extra.Size.Y).Round();
        }
        _bob.Fit(r);
        _bobGoal = _buttons[_current].Position.Y + _buttons[_current].Size.Y / 2;
        _bobY = _bobGoal;
        PlaceBob();
        if (_pane is not null) FitPane();
    }

    private float MarkWidth(string text)
    {
        var width = 0f;
        foreach (var c in text) width += _mark.Width(c.ToString()) + 0.035f * _mark.Size;
        return width;
    }

    private void PlaceBob() => _bob.Position = new Vector2(_lotX + 0.5f * M.Line, Mathf.Round(_bobY));

    public override void Tick(float real)
    {
        base.Tick(real);
        if (_bobY == _bobGoal) return;
        _bobY = Mathf.Lerp(_bobY, _bobGoal, 1 - Mathf.Exp(-real * 14));
        if (Mathf.Abs(_bobY - _bobGoal) < 0.5f) _bobY = _bobGoal;
        PlaceBob();
    }

    public override bool Back()
    {
        if (_pane is not null)
        {
            ShowPane(null);
            return true;
        }
        return _title;
    }

    public override bool Key(string code)
    {
        if (_pane is { Active: true })
        {
            if (_pane.Key(code)) return true;
            if (code == "ArrowLeft") _pane.Leave();
            // Esc closes the page, also while the keys are on it.
            return code != "Escape";
        }
        switch (code)
        {
            case "ArrowDown" or "ArrowUp":
                Step(code == "ArrowDown" ? 1 : -1);
                return true;
            case "ArrowRight" when _onExtra:
            case "ArrowLeft" when _onExtra:
                _extra!.Step(code == "ArrowRight" ? 1 : -1);
                return true;
            case "ArrowRight":
                _pane?.Enter();
                return true;
            case "Enter" or "NumpadEnter" or "Space":
                if (_onExtra) _extra!.Press();
                else _items[_current].Go();
                return true;
            default:
                return false;
        }
    }

    /// <summary>Up and down through the entries and, in the main menu, the choice of language below them.</summary>
    private void Step(int by)
    {
        if (_pane is not null && !_onExtra && _pane.Active) return;
        var count = _buttons.Count + (_extra is null ? 0 : 1);
        var next = ((_onExtra ? _buttons.Count : _current) + by + count) % count;
        if (next < _buttons.Count)
        {
            Select(next);
            return;
        }
        _buttons[_current].Marked = false;
        _onExtra = true;
        _extra!.MarkChecked();
        QueueRedraw();
    }

    private static Color Night(float alpha) => new(2 / 255f, 3 / 255f, 4 / 255f, alpha);

    public override void _Draw()
    {
        float r = M.Rem, line = M.Line, lot = _lotX / M.Width;
        var all = new Rect2(0, 0, M.Width, M.Height);
        if (!_title) Pen.Gradient(this, all, false, (0, Night(0.9f)), (lot, Night(0.86f)), (1, Night(0.74f)));
        else if (_pane is not null) Pen.Gradient(this, all, false, (0, Night(0.7f)), (lot, Night(0.82f)), (1, Night(0.78f)));
        else Pen.Gradient(this, all, false, (0, Night(0.62f)), (lot, Night(0.3f)), (Mathf.Min(1, lot + 24 * r / M.Width), Night(0)));
        var top = 0f;
        if (_title) top = DrawMark();
        DrawRect(new Rect2(_lotX, top, line, M.Height - top), Style.Dim);
        if (Heading.Length > 0) DrawHeading();
        if (Foot.Length > 0 && _pane is null) Pen.Text(this, _small, Mathf.Round(M.Width - M.Edge - _small.Width(Foot)), _small.Baseline(M.Height - 0.8f * M.Edge - 0.9f * 1.45f * r, 0.9f * 1.45f * r), Foot, Style.Dim);
        if (_pane is not null || _onExtra || _items[_current].Hint is not { } hint) return;
        var lines = RichText.Layout(hint, 21 * r, _hint, rich: false);
        Pen.Lines(this, _hint, lines, _lotX + 1.8f * r, _bobGoal - 0.72f * r, 1.45f * r, line, Style.Ink, Halo.Marker);
    }

    /// <summary>The name of the game; its T runs out into the plumb line. Returns where the line begins.</summary>
    private float DrawMark()
    {
        var size = _mark.Size;
        var top = (M.Height <= 620 ? 0.09f : 0.13f) * M.Height;
        var x = _lotX - _stem;
        var baseline = _mark.Baseline(top, 0.8f * size);
        for (var i = 0; i < TitleText.Length; i++)
        {
            var letter = TitleText[i].ToString();
            // Large letters stand on whole pixels; the last one has to meet the line exactly.
            var at = i < TitleText.Length - 1 ? x : _lotX + 0.5f - _mark.Width(letter) / 2;
            Pen.Text(this, _mark, Mathf.Round(at), baseline, letter, Style.Ink, Halo.None);
            x += _mark.Width(letter) + 0.035f * size;
        }
        var y = Mathf.Round(top + 0.765f * size - 0.125f * M.Rem);
        float half = 0.031f * size, height = 3.4f * M.Rem, middle = _lotX + 0.5f * M.Line;
        Pen.Shape(this, [new Vector2(middle - half, y), new Vector2(middle + half, y), new Vector2(middle + half * 0.08f, y + height), new Vector2(middle - half * 0.08f, y + height)], Style.Ink);
        return y + height - 1;
    }

    private void DrawHeading()
    {
        float r = M.Rem, right = _lotX - 1.5f * r, y = 0.12f * M.Height;
        Pen.Text(this, _head, Mathf.Round(right - _head.Width(Heading)), _head.Baseline(y, 3.6f * r), Heading, Style.Ink, Halo.None);
        y += 4 * r;
        foreach (var text in HeadingLines)
        {
            Pen.Text(this, _hint, Mathf.Round(right - _hint.Width(text)), _hint.Baseline(y, 1.45f * r), text, Style.Dim, Halo.None);
            y += 1.45f * r;
        }
    }

    /// <summary>The plumb bob.</summary>
    private sealed partial class Bob : Control
    {
        private static readonly Vector2[] Shape = [new(10, 0), new(12, 0), new(12, 7), new(17, 7), new(20, 15), new(11, 38), new(2, 15), new(5, 7), new(10, 7)];
        private readonly Vector2[] _points = new Vector2[9];

        public Bob() => MouseFilter = MouseFilterEnum.Ignore;

        public void Fit(float rem)
        {
            for (var i = 0; i < Shape.Length; i++) _points[i] = new Vector2((Shape[i].X - 11) * rem / 20, Shape[i].Y * rem / 20 - 1.18f * rem);
            QueueRedraw();
        }

        public override void _Draw() => Pen.Shape(this, _points, Style.Sig);
    }
}

/// <summary>A few values side by side, one of which is chosen.</summary>
public sealed partial class SegmentRow : Control
{
    private readonly List<UiButton> _buttons = [];
    private readonly Action<int> _choose;
    private int _checked, _marked = -1;

    public SegmentRow(IReadOnlyList<string> labels, int current, Action<int> choose)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _choose = choose;
        _checked = current;
        for (var i = 0; i < labels.Count; i++)
        {
            var index = i;
            var button = new UiButton(UiButton.Look.Segment, labels[i], () => Choose(index)) { Checked = i == current };
            _buttons.Add(button);
            AddChild(button);
        }
    }

    private void Choose(int index)
    {
        if (index == _checked) return;
        _buttons[_checked].Checked = false;
        _buttons[index].Checked = true;
        _checked = index;
        _choose(index);
    }

    public void Fit(in Metrics m, float width)
    {
        var x = 0f;
        for (var i = 0; i < _buttons.Count; i++)
        {
            // Neighbours share their border.
            var right = Mathf.Round(width * (i + 1) / _buttons.Count);
            _buttons[i].Fit(m, right - x);
            _buttons[i].Position = new Vector2(x, 0);
            x = right - m.Line;
        }
        Size = new Vector2(width, _buttons[0].Size.Y);
    }

    /// <summary>Puts the keys on a value; −1 takes them away.</summary>
    public void Mark(int index)
    {
        _marked = index;
        for (var i = 0; i < _buttons.Count; i++)
        {
            _buttons[i].Marked = i == index;
            // The frame around the marked one lies above its neighbours.
            _buttons[i].ZIndex = i == index ? 1 : 0;
        }
    }

    public void MarkChecked() => Mark(_checked);

    public bool Step(int by)
    {
        if (_marked + by < 0 || _marked + by >= _buttons.Count) return false;
        Mark(_marked + by);
        return true;
    }

    public void Press()
    {
        if (_marked >= 0) Choose(_marked);
    }
}
