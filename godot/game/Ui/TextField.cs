using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>
/// A line to write in (.fld in src/crew/ui/crew.css). With the keys on it everything typed goes into it; with a gamepad A starts turning
/// the letters, and A ends it.
/// </summary>
public sealed partial class TextField : Control, IStop
{
    private readonly bool _code;
    private Metrics _m;
    private Letters _text = null!;
    private bool _marked, _hover;
    private int _version = -1;
    private double _blink;

    /// <param name="code">Large letters far apart.</param>
    public TextField(TextInput input, bool code = false)
    {
        Input = input;
        _code = code;
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.Ibeam;
        MouseEntered += () => Hover(true);
        MouseExited += () => Hover(false);
    }

    public TextInput Input { get; }
    /// <summary>Grey text while nothing is written.</summary>
    public string Placeholder { get; init; } = "";
    /// <summary>Enter.</summary>
    public Action? Done { get; set; }
    /// <summary>Somebody plays with the gamepad: there A does not end the line but starts turning the letters.</summary>
    public Func<bool>? OnPad { get; set; }
    /// <summary>The mouse has clicked into it: the page puts the keys here.</summary>
    public Action? Wanted { get; set; }
    public bool Marked => _marked;
    public bool Repeats => true;

    private void Hover(bool on)
    {
        _hover = on;
        QueueRedraw();
    }

    public void Mark(bool on)
    {
        if (on && !_marked) GameUi.SoundOf(this)?.UiMove();
        _marked = on;
        if (!on) Input.Dial(false);
        _blink = 0;
        QueueRedraw();
    }

    public void Fit(in Metrics m, float width)
    {
        _m = m;
        _text = _code ? new Letters(Style.Mono, m.Font(1.5f)) : new Letters(Style.Text, m.Font(1.1f));
        Size = new Vector2(width, (_code ? 2.9f : 2.5f) * m.Rem).Round();
        QueueRedraw();
    }

    public bool Key(string code)
    {
        if (Input.Dialing)
        {
            switch (code)
            {
                case "ArrowUp": Input.Turn(1); return true;
                case "ArrowDown": Input.Turn(-1); return true;
                case "ArrowRight": Input.Move(1); return true;
                case "ArrowLeft": Input.Move(-1); return true;
                case "Enter" or "NumpadEnter" or "Escape":
                    Input.Dial(false);
                    return true;
            }
        }
        switch (code)
        {
            case "ArrowRight": Input.Move(1); return true;
            // At the beginning of the line the key leads out of the page.
            case "ArrowLeft": return Input.Move(-1);
            case "Home": Input.Move(-1000); return true;
            case "End": Input.Move(1000); return true;
            case "Enter" or "NumpadEnter":
                if (Input.Alphabet.Length > 0 && OnPad?.Invoke() == true) Input.Dial(true);
                else Done?.Invoke();
                return true;
            default: return false;
        }
    }

    /// <summary>A key as somebody who writes means it. True = it was for this line.</summary>
    public bool Write(InputEventKey key)
    {
        if (key.CtrlPressed || key.MetaPressed)
        {
            // On a German keyboard AltGr counts as Ctrl and Alt.
            if (!key.AltPressed)
            {
                if (key.Keycode == Godot.Key.V) Input.Insert(DisplayServer.ClipboardGet());
                else if (key.Keycode == Godot.Key.C) DisplayServer.ClipboardSet(Input.Text);
                else return false;
                return true;
            }
        }
        switch (key.Keycode)
        {
            case Godot.Key.Backspace: Input.Rub(); return true;
            case Godot.Key.Delete: Input.Delete(); return true;
        }
        if (key.Unicode < 32) return false;
        Input.Dial(false);
        Input.Insert(char.ConvertFromUtf32((int)key.Unicode));
        return true;
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) return;
        AcceptEvent();
        Wanted?.Invoke();
    }

    public override void _Process(double delta)
    {
        var was = _blink % 1 < 0.55;
        _blink = Input.Version == _version ? _blink + delta : 0;
        if (Input.Version == _version && was == (_blink % 1 < 0.55)) return;
        _version = Input.Version;
        QueueRedraw();
    }

    public override void _Draw()
    {
        float r = _m.Rem, line = _m.Line, pad = 0.8f * r;
        var box = new Rect2(Vector2.Zero, Size);
        DrawRect(box, new Color(Style.Shade, 0.6f));
        Pen.Frame(this, box, _marked || _hover ? Style.Ink : Style.Faint, line);
        var baseline = _text.Baseline(0, Size.Y);
        if (Input.Text.Length == 0 && Placeholder.Length > 0 && !Input.Dialing) Pen.Text(this, _text, pad, baseline, Placeholder, Style.Faint, Halo.None);
        // A long text moves to the left so that the caret stays inside.
        var caret = _text.Width(Input.BeforeCaret);
        var shift = Mathf.Max(0, caret + 0.3f * r - (Size.X - 2 * pad));
        var shown = Input.Text;
        var x = pad - shift;
        while (shown.Length > 0 && x < pad - 0.01f)
        {
            var step = char.IsSurrogatePair(shown, 0) ? 2 : 1;
            x += _text.Width(shown[..step]);
            shown = shown[step..];
        }
        if (shown.Length > 0) Pen.Text(this, _text, Mathf.Round(x), baseline, shown, Style.Ink, Halo.None);
        if (!_marked) return;
        Pen.Frame(this, box.Grow(Mathf.Round(0.3f * r)), Style.Sig, line);
        var at = Mathf.Round(pad - shift + caret);
        if (Input.Dialing) DrawRect(new Rect2(at, Size.Y - 0.45f * r, Mathf.Max(_text.Width("M"), _text.Width(Input.AtCaret)), 2 * line), Style.Sig);
        else if (_blink % 1 < 0.55) DrawRect(new Rect2(at, 0.5f * r, line, Size.Y - r), Style.Ink);
    }
}
