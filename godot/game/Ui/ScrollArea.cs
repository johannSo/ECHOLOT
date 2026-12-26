using Godot;

namespace Echolot.Game.Ui;

/// <summary>
/// Shows a part of something longer: with the wheel, the bar on the right or the keys one gets to the rest. With fade the
/// lower end runs out softly (mask-image of .pane in src/ui/style.css).
/// </summary>
public sealed partial class ScrollArea : Control
{
    private const float FadeHeight = 3.2f;
    /// <summary>A step of the wheel in px of the browser, at 16 px per rem.</summary>
    private const float WheelStep = 100 / 16f;

    private readonly Window _window = new();
    private readonly Bar? _bar;
    private readonly bool _fade;
    private Metrics _m;
    private float _length, _at;

    public ScrollArea(bool fade)
    {
        _fade = fade;
        MouseFilter = MouseFilterEnum.Pass;
        AddChild(_window);
        _window.AddChild(Body);
        if (fade) AddChild(_bar = new Bar(this));
    }

    /// <summary>What is scrolled; put the content in here.</summary>
    public Control Body { get; } = new() { MouseFilter = MouseFilterEnum.Ignore };
    /// <summary>The content has moved.</summary>
    public Action? Moved { get; set; }

    /// <summary>Longest way, 0 = everything fits.</summary>
    public float Range => Mathf.Max(0, Mathf.Ceil(_length - Size.Y));

    public float At
    {
        get => _at;
        set
        {
            var next = Mathf.Round(Mathf.Clamp(value, 0, Range));
            if (next == _at) return;
            _at = next;
            Place();
            Moved?.Invoke();
        }
    }

    /// <param name="length">Height of the whole content.</param>
    public void Fit(in Metrics m, Rect2 where, float length)
    {
        _m = m;
        Position = where.Position.Round();
        Size = where.Size.Round();
        // Room below, so that the last line does not end in the soft edge.
        _length = _fade && length > Size.Y ? length + FadeHeight * m.Rem : length;
        _at = Mathf.Clamp(_at, 0, Range);
        _window.Size = Size;
        _window.FadeHeight = _fade && Range > 0 ? Mathf.Round(FadeHeight * m.Rem) : 0;
        Place();
    }

    private void Place()
    {
        Body.Position = new Vector2(0, -_at);
        _bar?.Fit(_m);
    }

    /// <summary>Scrolls so far that a part of the content can be seen.</summary>
    public void Reveal(float top, float bottom)
    {
        if (Range <= 0) return;
        var margin = 0.6f * _m.Rem;
        var end = Size.Y - _window.FadeHeight;
        if (top - margin < _at) At = top - margin;
        else if (bottom + margin > _at + end) At = bottom + margin - end;
    }

    /// <summary>PageUp, PageDown, Home, End; with lines also the arrows. False = another key.</summary>
    public bool Key(string code, bool lines)
    {
        var page = Mathf.Max(3 * _m.Rem, Size.Y - _window.FadeHeight - 2 * _m.Rem);
        switch (code)
        {
            case "PageDown": At += page; break;
            case "PageUp": At -= page; break;
            case "Home": At = 0; break;
            case "End": At = Range; break;
            case "ArrowDown" when lines: At += 2.9f * _m.Rem; break;
            case "ArrowUp" when lines: At -= 2.9f * _m.Rem; break;
            default: return false;
        }
        return true;
    }

    public override void _GuiInput(InputEvent e)
    {
        if (Range <= 0 || e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown or MouseButton.WheelUp } wheel) return;
        AcceptEvent();
        At += (wheel.ButtonIndex == MouseButton.WheelDown ? 1 : -1) * WheelStep * _m.Rem;
    }

    /// <summary>Cuts off what is outside; drawn only as the mask of its children.</summary>
    private sealed partial class Window : Control
    {
        private float _fadeHeight;

        public Window()
        {
            MouseFilter = MouseFilterEnum.Ignore;
            ClipContents = true;
        }

        public float FadeHeight
        {
            get => _fadeHeight;
            set
            {
                _fadeHeight = value;
                ClipChildren = value > 0 ? ClipChildrenMode.Only : ClipChildrenMode.Disabled;
                QueueRedraw();
            }
        }

        public override void _Draw()
        {
            if (_fadeHeight <= 0) return;
            var solid = Size.Y - _fadeHeight;
            DrawRect(new Rect2(0, 0, Size.X, solid), Colors.White);
            Pen.Gradient(this, new Rect2(0, solid, Size.X, _fadeHeight), true, (0, Colors.White), (1, new Color(1, 1, 1, 0)));
        }
    }

    /// <summary>Thin bar at the right edge.</summary>
    private sealed partial class Bar : Control
    {
        private readonly ScrollArea _area;
        private bool _held;

        public Bar(ScrollArea area)
        {
            _area = area;
            MouseFilter = MouseFilterEnum.Stop;
        }

        public void Fit(in Metrics m)
        {
            Visible = _area.Range > 0;
            Size = new Vector2(Mathf.Round(0.5f * m.Rem), _area.Size.Y);
            Position = new Vector2(_area.Size.X - Size.X, 0);
            QueueRedraw();
        }

        private float Thumb => Mathf.Max(24, Size.Y * Size.Y / (_area.Range + Size.Y));

        public override void _GuiInput(InputEvent e)
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } button)
            {
                _held = button.Pressed;
                AcceptEvent();
            }
            else if (_held && e is InputEventMouseMotion motion)
            {
                _area.At += motion.Relative.Y * _area.Range / Mathf.Max(1, Size.Y - Thumb);
                AcceptEvent();
            }
        }

        public override void _Draw()
        {
            if (_area.Range <= 0) return;
            DrawRect(new Rect2(0, (Size.Y - Thumb) * _area.At / _area.Range, Size.X, Thumb), Style.Faint);
        }
    }
}
