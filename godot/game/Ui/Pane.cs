using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>
/// Page on the right of a menu: heading, texts, settings and buttons from top to bottom. Built with Heading, Text, Setting
/// and Buttons. The keys walk through the settings and buttons once Enter() has been called.
/// </summary>
public sealed partial class Pane(string title) : Control
{
    private abstract record Block;
    private sealed record HeadingBlock(string Value) : Block;
    private sealed record TextBlock(string Value) : Block;
    private sealed record SettingBlock(string Label, SegmentRow Row, IReadOnlyList<string> Notes) : Block;
    private sealed record ButtonBlock(IReadOnlyList<UiButton> Buttons) : Block;

    private readonly record struct Piece(Letters Font, List<FlowLine> Lines, Vector2 At, float Height, Color Color);

    private readonly List<Block> _blocks = [];
    private readonly List<Piece> _pieces = [];
    private Metrics _m;
    private int _row = -1, _button;

    /// <summary>The keys are on this page, not on the entries of the menu.</summary>
    public bool Active => _row >= 0;

    public Pane Heading(string text) => Add(new HeadingBlock(text));
    public Pane Text(string text) => Add(new TextBlock(text));

    public Pane Setting(string label, SegmentRow row, params IReadOnlyList<string> notes)
    {
        AddChild(row);
        return Add(new SettingBlock(label, row, notes));
    }

    public Pane Buttons(params IReadOnlyList<UiButton> buttons)
    {
        foreach (var b in buttons) AddChild(b);
        return Add(new ButtonBlock(buttons));
    }

    private Pane Add(Block block)
    {
        _blocks.Add(block);
        return this;
    }

    public void Fit(in Metrics m, float width)
    {
        _m = m;
        MouseFilter = MouseFilterEnum.Ignore;
        _pieces.Clear();
        float r = m.Rem, y = 0;
        Letters big = new(Style.Big, m.Font(2.7f)), body = new(Style.Text, m.Font(1)), label = new(Style.Text, m.Font(1.02f)), head = new(Style.Medium, m.Font(1.12f)), note = new(Style.Text, m.Font(0.88f));

        void Put(Letters font, string text, float x, float wide, float lineHeight, Color color)
        {
            var lines = RichText.Layout(text, wide, font, rich: false);
            _pieces.Add(new Piece(font, lines, new Vector2(x, y), lineHeight, color));
            y += lines.Count * lineHeight;
        }

        Put(big, title, 0, width, 2.7f * 1.05f * r, Style.Ink);
        y += 1.4f * r;
        foreach (var block in _blocks)
        {
            switch (block)
            {
                case HeadingBlock h:
                    y += 1.9f * r;
                    Put(head, h.Value, 0, width, 1.12f * 1.3f * r, Style.Ink);
                    y += 0.7f * r;
                    break;
                case TextBlock t:
                    Put(body, t.Value, 0, Mathf.Min(width, 38 * r), 1.45f * r, Style.Dim);
                    y += 0.8f * r;
                    break;
                case SettingBlock s:
                    var column = (m.Width <= 1080 ? 11.9f : 14.4f) * r;
                    var height = 2.6f * r;
                    s.Row.Fit(m, Mathf.Min(18 * r, width - column));
                    s.Row.Position = new Vector2(column, y + (height - s.Row.Size.Y) / 2).Round();
                    var start = y;
                    Put(label, s.Label, 0, column - r, height, Style.Ink);
                    y = start + height + (s.Notes.Count > 0 ? 0.3f * r : 0);
                    foreach (var n in s.Notes) Put(note, n, column, width - column, 0.88f * 1.45f * r, Style.Dim);
                    if (s.Notes.Count > 0) y += 0.5f * r;
                    break;
                case ButtonBlock b:
                    y += 0.6f * r;
                    var x = 0f;
                    var tall = 0f;
                    foreach (var button in b.Buttons)
                    {
                        button.Fit(m);
                        button.Position = new Vector2(x, y).Round();
                        x += button.Size.X + 0.8f * r;
                        tall = button.Size.Y;
                    }
                    y += tall + 0.8f * r;
                    break;
            }
        }
        Size = new Vector2(width, y);
        QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (var p in _pieces) Pen.Lines(this, p.Font, p.Lines, p.At.X, p.At.Y, p.Height, _m.Line, p.Color, Halo.None);
    }

    // ---------- Keys ----------

    private List<Block> Rows => _blocks.FindAll(b => b is SettingBlock or ButtonBlock);

    public void Enter()
    {
        if (Rows.Count > 0) Mark(0);
    }

    public void Leave() => Mark(-1);

    private void Mark(int row)
    {
        var rows = Rows;
        for (var i = 0; i < rows.Count; i++)
        {
            switch (rows[i])
            {
                case SettingBlock s when i == row: s.Row.MarkChecked(); break;
                case SettingBlock s: s.Row.Mark(-1); break;
                case ButtonBlock b:
                    if (row != _row) _button = 0;
                    for (var k = 0; k < b.Buttons.Count; k++) b.Buttons[k].Marked = i == row && k == _button;
                    break;
            }
        }
        _row = row;
    }

    /// <summary>Returns false for a key that leads out of the page.</summary>
    public bool Key(string code)
    {
        var rows = Rows;
        switch (code)
        {
            case "ArrowDown" or "ArrowUp":
                Mark((_row + (code == "ArrowDown" ? 1 : -1) + rows.Count) % rows.Count);
                return true;
            case "ArrowRight" or "ArrowLeft":
                var by = code == "ArrowRight" ? 1 : -1;
                if (rows[_row] is SettingBlock s) return s.Row.Step(by) || by > 0;
                var buttons = ((ButtonBlock)rows[_row]).Buttons;
                if (_button + by < 0) return false;
                _button = Math.Min(buttons.Count - 1, _button + by);
                Mark(_row);
                return true;
            case "Enter" or "NumpadEnter" or "Space":
                if (rows[_row] is SettingBlock setting) setting.Row.Press();
                else ((ButtonBlock)rows[_row]).Buttons[_button].Go();
                return true;
            default:
                return false;
        }
    }
}
