using Echolot.Core;
using Echolot.Core.Crew;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>The eight phrases in a circle; the mouse or the stick picks one (.pwheel in src/crew/ui/people.css).</summary>
public sealed partial class PhraseWheelPart : Part
{
    private Letters _text = null!;
    private int _pick = -1;

    protected override float FadeIn => 0.12f;

    protected override void Arrange()
    {
        _text = new Letters(Style.Text, M.Font(1.12f));
        MoveTo(M.Width / 2, 0.46f * M.Height);
    }

    public void Refresh(Pings pings)
    {
        On = pings.Open;
        if (_pick == pings.Pick) return;
        _pick = pings.Pick;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var r = M.Rem;
        Pen.Shadow(this, Pen.Spot, -19 * r, -12.5f * r, 19 * r, 12.5f * r);
        DrawCircle(Vector2.Zero, 0.25f * r, Style.DimHud);
        for (var i = 0; i < Pings.Phrases.Count; i++)
        {
            string text = Pings.Phrases[i];
            var turn = i * Mathf.Tau / Pings.Phrases.Count;
            var middle = new Vector2(Mathf.Sin(turn) * 11.5f, -Mathf.Cos(turn) * 7.4f) * r;
            var size = new Vector2(_text.Width(text) + 1.6f * r, 1.12f * 1.45f * r + 0.8f * r);
            var box = new Rect2((middle - size / 2).Round(), size.Round());
            DrawRect(box, i == _pick ? Style.Ink : new Color(Style.Shade, 0.55f));
            if (i == _pick) DrawRect(new Rect2(box.Position.X, box.End.Y - 0.14f * r, box.Size.X, 0.14f * r), Style.Sig);
            Pen.Text(this, _text, Mathf.Round(box.Position.X + 0.8f * r), _text.Baseline(box.Position.Y, box.Size.Y), text, i == _pick ? new Color("07090b") : Style.Ink, i == _pick ? Halo.None : Halo.Hud);
        }
    }
}

/// <summary>What somebody has just called, as a line above the prompts (.pline).</summary>
public sealed partial class PhraseLinePart : Part
{
    private Letters _name = null!, _text = null!;
    private (string Name, string Text, string Color) _line;

    protected override void Arrange()
    {
        _name = new Letters(Style.Medium, M.Font(1.12f));
        _text = new Letters(Style.Text, M.Font(1.12f));
    }

    /// <param name="bottom">Upper edge of whatever stands below it, px from the top.</param>
    public void Refresh(Pings pings, float bottom)
    {
        On = pings.Line is not null;
        if (pings.Line is not { } line) return;
        MoveTo(M.Width / 2, bottom - 0.5f * M.Rem);
        if (line == _line) return;
        _line = line;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_line.Text is null) return;
        float r = M.Rem, name = _name.Width(_line.Name), text = _text.Width(_line.Text), width = name + 0.6f * r + text + 3.2f * r, height = 1.12f * 1.4f * r + 0.46f * r;
        Pen.Band(this, new Rect2(Mathf.Round(-width / 2), -height, width, height), 0.14f);
        var x = Mathf.Round(-width / 2 + 1.6f * r);
        Pen.Text(this, _name, x, _name.Baseline(-height, height), _line.Name, new Color(_line.Color));
        Pen.Text(this, _text, Mathf.Round(x + name + 0.6f * r), _text.Baseline(-height, height), _line.Text, Style.Ink);
    }
}

/// <summary>Without air on the ground: the edge of the picture is dark and breathes (.pdown).</summary>
public sealed partial class DownPart : Part
{
    private Letters _text = null!, _number = null!;
    private readonly GradientTexture2D _veil = new()
    {
        Width = 128, Height = 128, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.46f), FillTo = new Vector2(1.21f, 0.46f),
        Gradient = new Gradient { Offsets = [0.2f, 0.58f, 0.88f], Colors = [new Color(0.008f, 0.012f, 0.016f, 0), new Color(0.008f, 0.012f, 0.016f, 0.62f), new Color(0.008f, 0.012f, 0.016f, 0.95f)] },
    };
    private string _notice = "", _seconds = "";
    private int _left = -1;

    protected override float FadeIn => 1.4f;

    protected override void Arrange()
    {
        Size = new Vector2(M.Width, M.Height);
        _text = new Letters(Style.Text, M.Font(1.32f));
        _number = new Letters(Style.Mono, M.Font(1.6f));
    }

    public void Refresh(Help help)
    {
        On = help.Down;
        if (!On) return;
        _veil.Gradient.SetOffset(0, 0.2f + 0.07f * (float)help.Breath);
        if (help.Seconds == _left && ReferenceEquals(help.Notice, _notice)) return;
        (_left, _notice) = (help.Seconds, help.Notice ?? "");
        _seconds = $"{_left} s";
        QueueRedraw();
    }

    public override void _Draw()
    {
        var r = M.Rem;
        DrawTextureRect(_veil, new Rect2(Vector2.Zero, Size), false);
        float x = M.Width / 2, y = 0.19f * M.Height;
        Pen.Text(this, _text, Mathf.Round(x - _text.Width(_notice) / 2), _text.Baseline(y, 1.9f * r), _notice, Style.Ink);
        Pen.Text(this, _number, Mathf.Round(x - _number.Width(_seconds) / 2), _number.Baseline(y + 2.2f * r, 1.9f * r), _seconds, Style.Ink);
    }
}
