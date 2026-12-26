using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>
/// The whole page "Fly together" below its title (.crewp in src/crew/ui/crew.css): name, way, opening a ship, going aboard one, and
/// whatever there is to say about it. What happens is decided by <see cref="Boarding"/>.
/// </summary>
public sealed partial class BoardingBlock : Block
{
    private readonly Boarding _b;
    private readonly TextField _name, _code, _address;
    private readonly SegmentRow _way;
    private readonly UiButton _open, _join, _home;
    private readonly List<(Letters Font, List<FlowLine> Lines, float X, float Y, float Height, Color Color)> _texts = [];
    private float _bar, _barHeight, _hair;

    public BoardingBlock(Boarding boarding, Func<bool> onPad)
    {
        _b = boarding;
        _name = new TextField(_b.Name) { OnPad = onPad };
        _code = new TextField(_b.Code, code: true) { OnPad = onPad, Placeholder = "AB3CD" };
        _address = new TextField(_b.Address) { OnPad = onPad, Placeholder = Loc.L("zum Beispiel 192.168.0.12", "for example 192.168.0.12") };
        _way = new SegmentRow([Loc.L("Über das Internet", "Over the internet"), Loc.L("Zu Hause", "At home")], _b.AtHome ? 1 : 0, i => _b.GoHome(i == 1));
        _open = new UiButton(UiButton.Look.Plain, Loc.L("Schiff bereitstellen", "Open a ship"), _b.Open);
        _join = new UiButton(UiButton.Look.Plain, Loc.L("An Bord gehen", "Go aboard"), _b.Join);
        _home = new UiButton(UiButton.Look.Go, Loc.L("Zu Hause spielen", "Play at home"), () =>
        {
            _way.Show(1);
            _b.GoHome(true);
        });
        _openStop = new ButtonRow([_open]);
        _joinStop = new ButtonRow([_join]);
        _homeStop = new ButtonRow([_home]);
        _name.Done = () => Next?.Invoke(_b.CanJoin ? _joinStop : _openStop);
        _code.Done = _b.Join;
        _address.Done = () => Next?.Invoke(_code);
        foreach (var c in (Control[])[_name, _way, _openStop, _address, _code, _joinStop, _homeStop]) AddChild(c);
    }

    private readonly ButtonRow _openStop, _joinStop, _homeStop;

    /// <summary>Puts the keys on another line; set by whoever owns the page.</summary>
    public Action<IStop>? Next { get; set; }

    public IStop Of(TextInput field) => field == _b.Name ? _name : field == _b.Code ? _code : _address;

    /// <summary>What to do first: the name, otherwise the matching button.</summary>
    public IStop First => _b.Name.Text.Length == 0 ? _name : _b.CanJoin ? _joinStop : _openStop;

    public override IReadOnlyList<IStop> Stops
    {
        get
        {
            var all = new List<IStop> { _name, _way, _openStop };
            if (_b.AtHome) all.Add(_address);
            all.Add(_code);
            all.Add(_joinStop);
            if (_b.OffersHome) all.Add(_homeStop);
            return all;
        }
    }

