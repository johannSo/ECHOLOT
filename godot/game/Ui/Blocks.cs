using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>Part of a page. Lay sets its size; it draws itself.</summary>
public abstract partial class Block : Control
{
    protected Metrics M { get; private set; }

    protected Block() => MouseFilter = MouseFilterEnum.Ignore;

    /// <summary>Least distance to its neighbours, in rem.</summary>
    public virtual float Above => 0;
    public virtual float Below => 0;
    /// <summary>What the keys can be on, from top to bottom.</summary>
    public virtual IReadOnlyList<IStop> Stops => [];

    public void Lay(in Metrics m, float width)
    {
        M = m;
        Size = new Vector2(width, Mathf.Ceil(Arrange(width)));
        QueueRedraw();
    }

    /// <summary>Places blocks below each other and returns their height. Margins that meet count once, as in a style sheet.</summary>
    public static float Stack(IReadOnlyList<Block> blocks, in Metrics m, float left, float width)
    {
        float y = 0, below = 0;
        for (var i = 0; i < blocks.Count; i++)
        {
            var block = blocks[i];
            if (i > 0) y += Mathf.Max(below, block.Above) * m.Rem;
            block.Position = new Vector2(Mathf.Round(left), Mathf.Round(y));
            block.Lay(m, Mathf.Round(width));
            y += block.Size.Y;
            below = block.Below;
        }
        return y;
    }

    /// <summary>Breaks the texts for a width and returns the height.</summary>
    protected abstract float Arrange(float width);
}

/// <summary>Text in one font. Subclasses only say which.</summary>
public abstract partial class PlainBlock(string text) : Block
{
    private Letters _font = null!;
    private List<FlowLine> _lines = [];

    protected abstract (Font Font, float Size, float LineHeight, Color Color) Look { get; }
    /// <summary>Greatest width in rem.</summary>
    protected virtual float Widest => float.PositiveInfinity;

    protected override float Arrange(float width)
    {
        _font = new Letters(Look.Font, M.Font(Look.Size));
        _lines = RichText.Layout(text, Mathf.Min(width, Widest * M.Rem), _font, rich: false);
        return _lines.Count * Look.Size * Look.LineHeight * M.Rem;
    }

    public override void _Draw() => Pen.Lines(this, _font, _lines, 0, 0, Look.Size * Look.LineHeight * M.Rem, M.Line, Look.Color, Halo.None);
}

/// <summary>Title of the page (h2).</summary>
public sealed partial class TitleBlock(string text, float below = 1.4f) : PlainBlock(text)
{
    public override float Below => below;
    protected override (Font, float, float, Color) Look => (Style.Big, 2.7f, 1.05f, Style.Ink);
}

/// <summary>Heading within the page (h3).</summary>
public sealed partial class HeadingBlock(string text, float above = 1.9f) : PlainBlock(text)
{
    public override float Above => above;
    public override float Below => 0.7f;
    protected override (Font, float, float, Color) Look => (Style.Medium, 1.12f, 1.3f, Style.Ink);
}

/// <summary>Paragraph.</summary>
public sealed partial class TextBlock(string text, float below = 0.8f) : PlainBlock(text)
{
    public override float Below => below;
    protected override (Font, float, float, Color) Look => (Style.Text, 1, 1.45f, Style.Dim);
    protected override float Widest => 38;
}

/// <summary>Text of any look.</summary>
public sealed partial class ParagraphBlock(string text) : Block
{
    private Letters _font = null!;
    private List<FlowLine> _lines = [];

    public Font Font { get; init; } = Style.Text;
    /// <summary>In rem.</summary>
    public float FontSize { get; init; } = 1;
    /// <summary>In parts of the font size.</summary>
    public float LineHeight { get; init; } = 1.45f;
    public Color Color { get; init; } = Style.Dim;
    /// <summary>Margins, in rem.</summary>
    public float Over { get; init; }
    public float Under { get; init; }
    /// <summary>Space left free on the right, in rem.</summary>
    public float Room { get; init; }
    /// <summary>Least height, in rem.</summary>
    public float Least { get; init; }
    /// <summary>0 = on the left, 0.5 = in the middle, 1 = on the right.</summary>
    public float Align { get; init; }
    /// <summary>Lines of about the same length.</summary>
    public bool Balanced { get; init; }

    public override float Above => Over;
    public override float Below => Under;

