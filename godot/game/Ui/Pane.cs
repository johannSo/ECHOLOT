using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>
/// Page on the right of a menu: blocks from top to bottom, with a bar if they are longer than the window. The keys walk
/// through its <see cref="IStop"/>s once Enter() has been called; a page without any is moved by them instead.
/// </summary>
public sealed partial class Pane : Control
{
    private readonly ScrollArea _area = new(fade: true);
    private readonly List<Block> _blocks = [];
    private readonly bool _wide;
    private bool _active;
    /// <summary>What the keys are on, null = nothing, and which one it was from above. The list can change without the page being asked.</summary>
    private IStop? _stop;
    private int _place;
    private Metrics _m;
    private float _left;

    /// <summary>Every frame while the page is open.</summary>
    public Action? Ticked { get; init; }
    /// <summary>The page is gone.</summary>
    public Action? Left { get; init; }

    public override void _ExitTree() => Left?.Invoke();

    /// <param name="wide">For two columns.</param>
    public Pane(bool wide = false)
    {
        _wide = wide;
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_area);
    }

    public Pane(string title, bool wide = false) : this(wide) => Add(new TitleBlock(title));

    /// <summary>The keys are on this page, not on the entries of the menu.</summary>
    public bool Active => _active;
    /// <summary>A slider has the keys.</summary>
    public bool Repeats => _active && _stop?.Repeats == true;

    /// <summary>The line the keys are on, if it is one to write in.</summary>
    public TextField? Field => _active ? _stop as TextField : null;

    public Pane Add(Block block)
    {
        _blocks.Add(block);
        _area.Body.AddChild(block);
        return this;
    }

    public Pane Heading(string text) => Add(new HeadingBlock(text));
    public Pane Text(string text) => Add(new TextBlock(text));
    public Pane Buttons(params IReadOnlyList<UiButton> buttons) => Add(new ButtonsBlock(buttons));

    /// <param name="left">Where the line of the menu ends and the page begins.</param>
    public void Fit(in Metrics m, float left)
    {
        // .pane: 0.5 rem of padding on the left (for the frame around what the keys are on) and 1 rem on the right.
        (_m, _left) = (m, left);
        // Also the fields that only stand there now.
        foreach (var block in _blocks) foreach (var stop in block.Stops) if (stop is TextField field) field.Wanted ??= () => Go(field);
        float r = m.Rem, x = left - 0.5f * r, right = (m.Width <= 1080 ? 1.4f : 3) * r;
        var width = Mathf.Min((_wide ? 60 : 50) * r, m.Width - right - x);
        var top = (m.Height <= 620 ? 0.08f : 0.12f) * m.Height;
        var y = Block.Stack(_blocks, m, 0.5f * r, width - 1.5f * r);
        _area.Fit(m, new Rect2(x, top, width, 0.93f * m.Height - top), y);
    }

    /// <summary>A block has another size or other stops: everything finds its place anew, and the keys stay where they are.</summary>
    /// <param name="change">What changes the block.</param>
    public void Refit(Action change)
    {
        change();
        if (_m.Rem > 0) Fit(_m, _left);
        Settle(Stops);
    }

    /// <summary>If what the keys are on is gone, they go to whatever stands in its place now.</summary>
    private void Settle(List<Place> stops)
    {
        if (_stop is null) return;
        var i = stops.FindIndex(p => p.Stop == _stop);
        if (i >= 0) _place = i;
        else Mark(Math.Min(_place, stops.Count - 1));
    }

    // ---------- Keys ----------

    private readonly record struct Place(IStop Stop, float Top, float Bottom);

    private List<Place> Stops
    {
        get
        {
            var all = new List<Place>();
            foreach (var block in _blocks)
            {
                foreach (var stop in block.Stops)
                {
                    var c = (Control)stop;
                    var top = block.Position.Y + (c == block ? 0 : c.Position.Y);
                    all.Add(new Place(stop, top, top + c.Size.Y));
                }
            }
            return all;
        }
    }

    /// <summary>Puts the keys on the page.</summary>
    public void Enter()
    {
        var any = Stops.Count > 0;
        _active = any || _area.Range > 0;
        if (any) Mark(0);
    }

    /// <summary>Puts the keys on one of the page's stops.</summary>
    public void Go(IStop stop)
    {
        var i = Stops.FindIndex(p => p.Stop == stop);
        if (i < 0) return;
        _active = true;
        Mark(i);
    }

    public void Leave()
    {
        _active = false;
        Mark(-1);
    }

    private void Mark(int index)
    {
        var stops = Stops;
        if (_stop is Control old && IsInstanceValid(old)) _stop.Mark(false);
        _stop = index < 0 ? null : stops[index].Stop;
        if (_stop is null) return;
        _place = index;
        _stop.Mark(true);
        // Back at the first one everything above it is to be seen as well.
        if (index == 0) _area.At = 0;
        else _area.Reveal(stops[index].Top, stops[index].Bottom);
    }

    /// <summary>Also without Enter(): a page of text can always be turned.</summary>
    public bool Turn(string code) => code is "PageDown" or "PageUp" && _area.Range > 0 && _area.Key(code, false);

    /// <summary>Returns false for a key that leads out of the page.</summary>
    public bool Key(string code)
    {
        var stops = Stops;
        Settle(stops);
        if (_stop?.Key(code) == true) return true;
        if (stops.Count > 0 && code is "ArrowDown" or "ArrowUp")
        {
            // The key may have changed the page.
            var at = _stop is null ? -1 : _place;
            Mark((at + (code == "ArrowDown" ? 1 : -1) + stops.Count) % stops.Count);
            return true;
        }
        return _area.Key(code, stops.Count == 0);
    }
}
