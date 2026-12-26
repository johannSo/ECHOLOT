using Godot;

namespace Echolot.Game.Ui;

/// <summary>
/// A piece of the interface that draws itself. It fades in within 0.35 s and is gone at once, as in the style sheet.
/// Nothing here runs by itself: GameUi calls Tick, and a part draws again only when something in it has changed.
/// </summary>
public abstract partial class Part : Control
{
    private bool _on;
    private float _alpha;

    /// <summary>Seconds until it is fully visible.</summary>
    protected virtual float FadeIn => 0.35f;
    protected Metrics M { get; private set; }

    protected Part()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
    }

    public bool On
    {
        get => _on;
        set
        {
            if (_on == value) return;
            _on = value;
            _alpha = 0;
            if (value) SelfFade(0);
            Visible = value;
        }
    }

    private void SelfFade(float alpha)
    {
        _alpha = alpha;
        Modulate = new Color(1, 1, 1, alpha);
    }

    /// <summary>The window has a new size, or the language has changed.</summary>
    public void Fit(in Metrics m)
    {
        M = m;
        Arrange();
        QueueRedraw();
    }

    /// <summary>Sets position and fonts for M.</summary>
    protected virtual void Arrange() { }

    public virtual void Tick(float real)
    {
        if (_on && _alpha < 1) SelfFade(Mathf.Min(1, _alpha + real / FadeIn));
    }

    protected void MoveTo(float x, float y)
    {
        var p = new Vector2(Mathf.Round(x), Mathf.Round(y));
        if (Position != p) Position = p;
    }
}