    protected override float Arrange(float width)
    {
        _font = new Letters(Font, M.Font(FontSize));
        _lines = RichText.Layout(text, width - Room * M.Rem, _font, rich: false, Balanced);
        return Mathf.Max(Least * M.Rem, _lines.Count * FontSize * LineHeight * M.Rem);
    }

    public override void _Draw() => Pen.Lines(this, _font, _lines, Align * Size.X, 0, FontSize * LineHeight * M.Rem, M.Line, Color, Halo.None, Align);
}

/// <summary>A row of buttons.</summary>
public sealed partial class ButtonsBlock : Block
{
    private readonly ButtonRow _row;

    public ButtonsBlock(IReadOnlyList<UiButton> buttons) => AddChild(_row = new ButtonRow(buttons));

    public override float Above => 1.4f;
    public override IReadOnlyList<IStop> Stops => [_row];

    protected override float Arrange(float width)
    {
        _row.Fit(M, width);
        return _row.Size.Y;
    }
}

/// <summary>Label, control and notes below it (.set).</summary>
public sealed partial class SettingBlock : Block
{
    private readonly string _label;
    private readonly IReadOnlyList<string> _notes;
    private readonly Control _control;
    private Letters _big = null!, _small = null!;
    private List<FlowLine> _name = [];
    private readonly List<List<FlowLine>> _below = [];
    private float _row, _column;

    public SettingBlock(string label, Control control, params IReadOnlyList<string> notes)
    {
        (_label, _control, _notes) = (label, control, notes);
        AddChild(control);
    }

    public static SettingBlock For(SettingRow row)
    {
        Control control = row switch
        {
            RangeRow range => new Slider(range),
            ChoiceRow choice => new SegmentRow(choice.Options, choice.Get(), choice.Set),
            TextRow text => new TextField(text.Input) { Placeholder = text.Placeholder },
            _ => throw new ArgumentOutOfRangeException(nameof(row)),
        };
        return row.Note is null ? new SettingBlock(row.Label, control) : new SettingBlock(row.Label, control, row.Note);
    }

    public override IReadOnlyList<IStop> Stops => [(IStop)_control];

    protected override float Arrange(float width)
    {
        float r = M.Rem, label = (M.Width <= 1080 ? 10.5f : 13) * r, value = (M.Width <= 1080 ? 4 : 4.4f) * r, gap = 1.4f * r;
        _column = label + gap;
        var middle = width - _column - gap - value;
        if (M.Width > 1080) middle = Mathf.Min(20 * r, middle);
        if (_control is Slider slider) slider.Fit(M, middle, middle + gap + value);
        else if (_control is TextField field) field.Fit(M, middle + gap + value);
        else ((SegmentRow)_control).Fit(M, middle);
        _big = new Letters(Style.Text, M.Font(1.02f));
        _small = new Letters(Style.Text, M.Font(0.88f));
        _name = RichText.Layout(_label, label, _big, rich: false);
        _below.Clear();
        foreach (var note in _notes) _below.Add(RichText.Layout(note, middle + gap + value, _small, rich: false));
        _row = Mathf.Max(_control.Size.Y, _name.Count * 1.48f * r);
        if (_notes.Count == 0) _row = Mathf.Max(_row, 2.6f * r);
        _control.Position = new Vector2(_column, (_row - _control.Size.Y) / 2).Round();
        return _notes.Count == 0 ? _row : _row + NoteTop + _below.Sum(n => n.Count) * NoteLine + 0.5f * r;
    }

    /// <summary>The choice of language keeps its note a little away.</summary>
    private float NoteTop => (_notes.Count > 1 ? 0.4f : -0.1f) * M.Rem;
    private float NoteLine => 0.88f * 1.45f * M.Rem;

    public override void _Draw()
    {
        var height = 1.48f * M.Rem;
        Pen.Lines(this, _big, _name, 0, (_row - _name.Count * height) / 2, height, M.Line, Style.Ink, Halo.None);
        var y = _row + NoteTop;
        foreach (var note in _below) y = Pen.Lines(this, _small, note, _column, y, NoteLine, M.Line, Style.Dim, Halo.None);
    }
}

/// <summary>All keys in two columns, or in one if the window is narrow (.cols, .keys).</summary>
public sealed partial class KeysBlock(IReadOnlyList<ControlGroup> groups) : Block
{
    private sealed record Row(List<string> Keys, List<FlowLine> What, float X, float Y, float Height);

