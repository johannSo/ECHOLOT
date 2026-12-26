using Echolot.Core.Game;
using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>A question of the story with two or more answers. The game goes on behind it, there is no way around it.</summary>
public sealed partial class ChoiceScreen : MenuScreen
{
    private readonly string _question;
    private readonly List<UiButton> _buttons = [];
    private Letters _big = null!;
    private List<FlowLine> _lines = [];
    private float _top;
    private int _marked = -1;
    private readonly IReadOnlyList<ChoiceOption> _options;
    private readonly Action<string> _pick;

    public ChoiceScreen(string question, IReadOnlyList<ChoiceOption> options, Action<string> pick)
    {
        _question = question;
        (_options, _pick) = (options, pick);
        foreach (var o in options)
        {
            var button = new UiButton(UiButton.Look.Choice, o.Label, () => pick(o.Id), o.Detail);
            _buttons.Add(button);
            AddChild(button);
        }
    }

    /// <summary>Takes an answer by its id, as if it had been clicked.</summary>
    public void Pick(string id)
    {
        if (_options.Any(o => o.Id == id)) _pick(id);
    }

    public override bool Pauses => false;
    public override bool Back() => true;

    protected override void Arrange()
    {
        float r = M.Rem, width = Mathf.Min(58 * r, 0.9f * M.Width), gap = 1.2f * r;
        _big = new Letters(Style.Big, M.Font(2.6f));
        _lines = RichText.Layout(_question, width, _big, rich: false, balanced: true);
        var each = Mathf.Round(Mathf.Min(26 * r, (width - gap * (_buttons.Count - 1)) / _buttons.Count));
        var tall = 0f;
        foreach (var b in _buttons)
        {
            b.Fit(M, each);
            tall = Mathf.Max(tall, b.Size.Y);
        }
        var bottom = M.Height - 0.09f * M.Height;
        var x = (M.Width - each * _buttons.Count - gap * (_buttons.Count - 1)) / 2;
        foreach (var b in _buttons)
        {
            b.Size = new Vector2(each, tall);
            b.Position = new Vector2(x, bottom - tall).Round();
            x += each + gap;
        }
        _top = bottom - tall - 1.8f * r - _lines.Count * 2.6f * 1.15f * r;
    }

    public override bool Key(string code)
    {
        switch (code)
        {
            case "ArrowRight" or "ArrowDown": Mark(_marked < 0 ? 0 : (_marked + 1) % _buttons.Count); return true;
            case "ArrowLeft" or "ArrowUp": Mark(_marked < 0 ? 0 : (_marked + _buttons.Count - 1) % _buttons.Count); return true;
            case "Enter" or "NumpadEnter" or "Space" when _marked >= 0: _buttons[_marked].Press(); return true;
        }
        var digit = code.StartsWith("Digit", StringComparison.Ordinal) ? code[5..] : code.StartsWith("Numpad", StringComparison.Ordinal) ? code[6..] : "";
        if (!int.TryParse(digit, out var n) || n < 1 || n > _buttons.Count) return false;
        _buttons[n - 1].Press();
        return true;
    }

    private void Mark(int index)
    {
        _marked = index;
        for (var i = 0; i < _buttons.Count; i++) _buttons[i].Marked = i == index;
    }

    public override void _Draw()
    {
        Pen.Gradient(this, new Rect2(0, 0, M.Width, M.Height), true, (0.2f, new Color(0, 0, 0, 0)), (0.78f, new Color(0, 0, 0, 0.82f)), (1, new Color(0, 0, 0, 0.82f)));
        Pen.Lines(this, _big, _lines, M.Width / 2, _top, 2.6f * 1.15f * M.Rem, M.Line, Style.Ink, Halo.None, 0.5f);
    }
}
