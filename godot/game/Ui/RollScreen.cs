using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>The credits after the last mission: port of runCredits() in src/ui/credits.ts.</summary>
public sealed partial class RollScreen : MenuScreen
{
    private readonly Control _text = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly List<Block> _blocks = [];
    private readonly Action _end;
    private CreditsRoll? _roll;
    private Letters _hint = null!;
    private List<FlowLine> _foot = [];
    private bool _fast, _ended;

    public RollScreen(Action end, ICrew? crew = null)
    {
        _end = end;
        AddChild(_text);
        foreach (var line in CreditsText.Roll(crew))
        {
            _blocks.Add(line.Kind switch
            {
                RollKind.Mark => new MarkBlock(line.Text),
                RollKind.Small => new ParagraphBlock(line.Text) { LineHeight = 1.5f, Under = 0.3f, Align = 0.5f, Balanced = true },
                RollKind.Heading => new ParagraphBlock(line.Text) { Font = Style.Medium, FontSize = 1.05f, LineHeight = 1.4f, Over = 3.4f, Under = 0.6f, Align = 0.5f },
                RollKind.Cast => new CastBlock(line.Text, line.Name!),
                RollKind.Quote => new ParagraphBlock(line.Text) { Font = Style.Big, FontSize = 2.3f, LineHeight = 1.3f, Color = Style.Ink, Over = 5, Under = 1, Align = 0.5f, Balanced = true },
                _ => new ParagraphBlock(line.Text) { FontSize = 1.28f, LineHeight = 1.5f, Color = Style.Ink, Under = 0.3f, Align = 0.5f, Balanced = true },
            });
        }
        foreach (var block in _blocks) _text.AddChild(block);
    }

    /// <summary>The world goes on behind it.</summary>
    public override bool Pauses => false;
    /// <summary>For tests.</summary>
    public CreditsRoll? Roll => _roll;

    protected override void Arrange()
    {
        var width = Mathf.Min(44 * M.Rem, 0.84f * M.Width);
        var length = Block.Stack(_blocks, M, 0, width);
        // As in the browser version a change of the window does not begin again from the start.
        _roll ??= new CreditsRoll(M.Height, length);
        _text.Position = new Vector2(Mathf.Round((M.Width - width) / 2), (float)_roll.Y);
        _hint = new Letters(Style.Text, M.Font(1.28f));
        _foot = RichText.Layout([new TextPiece(Loc.L("Leertaste", "Space"), true), new TextPiece(Loc.L("schneller", "faster") + Fmt.Nbsp + Fmt.Nbsp, false), new TextPiece("Esc", true), new TextPiece(Loc.L("beenden", "close"), false)], M.Width, _hint);
    }

    public override void Tick(float real)
    {
        base.Tick(real);
        _roll!.Fast = _fast;
        _roll.Tick(real);
        _text.Position = new Vector2(_text.Position.X, (float)_roll.Y);
        if (_roll.Done) End();
    }

    public override bool Key(string code)
    {
        if (code is not ("Space" or "ArrowDown")) return false;
        _fast = true;
        return true;
    }

    public override void KeyUp(string code)
    {
        if (code is "Space" or "ArrowDown") _fast = false;
    }

    public override void LetGo() => _fast = false;

    public override bool Back()
    {
        End();
        return true;
    }

    public void End()
    {
        if (_ended) return;
        _ended = true;
        _end();
    }

    public override void _Draw()
    {
        Pen.Gradient(this, new Rect2(0, 0, M.Width, M.Height), false, (0, new Color(0, 0, 0, 0.45f)), (0.35f, new Color(0, 0, 0, 0.8f)), (0.65f, new Color(0, 0, 0, 0.8f)), (1, new Color(0, 0, 0, 0.45f)));
        var line = 1.28f * 1.5f * M.Rem;
        Pen.Lines(this, _hint, _foot, M.Width - M.Edge, M.Height - 0.8f * M.Edge - 0.3f * M.Rem - line, line, M.Line, Style.Dim, Halo.None, 1);
    }

    /// <summary>Person on the left of the middle, who has played them on the right.</summary>
    private sealed partial class CastBlock(string person, string name) : Block
    {
        private Letters _font = null!;
        private List<FlowLine> _person = [], _name = [];

        public override float Below => 0.2f;
        private float Line => 1.28f * 1.5f * M.Rem;

        protected override float Arrange(float width)
        {
            _font = new Letters(Style.Text, M.Font(1.28f));
            var half = (width - 1.4f * M.Rem) / 2;
            _person = RichText.Layout(person, half, _font, rich: false);
            _name = RichText.Layout(name, half, _font, rich: false);
            return Mathf.Max(_person.Count, _name.Count) * Line;
        }

        public override void _Draw()
        {
            Pen.Lines(this, _font, _person, Size.X / 2 - 0.7f * M.Rem, 0, Line, M.Line, Style.Dim, Halo.None, 1);
            Pen.Lines(this, _font, _name, Size.X / 2 + 0.7f * M.Rem, 0, Line, M.Line, Style.Ink, Halo.None);
        }
    }

    /// <summary>The name of the game, spaced a little.</summary>
    private sealed partial class MarkBlock(string text) : Block
    {
        private Letters _font = null!;

        protected override float Arrange(float width)
        {
            _font = new Letters(Style.Big, M.Font(7));
            return 7 * M.Rem;
        }

        public override void _Draw()
        {
            var spacing = 0.035f * _font.Size;
            var width = 0f;
            foreach (var c in text) width += _font.Width(c.ToString()) + spacing;
            var x = (Size.X - width) / 2;
            foreach (var c in text)
            {
                var letter = c.ToString();
                Pen.Text(this, _font, Mathf.Round(x), _font.Baseline(0, Size.Y), letter, Style.Ink, Halo.None);
                x += _font.Width(letter) + spacing;
            }
        }
    }
}