    private readonly List<Row> _rows = [];
    private readonly List<(string Text, float X, float Y)> _titles = [];
    private Letters _head = null!, _key = null!, _text = null!;
    private float _keyWidth;

    public override float Below => 1.9f;

    protected override float Arrange(float width)
    {
        var r = M.Rem;
        _head = new Letters(Style.Medium, M.Font(1.12f));
        _key = new Letters(Style.Medium, M.Font(0.88f));
        _text = new Letters(Style.Text, M.Font(1));
        _rows.Clear();
        _titles.Clear();
        var columns = M.Width <= 1080 ? 1 : 2;
        var column = (width - (columns - 1) * 1.8f * r) / columns;
        var labels = groups.Select(g => g.Rows.Select(k => k.Labels()).ToList()).ToList();
        var heights = groups.Select((g, i) => Section(g, labels[i], column, 0, 0, false)).ToList();
        // The first column takes sections until both are about equally high.
        var split = groups.Count;
        if (columns == 2)
        {
            var best = float.PositiveInfinity;
            for (var i = 1; i < groups.Count; i++)
            {
                var high = Mathf.Max(heights.Take(i).Sum() + (i - 1) * 1.9f * r, heights.Skip(i).Sum() + (groups.Count - i - 1) * 1.9f * r);
                if (high >= best) continue;
                (best, split) = (high, i);
            }
        }
        float y = 0, tallest = 0;
        for (var i = 0; i < groups.Count; i++)
        {
            if (i == split) y = 0;
            y += Section(groups[i], labels[i], column, i < split ? 0 : column + 1.8f * r, y, true);
            tallest = Mathf.Max(tallest, y);
            y += 1.9f * r;
        }
        return tallest;
    }

    private float KeyWidth(string name) => Mathf.Round(Mathf.Max(1.9f * M.Rem, _key.Width(name) + M.Rem + 2 * M.Line));

    private float Section(ControlGroup group, List<List<string>> labels, float width, float x, float top, bool keep)
    {
        var r = M.Rem;
        var y = top + (1.12f * 1.3f + 0.7f) * r;
        _keyWidth = 9.3f * r;
        foreach (var names in labels) _keyWidth = Mathf.Max(_keyWidth, names.Sum(n => KeyWidth(n) + 0.3f * r));
        _starts[group] = _keyWidth;
        if (keep) _titles.Add((group.Title, x, top));
        for (var i = 0; i < labels.Count; i++)
        {
            var what = RichText.Layout(group.Rows[i].What, width - _keyWidth - 0.8f * r, _text, rich: false);
            var height = Mathf.Max(1.8f * r, what.Count * 1.45f * r);
            if (keep) _rows.Add(new Row(labels[i], what, x, y, height));
            y += height + (i < labels.Count - 1 ? 0.3f * r : 0);
        }
        return y - top;
    }

    private readonly Dictionary<ControlGroup, float> _starts = [];

    public override void _Draw()
    {
        float r = M.Rem, line = M.Line;
        foreach (var (text, x, y) in _titles) Pen.Text(this, _head, x, _head.Baseline(y, 1.12f * 1.3f * r), text, Style.Ink, Halo.None);
        var n = 0;
        foreach (var group in groups)
        {
            for (var i = 0; i < group.Rows.Count; i++)
            {
                var row = _rows[n++];
                var x = row.X;
                foreach (var name in row.Keys)
                {
                    var box = new Rect2(x, row.Y + (row.Height - 1.64f * r) / 2, KeyWidth(name), 1.64f * r);
                    box = new Rect2(box.Position.Round(), box.Size.Round());
                    Pen.Frame(this, box, Style.Faint, line);
                    Pen.Text(this, _key, Mathf.Round(box.Position.X + (box.Size.X - _key.Width(name)) / 2), _key.Baseline(box.Position.Y, box.Size.Y), name, Style.Ink, Halo.None);
                    x += box.Size.X + 0.3f * r;
                }
                Pen.Lines(this, _text, row.What, row.X + _starts[group] + 0.8f * r, row.Y + (row.Height - row.What.Count * 1.45f * r) / 2, 1.45f * r, line, Style.Ink, Halo.None);
            }
        }
    }
}

/// <summary>A heading with its list, or paragraphs, of the sources (.src).</summary>
public sealed partial class SourcesBlock(string? heading, IReadOnlyList<CreditBlock> items) : Block
{
    private Letters _head = null!, _item = null!, _text = null!;
    private List<FlowLine> _title = [];
    private readonly List<(bool Item, List<FlowLine> Lines, float Y)> _lines = [];