    protected override float Arrange(float width)
    {
        var r = M.Rem;
        _texts.Clear();
        var plain = new Letters(Style.Text, M.Font(1));
        var label = new Letters(Style.Text, M.Font(1.02f));
        var head = new Letters(Style.Medium, M.Font(1.12f));
        var say = new Letters(Style.Text, M.Font(1.12f));
        var small = new Letters(Style.Text, M.Font(0.95f));
        float column = Mathf.Min(10.5f * r, 0.32f * width), field = Mathf.Min(20 * r, width - column);
        float y = 0;

        float Write(Letters font, string text, float x, float top, float wide, float lineHeight, Color color)
        {
            var lines = RichText.Layout(text, wide, font, rich: false);
            _texts.Add((font, lines, x, top, lineHeight, color));
            return top + lines.Count * lineHeight;
        }

        _name.Fit(M, field);
        _name.Position = new Vector2(column, y);
        Write(label, Loc.L("Dein Name", "Your name"), 0, y + (_name.Size.Y - 1.48f * r) / 2, column, 1.48f * r, Style.Ink);
        y += _name.Size.Y + 0.7f * r;
        _way.Fit(M, field);
        _way.Position = new Vector2(column, y);
        Write(label, Loc.L("Verbindung", "Connection"), 0, y + (_way.Size.Y - 1.48f * r) / 2, column, 1.48f * r, Style.Ink);
        y += _way.Size.Y + 1.5f * r;

        // Two columns, or one below the other in a small window.
        var two = M.Width > 1080;
        float gap = 2.6f * r, half = two ? (width - gap) / 2 : width;
        var left = Write(head, Loc.L("Ein neues Schiff", "A new ship"), 0, y, half, 1.46f * r, Style.Ink) + 0.7f * r;
        left = Write(plain, Loc.L("Du stellst das Schiff bereit, die anderen kommen mit einem Code zu dir.", "You open the ship, the others join you with a code."), 0, left, half, 1.45f * r, Style.Dim) + r;
        _openStop.Fit(M, half);
        _openStop.Position = new Vector2(0, left).Round();
        left += _openStop.Size.Y;

        float x = two ? half + gap : 0, right = two ? y : left + 1.4f * r;
        right = Write(head, Loc.L("Zu Freunden an Bord", "Join your friends"), x, right, half, 1.46f * r, Style.Ink) + 0.7f * r;
        right = Write(plain, _b.AtHome ? Loc.L("Adresse und Code sagt euch, wer das Schiff bereitgestellt hat.", "Whoever opened the ship can tell you the address and the code.")
            : Loc.L("Den Code sagt euch, wer das Schiff bereitgestellt hat.", "Whoever opened the ship can tell you the code."), x, right, half, 1.45f * r, Style.Dim) + 0.8f * r;
        _address.Visible = _b.AtHome;
        if (_b.AtHome)
        {
            _address.Fit(M, Mathf.Min(half, 20 * r));
            _address.Position = new Vector2(x, right).Round();
            right += _address.Size.Y + 0.6f * r;
        }
        _code.Fit(M, 8.2f * r);
        _code.Position = new Vector2(x, right).Round();
        _joinStop.Fit(M, half - 9 * r);
        _joinStop.Position = new Vector2(x + 9 * r, right + (_code.Size.Y - _joinStop.Size.Y) / 2).Round();
        right += _code.Size.Y;
        y = Mathf.Max(left, right) + 1.7f * r;

        // What there is to say. It keeps its room, so that nothing below jumps.
        var top = y;
        var at = _b.Warns ? 0.925f * r : 0;
        if (!string.IsNullOrEmpty(_b.Notice.Say)) y = Write(say, _b.Notice.Say, at, y, width - at, 1.12f * 1.4f * r, Style.Ink);
        (_bar, _barHeight) = (top, _b.Warns ? y - top : 0);
        if (!string.IsNullOrEmpty(_b.Notice.More)) y = Write(plain, _b.Notice.More, at, y + 0.35f * r, Mathf.Min(38 * r, width - at), 1.45f * r, Style.Dim);
        _homeStop.Visible = _b.OffersHome;
        if (_b.OffersHome)
        {
            _homeStop.Fit(M, width - at);
            _homeStop.Position = new Vector2(at, y + 0.9f * r).Round();
            y += 0.9f * r + _homeStop.Size.Y;
        }
        y = Mathf.Max(y, top + 5.6f * r) + r;
        _hair = y;
        y = Write(small, _b.WayText, 0, y + r, width, 0.95f * 1.45f * r, Style.Dim);

        _open.Disabled = !_b.CanOpen;
        _join.Disabled = !_b.CanJoin;
        _join.Bright = Echolot.Core.Crew.Net.Nets.IsCode(_b.Code.Text);
        _open.Bright = !_join.Bright;
        return y;
    }

    public override void _Draw()
    {
        foreach (var (font, lines, x, y, height, color) in _texts) Pen.Lines(this, font, lines, x, y, height, M.Line, color, Halo.None);
        if (_barHeight > 0) DrawRect(new Rect2(0, _bar, Mathf.Max(1, Mathf.Round(0.125f * M.Rem)), _barHeight), Style.Sig);
        DrawRect(new Rect2(0, _hair, Size.X, M.Line), Style.Hair);
    }
}
