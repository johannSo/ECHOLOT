using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Ui;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>
/// Photo mode: port of src/ui/photo.ts. Time stands still, the camera circles freely around ship or person (see
/// <see cref="PhotoCamera"/>); saves a PNG in the size of the window.
/// </summary>
public sealed partial class PhotoScreen : MenuScreen
{
    private const float FlashTime = 0.32f, NewsTime = 5;

    private readonly GameCore g;
    private readonly PhotoCamera _camera;
    private readonly CanvasLayer _layer;
    private readonly PhotoBar _bar;
    private bool _held, _saving, _closing;
    private float _flash, _news;
    private string _saved = "";
    private Letters _text = null!;

    /// <param name="layer">Everything that must not be in the picture.</param>
    public PhotoScreen(GameCore game, CanvasLayer layer)
    {
        g = game;
        _layer = layer;
        _camera = new PhotoCamera(game);
        MouseDefaultCursorShape = CursorShape.Move;
        AddChild(_bar = new PhotoBar(_camera.Sliders(), () => _ = Save(), () => CloseSelf?.Invoke()));
    }

    /// <summary>Folder the pictures go to; tests set their own.</summary>
    public static string? Folder { get; set; }

    protected override void Arrange()
    {
        _text = new Letters(Style.Text, M.Font(0.92f));
        _bar.Fit(M);
    }

    // ---------- Input ----------

    public override bool TakesStick => true;
    public override void Stick(double x, double y) => _camera.Stick = (x, y);

    public override bool Key(string code)
    {
        if (_saving)
        {
            // First the picture is taken; until then this screen has to stay.
            _closing |= code is "KeyP" or "Escape";
            return true;
        }
        switch (code)
        {
            case "KeyP":
                CloseSelf?.Invoke();
                return true;
            case "KeyH":
                _bar.Visible = !_bar.Visible;
                return true;
            case "Tab" or "Shift+Tab" when _bar.Visible:
                _bar.Step(code == "Tab" ? 1 : -1);
                return true;
        }
        if (_bar.Visible && _bar.Key(code)) return true;
        if (code is "Enter" or "NumpadEnter")
        {
            _ = Save();
            return true;
        }
        return _camera.KeyDown(code);
    }

    public override void KeyUp(string code) => _camera.KeyUp(code);

    public override void LetGo()
    {
        _camera.ReleaseAll();
        _held = false;
    }

    public override bool Back()
    {
        if (_saving)
        {
            _closing = true;
            return true;
        }
        if (_bar.Visible) return false;
        _bar.Visible = true;
        return true;
    }

    public override void _GuiInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                _held = button.Pressed;
                if (_held) _bar.Unmark();
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel:
                _camera.Wheel(wheel.ButtonIndex == MouseButton.WheelDown ? 100 : -100);
                break;
            case InputEventMouseMotion motion when _held:
                _camera.Drag(motion.Relative.X, motion.Relative.Y);
                break;
            default:
                return;
        }
        AcceptEvent();
    }

    // ---------- Frame ----------

    public override void Tick(float real)
    {
        base.Tick(real);
        if (!_camera.Tick(real))
        {
            CloseSelf?.Invoke();
            return;
        }
        if (_flash <= 0 && _news <= 0) return;
        _flash = Mathf.Max(0, _flash - real / FlashTime);
        _news = Mathf.Max(0, _news - real);
        QueueRedraw();
    }

    public override void Closed()
    {
        _camera.Close();
        if (_saving) ShowAll();
    }

    public override void _Draw()
    {
        if (_flash > 0) DrawRect(new Rect2(Vector2.Zero, Size), new Color(1, 1, 1, 0.55f * _flash));
        if (_news <= 0) return;
        float line = 1.45f * 0.92f * M.Rem, y = (_bar.Visible ? _bar.Position.Y : M.Height) - 0.8f * M.Rem - line;
        Pen.Text(this, _text, M.Edge, _text.Baseline(y, line), _saved, new Color(Style.Ink, Mathf.Min(1, _news)), Halo.Subtitle);
    }

    // ---------- Saving ----------

    /// <summary>Takes the picture without the interface and in full resolution, whatever the settings say.</summary>
    private async GameTask Save()
    {
        if (_saving) return;
        _saving = true;
        Image? picture = null;
        try
        {
            _layer.Visible = false;
            g.Pipeline.FullSize = true;
            // One frame changes the size, the next one is drawn with it.
            for (var i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            // Without a display there is no picture that could be saved.
            picture = DisplayServer.GetName() == "headless" ? null : GetViewport().GetTexture()?.GetImage();
        }
        finally
        {
            ShowAll();
        }
        _flash = 1;
        if (_closing) CloseSelf?.Invoke();
        if (picture is null || picture.IsEmpty())
        {
            Tell(null);
            return;
        }
        var path = System.IO.Path.Combine(Target(), _camera.FileName(System.Convert.ToString(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), 16)));
        var size = await Assets.Run(() =>
        {
            using (picture)
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
                return picture.SavePng(path) == Error.Ok ? new System.IO.FileInfo(path).Length : 0;
            }
        });
        if (size > 0) g.Events.Emit("photo", new PhotoTaken(size));
        if (IsInstanceValid(this)) Tell(size > 0 ? path : null);
    }

    private void ShowAll()
    {
        g.Pipeline.FullSize = false;
        _layer.Visible = true;
        _saving = false;
    }

    /// <summary>The browser shows its downloads itself; here nobody would know where the picture is.</summary>
    private void Tell(string? path)
    {
        _saved = path is null ? Loc.L("Das Bild ließ sich nicht speichern", "The picture could not be saved") : Loc.L("Gespeichert: ", "Saved: ") + path;
        _news = NewsTime;
        QueueRedraw();
    }

    private static string Target()
    {
        if (Folder is { } folder) return folder;
        var pictures = OS.GetSystemDir(OS.SystemDir.Pictures);
        return pictures.Length > 0 ? System.IO.Path.Combine(pictures, "ECHOLOT") : ProjectSettings.GlobalizePath("user://pictures");
    }
}