    public override float Above => heading is null ? 0 : 1.6f;
    public override float Below => items.Count > 0 && items[^1].Kind == CreditKind.Paragraph ? 0.8f : heading is not null && items.Count == 0 ? 0.7f : 0.35f;

    protected override float Arrange(float width)
    {
        var r = M.Rem;
        _head = new Letters(Style.Medium, M.Font(1.12f));
        _item = new Letters(Style.Text, M.Font(0.95f));
        _text = new Letters(Style.Text, M.Font(1));
        _title = heading is null ? [] : RichText.Layout(heading, width, _head, rich: false);
        var y = _title.Count * 1.12f * 1.3f * r;
        var gap = heading is null ? 0 : 0.7f * r;
        _lines.Clear();
        foreach (var block in items)
        {
            y += gap;
            var item = block.Kind == CreditKind.Item;
            var lines = RichText.Layout(block.Text, item ? width : Mathf.Min(width, 38 * r), item ? _item : _text, rich: false);
            _lines.Add((item, lines, y));
            y += lines.Count * (item ? 0.95f : 1) * 1.45f * r;
            gap = (item ? 0.35f : 0.8f) * r;
        }
        return y;
    }

    public override void _Draw()
    {
        var r = M.Rem;
        Pen.Lines(this, _head, _title, 0, 0, 1.12f * 1.3f * r, M.Line, Style.Ink, Halo.None);
        foreach (var (item, lines, y) in _lines) Pen.Lines(this, item ? _item : _text, lines, 0, y, (item ? 0.95f : 1) * 1.45f * r, M.Line, Style.Dim, Halo.None);
    }

    /// <summary>One block per heading with everything below it.</summary>
    public static IEnumerable<SourcesBlock> Of(List<CreditBlock> blocks)
    {
        string? heading = null;
        var items = new List<CreditBlock>();
        foreach (var block in blocks)
        {
            if (block.Kind != CreditKind.Heading)
            {
                items.Add(block);
                continue;
            }
            if (heading is not null || items.Count > 0) yield return new SourcesBlock(heading, items);
            heading = block.Text;
            items = [];
        }
        yield return new SourcesBlock(heading, items);
    }
}

/// <summary>Labels on the left, values on the right, with thin lines between them (.fxl, .fx of the logbook).</summary>
/// <param name="column">The values begin at the same place instead of ending there (.fxl); then at most 30 rem wide.</param>
public sealed partial class FactsBlock(IReadOnlyList<LogFact> facts, bool column = false) : Block
{
    private Letters _text = null!;
    private readonly List<(List<FlowLine> Label, List<FlowLine> Value, float Y, float Height)> _rows = [];
    private float _width, _start;

    public override float Above => 1.4f;

    protected override float Arrange(float width)
    {
        var r = M.Rem;
        _text = new Letters(Style.Text, M.Font(1));
        _width = column ? Mathf.Min(width, 30 * r) : width;
        _rows.Clear();
        var y = M.Line;
        foreach (var fact in facts)
        {
            // The label keeps its width as far as possible, the value is broken.
            var label = fact.Label is null ? [] : RichText.Layout(fact.Label, 0.45f * _width, _text, rich: false);
            var value = RichText.Layout(fact.Value, _width - (fact.Label is null ? 0 : Pen.Width(label) + 1.5f * r), _text, rich: false);
            var height = Mathf.Round(Math.Max(label.Count, value.Count) * 1.45f * r + r + M.Line);
            _rows.Add((label, value, y, height));
            y += height;
        }
        _start = _width - _rows.Max(row => Pen.Width(row.Value));
        return y;
    }

    public override void _Draw()
    {
        var r = M.Rem;
        DrawRect(new Rect2(0, 0, _width, M.Line), Style.Hair);
        foreach (var (label, value, y, height) in _rows)
        {
            Pen.Lines(this, _text, label, 0, y + 0.5f * r, 1.45f * r, M.Line, Style.Dim, Halo.None);
            Pen.Lines(this, _text, value, label.Count == 0 ? 0 : column ? _start : _width, y + 0.5f * r, 1.45f * r, M.Line, Style.Ink, Halo.None, label.Count == 0 || column ? 0 : 1);
            DrawRect(new Rect2(0, y + height - M.Line, _width, M.Line), Style.Hair);
        }
    }
}
