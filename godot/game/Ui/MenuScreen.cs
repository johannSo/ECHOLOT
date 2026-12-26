using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>
/// Something that covers the game: menu, choice, map, logbook, photo mode, credits. The top one gets all keys, under the
/// names of the browser (KeyW, ArrowUp, Escape …).
/// </summary>
public abstract partial class MenuScreen : Control, IScreen
{
    private const float FadeIn = 0.28f;
    private float _alpha;

    protected Metrics M { get; private set; }

    protected MenuScreen()
    {
        MouseFilter = MouseFilterEnum.Stop;
        Modulate = Colors.Transparent;
    }

    public virtual bool Pauses => true;
    public virtual bool KeepHud => false;
    /// <summary>Closes this screen. Set when it is opened.</summary>
    public Action? CloseSelf { get; set; }
    /// <summary>Left and right on the gamepad go on while the button is held (slider).</summary>
    public virtual bool Repeats => false;

    /// <summary>Returns true if the key has done something here.</summary>
    public virtual bool Key(string code) => false;
    /// <summary>The same key for whoever writes: comes before <see cref="Key"/>. True = it was a letter for a line to write in.</summary>
    public virtual bool Write(InputEventKey key) => false;
    /// <summary>A key has been let go.</summary>
    public virtual void KeyUp(string code) { }
    /// <summary>Esc, or B on the gamepad. Returns true if the screen stays open.</summary>
    public virtual bool Back() => false;
    public virtual void Closed() { }
    /// <summary>The window has lost the keyboard: nothing is held any more.</summary>
    public virtual void LetGo() { }
    /// <summary>The left stick and the d-pad of the gamepad steer here instead of choosing.</summary>
    public virtual bool TakesStick => false;
    /// <summary>Their position, −1…1; only with <see cref="TakesStick"/>.</summary>
    public virtual void Stick(double x, double y) { }

    /// <summary>1 = normal, less while the whole menu fades out.</summary>
    public float Presence { get; set; } = 1;

    public virtual void Tick(float real)
    {
        _alpha = Mathf.Min(1, _alpha + real / FadeIn);
        var alpha = _alpha * Presence;
        if (Modulate.A != alpha) Modulate = new Color(1, 1, 1, alpha);
    }

    public void Fit(in Metrics m)
    {
        M = m;
        Position = Vector2.Zero;
        Size = new Vector2(m.Width, m.Height);
        Arrange();
        QueueRedraw();
    }

    protected virtual void Arrange() { }
}