/// <summary>Sliders and buttons at the lower edge (.pb).</summary>
public sealed partial class PhotoBar : Control
{
    private readonly record struct Item(Control Control, IStop? Stop, string Label);

    private readonly List<Item> _items = [];
    private readonly List<(string Text, float X, float Y, float Height)> _labels = [];
    private readonly IReadOnlyList<RangeRow> _rows;
    private readonly UiButton _save, _close;
    private readonly List<IStop> _stops = [];
    private Letters _label = null!, _hint = null!;
    private List<FlowLine> _hide = [];
    private Vector2 _hideAt;
    private Metrics _m;
    private int _stop = -1;

    public PhotoBar(IReadOnlyList<RangeRow> rows, Action save, Action close)
    {
        _rows = rows;
        MouseFilter = MouseFilterEnum.Stop;
        foreach (var row in rows)
        {
            var slider = new Slider(row) { ValueBeside = true };
            _items.Add(new Item(slider, slider, row.Label));
            _stops.Add(slider);
            AddChild(slider);
        }
        AddChild(_save = new UiButton(UiButton.Look.Go, Loc.L("Bild speichern", "Save picture"), save));
        AddChild(_close = new UiButton(UiButton.Look.Plain, Loc.L("Beenden", "Close"), close));
        _stops.Add(new ButtonStop(_save));
        _stops.Add(new ButtonStop(_close));
    }

    private sealed class ButtonStop(UiButton button) : IStop
    {
        public void Mark(bool on) => button.Marked = on;

        public bool Key(string code)
        {
            if (code is not ("Enter" or "NumpadEnter" or "Space")) return false;
            button.Press();
            return true;
        }
    }

    /// <summary>Everything in a row that wraps where the window ends, as in the style sheet.</summary>
    public void Fit(in Metrics m)
    {
        _m = m;
        float r = m.Rem, gap = 1.8f * r, width = m.Width - 2 * m.Edge;
        _label = new Letters(Style.Text, m.Font(0.98f));
        _hint = new Letters(Style.Text, m.Font(0.92f));
        _hide = RichText.Layout([new TextPiece("H", true), new TextPiece(Loc.L("Leiste ausblenden", "Hide bar"), false)], width, _hint);
        _save.Fit(m);
        _close.Fit(m);
        var line = new List<(float Width, float Height, Action<float, float, float> Place)>();
        foreach (var item in _items)
        {
            var slider = (Slider)item.Control;
            var label = _label.Width(item.Label);
            slider.Fit(m, 9 * r, (9 + 0.8f + 4.4f) * r, 0.88f);
            line.Add((label + 0.8f * r + slider.Size.X, slider.Size.Y, (x, y, height) =>
            {
                _labels.Add((item.Label, x, y, height));
                slider.Position = new Vector2(x + label + 0.8f * r, y + (height - slider.Size.Y) / 2).Round();
            }));
        }
        line.Add((Pen.Width(_hide), 1.45f * r, (x, y, height) => _hideAt = new Vector2(x, y + (height - Pen.LineHeight(_hint, _hide[0], 0.92f * 1.45f * _m.Rem, _m.Line)) / 2)));
        foreach (var button in (UiButton[])[_save, _close]) line.Add((button.Size.X, button.Size.Y, (x, y, height) => button.Position = new Vector2(x, y + (height - button.Size.Y) / 2).Round()));

        _labels.Clear();
        var top = r;
        for (var i = 0; i < line.Count;)
        {
            float used = 0, height = 0;
            var end = i;
            while (end < line.Count && (end == i || used + gap + line[end].Width <= width))
            {
                used += (end > i ? gap : 0) + line[end].Width;
                height = Mathf.Max(height, line[end].Height);
                end++;
            }
            var x = m.Edge;
            for (var k = i; k < end; k++)
            {
                // The empty space of the bar lies in front of the hint.
                if (k == _items.Count) x += width - used;
                line[k].Place(Mathf.Round(x), top, height);
                x += line[k].Width + gap;
            }
            top += height + (end < line.Count ? gap : 0);
            i = end;
        }
        Size = new Vector2(m.Width, Mathf.Round(top + r));
        Position = new Vector2(0, m.Height - Size.Y);
        QueueRedraw();
    }

    public void Step(int by)
    {
        var next = _stop < 0 ? by > 0 ? 0 : _stops.Count - 1 : _stop + by;
        Unmark();
        if (next < 0 || next >= _stops.Count) return;
        _stop = next;
        _stops[next].Mark(true);
    }

    public void Unmark()
    {
        if (_stop >= 0) _stops[_stop].Mark(false);
        _stop = -1;
    }

    /// <summary>A slider also listens to up and down, as in the browser.</summary>
    public bool Key(string code)
    {
        if (_stop < 0) return false;
        if (_stop < _rows.Count) code = code switch { "ArrowUp" => "ArrowRight", "ArrowDown" => "ArrowLeft", "Enter" or "NumpadEnter" => "", _ => code };
        return _stops[_stop].Key(code);
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(3 / 255f, 4 / 255f, 5 / 255f, 0.78f));
        foreach (var (text, x, y, height) in _labels) Pen.Text(this, _label, x, _label.Baseline(y, height), text, Style.Ink, Halo.None);
        Pen.Lines(this, _hint, _hide, _hideAt.X, _hideAt.Y, 0.92f * 1.45f * _m.Rem, _m.Line, Style.Dim, Halo.None);
    }
}
