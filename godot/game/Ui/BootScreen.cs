using Echolot.Core;
using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>
/// Loading screen: port of startBoot, stage, drawBoot and fail in src/ui/menus.ts. The bob sinks as far as the game is loaded.
/// It lies above everything until the first picture of the main menu is complete, then it fades away.
/// </summary>
public sealed partial class BootScreen : Control
{
    private const float FadeOut = 1.6f;

    private readonly BootProgress _progress = new();
    private readonly Action<int> _language;
    private readonly Action _again;
    private readonly BobShape _bob = new();
    private SegmentRow _row;
    private Metrics _m;
    private Letters _number = null!, _text = null!, _head = null!;
    private float _lotX, _alpha = 1;
    private bool _onRow;
    private string? _failure;
    private UiButton? _button;

    /// <param name="language">The player has chosen a language: 0 = German, 1 = English.</param>
    /// <param name="again">Starts afresh after a failure.</param>
    public BootScreen(Action<int> language, Action again)
    {
        _language = language;
        _again = again;
        MouseFilter = MouseFilterEnum.Stop;
        AddChild(_bob);
        AddChild(_row = Row());
    }

    /// <summary>Everything is loaded, the main menu lies below: still visible, but no longer in the way.</summary>
    public bool Gone { get; private set; }
    /// <summary>Completely faded away.</summary>
    public bool Over => _alpha <= 0;
    public BootProgress Progress => _progress;
    public bool Failed => _failure is not null;
    public bool OnLanguage => _onRow;

    private SegmentRow Row() => new(["Deutsch", "English"], Loc.En ? 1 : 0, _language);

    public void Fit(in Metrics m)
    {
        _m = m;
        Size = new Vector2(m.Width, m.Height);
        _number = new Letters(Style.Mono, m.Font(1.3f));
        _text = new Letters(Style.Text, m.Font(1));
        _head = new Letters(Style.Big, m.Font(2.7f));
        _lotX = Shell.Lot(m).X;
        _bob.Fit(m.Rem);
        FitRow();
        PlaceButton();
        Move();
    }

    private void FitRow()
    {
        _row.Fit(_m, 11.1f * _m.Rem);
        _row.Position = new Vector2(_lotX - 1.6f * _m.Rem - _row.Size.X, _m.Height - 0.8f * _m.Edge - _row.Size.Y).Round();
    }

    /// <summary>The language has changed.</summary>
    public void Relabel()
    {
        _row.QueueFree();
        AddChild(_row = Row());
        FitRow();
        if (_onRow) _row.Mark(true);
        if (_button is not null)
        {
            _button.QueueFree();
            AddButton();
        }
        QueueRedraw();
    }

    private void Move()
    {
        _bob.Visible = !Failed;
        _bob.Position = new Vector2(_lotX + 0.5f * _m.Line, Mathf.Round(Depth));
        QueueRedraw();
    }

    private float Depth => _m.Height * (float)(0.06 + 0.8 * _progress.Shown);

    public void Tick(float real, bool menu, double loaded)
    {
        if (Failed) return;
        if (Gone)
        {
            _alpha = Mathf.Max(0, _alpha - real / FadeOut);
            Modulate = new Color(1, 1, 1, _alpha);
            return;
        }
        _progress.Tick(real, menu, loaded);
        Move();
        if (!_progress.Done) return;
        Gone = true;
        MouseFilter = MouseFilterEnum.Ignore;
        _row.ProcessMode = ProcessModeEnum.Disabled;
    }

    public void Key(string code)
    {
        if (Failed)
        {
            if (code is "Enter" or "NumpadEnter" or "Space") _button!.Press();
            return;
        }
        if (code.StartsWith("Arrow", StringComparison.Ordinal) && !_onRow)
        {
            _onRow = true;
            _row.Mark(true);
        }
        else if (_onRow)
        {
            _row.Key(code);
        }
    }

    // ---------- Failure ----------

    public void Fail(string message)
    {
        if (Failed) return;
        _failure = message;
        Gone = false;
        _alpha = 1;
        Modulate = Colors.White;
        MouseFilter = MouseFilterEnum.Stop;
        AddButton();
        Move();
    }

    private void AddButton()
    {
        AddChild(_button = new UiButton(UiButton.Look.Go, Loc.L("Neu laden", "Reload"), _again) { Marked = true });
        PlaceButton();
    }

    // The original names browsers and their settings here.
    private static string Needs => Loc.L("ECHOLOT braucht eine Grafikkarte mit Vulkan, Direct3D 12 oder Metal und einen aktuellen Treiber.", "ECHOLOT needs a graphics card with Vulkan, Direct3D 12 or Metal and an up-to-date driver.");

    private (List<FlowLine> Title, List<FlowLine> Message, List<FlowLine> Needs) Texts()
    {
        var width = 32 * _m.Rem;
        return (RichText.Layout(Loc.L("Der Start hat nicht geklappt", "The game failed to start"), width, _head, rich: false), RichText.Layout(_failure!, width, _text, rich: false), RichText.Layout(Needs, width, _text, rich: false));
    }

    private void PlaceButton()
    {
        if (_button is null) return;
        var r = _m.Rem;
        var (title, message, needs) = Texts();
        _button.Fit(_m);
        _button.Position = new Vector2(_lotX + 2.6f * r, 0.4f * _m.Height + (title.Count * 2.7f * 1.1f + 2 + (message.Count + needs.Count) * 1.45f + 1.4f) * r).Round();
    }

    // ---------- Picture ----------

    public override void _Draw()
    {
        float r = _m.Rem, line = _m.Line;
        DrawRect(new Rect2(Vector2.Zero, Size), Colors.Black);
        DrawRect(new Rect2(_lotX, 0, line, Failed ? _m.Height : Depth), Style.Dim);
        if (Failed)
        {
            var (title, message, needs) = Texts();
            var x = _lotX + 2.6f * r;
            var y = Pen.Lines(this, _head, title, x, 0.4f * _m.Height, 2.7f * 1.1f * r, line, Style.Ink, Halo.None);
            y = Pen.Lines(this, _text, message, x, y + r, 1.45f * r, line, Style.Ink, Halo.None);
            Pen.Lines(this, _text, needs, x, y + r, 1.45f * r, line, Style.Dim, Halo.None);
            return;
        }
        var top = Depth - 24;
        Pen.Number(this, _number, _lotX + 1.8f * r, _number.Baseline(top, 1.3f * r), _progress.Percent, Style.Ink, Halo.None);
        Pen.Text(this, _text, _lotX + 1.8f * r, _text.Baseline(top + 1.3f * r, 1.45f * r), _progress.What, Style.Dim, Halo.None);
    }
}
