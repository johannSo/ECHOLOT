using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>Entry of a menu. Small: second line of an entry in the logbook.</summary>
public sealed record MenuItem(string Id, string Label, Action Go, string? Hint = null, string? Small = null, bool Disabled = false);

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
    private readonly ScrollArea _rail = new(fade: false);
    private readonly BobShape _bob = new();
    private SegmentRow? _extra;
    private Pane? _pane;
    private int _current;
    private bool _onExtra;
    private float _lotX, _bobY = -1, _bobGoal;
    private Letters _mark = null!, _hint = null!, _head = null!, _small = null!;
    private float _stem;

    /// <param name="title">The main menu: with the name of the game, over an open picture.</param>
    public Shell(bool title)
    {
        _title = title;
        AddChild(_rail);
        AddChild(_bob);
        _rail.Moved = Point;
    }

    /// <summary>Large heading left of the line and lines below it (pause menu).</summary>
    public string Heading { get; init; } = "";
    public IReadOnlyList<string> HeadingLines { get; init; } = [];
    /// <summary>Small text at the lower right.</summary>
    public string Foot { get; init; } = "";
    /// <summary>F1 closes the menu: it has been opened with this key.</summary>
    public bool HelpCloses { get; init; }

    public Pane? Open => _pane;
    /// <summary>The keys are on the choice of language.</summary>
    public bool OnExtra => _onExtra;
    public string CurrentId => _items.Count > 0 ? _items[_current].Id : "";
    /// <summary>What can be chosen on the left, from top to bottom.</summary>
    public IReadOnlyList<MenuItem> Items => _items;
    protected float LotX => _lotX;
    /// <summary>Height of the upper edge of heading and page in parts of the window.</summary>
    protected float HeadTop => (M.Height <= 620 ? 0.08f : 0.12f) * M.Height;
    /// <summary>The entries are a list that may be longer than the window (logbook).</summary>
    protected virtual bool Listed => false;
    /// <summary>Behind the main menu the picture lives on, and its music is not to sound as muffled as in a pause.</summary>
    public override bool Pauses => !_title;
    public override bool Repeats => _pane is { Repeats: true };

    public void SetItems(IEnumerable<MenuItem> items, SegmentRow? extra = null, int select = 0)
    {
        foreach (var button in _buttons) button.QueueFree();
        _items.Clear();
        _buttons.Clear();
        _onExtra = false;
        foreach (var item in items)
        {
            var index = _items.Count;
            var button = new UiButton(Listed ? UiButton.Look.List : UiButton.Look.Rail, item.Label, () =>
            {
                Select(index);
                item.Go();
            }, item.Small) { Disabled = item.Disabled };
            button.Entered = () => { if (_pane is null) Select(index); };
            _items.Add(item);
            _buttons.Add(button);
            _rail.Body.AddChild(button);
        }
        _extra = extra;
        if (extra is not null) AddChild(extra);
        _current = _items.Count == 0 || !_items[select].Disabled ? select : Math.Max(0, _items.FindIndex(i => !i.Disabled));
        if (_items.Count > 0) _buttons[_current].Marked = true;
        _bob.Visible = _items.Count > 0;
    }

    /// <summary>Opens an entry as if it had been chosen.</summary>
    public void Choose(string id)
    {
        var i = _items.FindIndex(x => x.Id == id);
        if (i < 0) return;
        Select(i);
        _items[i].Go();
    }

    protected void Select(int index)
    {
        if (_onExtra) LeaveExtra();
        var fresh = index != _current;
        if (fresh) _buttons[_current].Marked = false;
        _current = index;
        _buttons[index].Marked = true;
        _rail.Reveal(_buttons[index].Position.Y, _buttons[index].Position.Y + _buttons[index].Size.Y);
        Point();
        if (fresh) Selected(index);
        QueueRedraw();
    }

    /// <summary>Another entry has been chosen.</summary>
    protected virtual void Selected(int index) { }

    private void LeaveExtra()
    {
        _onExtra = false;
        _extra?.Mark(false);
    }

    /// <summary>Lets the bob hang at the chosen entry.</summary>
    private void Point()
    {
        if (_buttons.Count == 0) return;
        var b = _buttons[_current];
        _bobGoal = Mathf.Max(0, _rail.Position.Y + _rail.Body.Position.Y + b.Position.Y + b.Size.Y / 2);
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
        _pane!.Position = Vector2.Zero;
        _pane.Fit(M, _lotX + (_title ? 4.8f : 2.6f) * M.Rem);
    }

    protected override void Arrange()
    {
        var r = M.Rem;
        _hint = new Letters(Style.Text, M.Font(1));
        _head = new Letters(Style.Big, M.Font(3.6f));
        _small = new Letters(Style.Text, M.Font(0.9f));
        (_lotX, _stem, _mark) = Lot(M);
        FitRail();
        if (_extra is not null)
        {
            _extra.Fit(M, 11.1f * r);
            _extra.Position = new Vector2(_lotX - 1.6f * r - _extra.Size.X, M.Height - 0.8f * M.Edge - _extra.Size.Y).Round();
        }
        _bob.Fit(r);
        Point();
        _bobY = _bobGoal;
        PlaceBob();
        if (_pane is not null) FitPane();
    }

    /// <summary>Where the plumb line hangs: below the middle of the stem of the T, in all menus at the same place.</summary>
    internal static (float X, float Stem, Letters Mark) Lot(in Metrics m)
    {
        var mark = new Letters(Style.Big, Mathf.RoundToInt((m.Width <= 1080 ? 7.4f : 9.4f) * m.Rem));
        var spacing = 0.035f * mark.Size;
        var width = 0f;
        foreach (var c in TitleText[..^1]) width += mark.Width(c.ToString()) + spacing;
        var stem = width + mark.Width("T") / 2;
        return (Mathf.Round(Mathf.Max(2.4f * m.Rem, 0.055f * m.Width) + stem), stem, mark);
    }

    private float MarkSize => (M.Width <= 1080 ? 7.4f : 9.4f) * M.Rem;

    /// <summary>Where the entries begin and, for a list, where they end.</summary>
    protected virtual (float Top, float Bottom) RailRange()
    {
        var low = M.Height <= 620;
        var top = _title ? (low ? 0.09f : 0.13f) * M.Height + 0.8f * MarkSize + (low ? 1.4f : 3.2f) * M.Rem : HeadTop + (low ? 8.6f : 9.6f) * M.Rem;
        return (top, M.Height);
    }

    protected void FitRail()
    {
        var (top, bottom) = RailRange();
        // The names on the left may be as wide as the space beside the line.
        float left = M.Rem, width = _lotX - left, y = 0;
        foreach (var button in _buttons)
        {
            button.Fit(M, Listed ? width : 0);
            button.Position = new Vector2(width - button.Size.X, y);
            y += button.Size.Y;
        }
        _rail.Fit(M, new Rect2(left, Mathf.Round(top), width, bottom - top), y + RailTail(y));
        Point();
    }

    /// <summary>Height of what follows below the entries.</summary>
    protected virtual float RailTail(float top) => 0;
    protected Control RailBody => _rail.Body;

    private void PlaceBob() => _bob.Position = new Vector2(_lotX + 0.5f * M.Line, Mathf.Round(_bobY));

    public override void Tick(float real)
    {
        base.Tick(real);
        _pane?.Ticked?.Invoke();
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

    public override bool Write(InputEventKey key) => _pane is { Active: true } && _pane.Field?.Write(key) == true;

    public override bool Key(string code)
    {
        if (HelpCloses && code == "F1")
        {
            CloseSelf?.Invoke();
            return true;
        }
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
            case "ArrowRight" or "ArrowLeft" or "Enter" or "NumpadEnter" or "Space" when _onExtra:
                _extra!.Key(code);
                return true;
            case "ArrowRight":
                _pane?.Enter();
                return true;
            case "Enter" or "NumpadEnter" or "Space":
                if (_buttons.Count > 0) _buttons[_current].Press();
                return true;
            default:
                return _pane?.Turn(code) == true;
        }
    }

    /// <summary>Up and down through the entries and, in the main menu, the choice of language below them.</summary>
    private void Step(int by)
    {
        if (_buttons.Count == 0) return;
        var count = _buttons.Count + (_extra is null ? 0 : 1);
        var next = _onExtra ? _buttons.Count : _current;
        do next = (next + by + count) % count;
        while (next < _buttons.Count && _items[next].Disabled);
        if (next < _buttons.Count)
        {
            Select(next);
            return;
        }
        GoToExtra();
    }

    /// <summary>Puts the keys on the choice of language.</summary>
    public void GoToExtra()
    {
        if (_extra is null) return;
        if (_buttons.Count > 0) _buttons[_current].Marked = false;
        _onExtra = true;
        _extra.Mark(true);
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
        if (_pane is not null || _onExtra || _items.Count == 0 || _items[_current].Hint is not { } hint) return;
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
        float r = M.Rem, right = _lotX - 1.5f * r, y = HeadTop;
        Pen.Text(this, _head, Mathf.Round(right - _head.Width(Heading)), _head.Baseline(y, 3.6f * r), Heading, Style.Ink, Halo.None);
        y += 4 * r;
        foreach (var text in HeadingLines)
        {
            Pen.Text(this, _hint, Mathf.Round(right - _hint.Width(text)), _hint.Baseline(y, 1.45f * r), text, Style.Dim, Halo.None);
            y += 1.45f * r;
        }
    }
}
