using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>
/// Port of LobbyScreen in src/crew/ui/lobby.ts: on the left the ship and who is there, on the right the cards and the journey
/// (docs/CREW.md 2.5 to 2.7). Everything it says and does is in <see cref="LobbyModel"/>.
/// </summary>
public sealed partial class LobbyScreen : MenuScreen
{
    private const float RefreshEvery = 0.12f, FadeOut = 0.9f;
    private readonly LobbyModel _model;
    private readonly GameUi _ui;
    private readonly LobbyBack _back = new();
    private readonly ScrollArea _scroll = new(fade: true), _help = new(fade: true);
    private readonly SeatPart[] _seats = new SeatPart[CrewTables.Max];
    private readonly CardButton[] _cards;
    private readonly List<TripButton> _trips = [];
    private readonly CopyButton _copyCode, _copyAddress;
    private readonly UiButton _more, _yes, _no, _ready, _go, _leave, _again, _home;
    private readonly ToggleButton _room, _lock;
    private readonly TextLayer _texts = new(), _rightTexts = new(), _leftTexts = new();
    private IPress? _on;
    private int _version = -1, _columns = 2;
    private float _wait, _gone;
    private bool _all;

    public LobbyScreen(GameUi ui, LobbyModel model)
    {
        (_ui, _model) = (ui, model);
        _ = ui.State.Fade(0, 0.5);
        AddChild(_back);
        AddChild(_scroll);
        AddChild(_help);
        AddChild(_texts);
        _scroll.Body.AddChild(_rightTexts);
        _help.Body.AddChild(_leftTexts);
        for (var i = 0; i < _seats.Length; i++)
        {
            var slot = i;
            AddChild(_seats[i] = new SeatPart(() => _model.Kick(slot)));
        }
        _cards = [.. CrewTables.Everybody.Select(who => new CardButton(who, () => Do(() => _model.Pick(who))))];
        foreach (var card in _cards) _scroll.Body.AddChild(card);
        if (model.Trips.Count > 1)
        {
            foreach (var trip in model.Trips)
            {
                var button = new TripButton(trip, () => Do(() => _model.Choose(trip.Id)));
                _trips.Add(button);
                _scroll.Body.AddChild(button);
            }
        }
        _copyCode = new CopyButton(CrewTexts.CopyCode, () => _model.Code) { Changed = Arrange };
        _copyAddress = new CopyButton(CrewTexts.CopyAddress, () => _model.Addresses.Count > 0 ? _model.Addresses[0].Address : "") { Changed = Arrange };
        AddChild(_copyCode);
        _help.Body.AddChild(_copyAddress);
        _help.Body.AddChild(_more = new UiButton(UiButton.Look.Link, Loc.L("Weitere Adressen", "More addresses"), () =>
        {
            _all = !_all;
            Arrange();
        }));
        _room = new ToggleButton(CrewTexts.SameRoom, on => Do(() => _model.Room(on)));
        _lock = new ToggleButton(CrewTexts.Lock, on => Do(() => _model.Lock(on)));
        _yes = new UiButton(UiButton.Look.Small, Loc.L("Ja", "Yes"), () => Do(() => _model.Room(true)));
        _no = new UiButton(UiButton.Look.Small, Loc.L("Nein", "No"), () => Do(() => _model.Room(false)));
        foreach (var c in (Control[])[_room, _lock, _yes, _no]) _scroll.Body.AddChild(c);
        _ready = new UiButton(UiButton.Look.Plain, Loc.L("Bereit", "Ready"), () => Do(_model.ToggleReady));
        _go = new UiButton(UiButton.Look.Plain, " ", _model.CastOff);
        _leave = new UiButton(UiButton.Look.Plain, CrewTexts.Leave, _model.Quit);
        _again = new UiButton(UiButton.Look.Plain, LobbyModel.TryAgain, _model.Again);
        _home = new UiButton(UiButton.Look.Plain, LobbyModel.ToMenu, _model.Quit);
        foreach (var c in (Control[])[_ready, _go, _leave, _again, _home]) AddChild(c);
        _model.Refresh();
        TakeOver();
        if (!Stopped) On(_cards[0]);
    }

    /// <summary>The others fly on, and the menu picture behind it must live.</summary>
    public override bool Pauses => false;
    public LobbyModel Model => _model;
    /// <summary>What the keys are on (tests).</summary>
    internal string Current => _on switch { UiButton b => b.Label, CardButton c => $"card {Array.IndexOf(_cards, c)}", null => "", _ => _on.GetType().Name };
    private bool Stopped => _model.Over is not null;

    /// <summary>What the player has just done is to be seen at once.</summary>
    private void Do(Action what)
    {
        what();
        _wait = 0;
    }

    public override void Tick(float real)
    {
        if (_model.Begun)
        {
            // The journey has begun: this page fades away over it.
            MouseFilter = MouseFilterEnum.Ignore;
            _gone += real;
            Presence = Mathf.Max(0, 1 - _gone / FadeOut);
            base.Tick(real);
            if (_gone >= FadeOut) _ui.PopAll();
            return;
        }
        base.Tick(real);
        _back.Tick(real);
        if ((_wait -= real) > 0) return;
        _wait = RefreshEvery;
        _model.Refresh();
        if (_model.Version == _version || _model.Begun) return;
        TakeOver();
        if (M.Rem > 0) Arrange();
    }

    /// <summary>Takes over everything the model says.</summary>
    private void TakeOver()
    {
        _version = _model.Version;
        for (var i = 0; i < _seats.Length; i++)
        {
            _seats[i].Show(_model.Seats[i]);
            _seats[i].Visible = !Stopped;
            _back.On[i] = _model.Seats[i].On;
        }
        for (var i = 0; i < _cards.Length; i++) _cards[i].Show(_model.Cards[i]);
        foreach (var trip in _trips) (trip.Checked, trip.Visible) = (trip.Id == _model.Trip, _model.Lead);
        (_room.On, _lock.On) = (_model.SameRoom, _model.Locked);
        _room.Visible = _lock.Visible = _model.Lead;
        _yes.Visible = _no.Visible = _model.AsksRoom;
        Show(_ready, _model.Ready);
        Show(_go, _model.Go);
        _leave.Visible = !Stopped;
        _again.Visible = _home.Visible = _model.Stopped is not null;
        _scroll.Visible = _help.Visible = !Stopped;
        _copyAddress.Visible = _model.Addresses.Count > 0;
        _more.Visible = _model.Addresses.Count > 1;
        var stops = Stops();
        var lost = _on is null || !stops.Contains(_on) || _on.Disabled;
        if (Stopped)
        {
            if (lost) On(stops.Count > 0 ? stops[0] : null);
            return;
        }
        switch (_model.Guide(lost, _on is CardButton))
        {
            case LobbyStep.FreeCard: On(_cards.FirstOrDefault(c => !c.Disabled)); break;
            case LobbyStep.Ready: On(_ready); break;
            default:
                // The keys are never on something that is gone.
                if (_on is not null && !stops.Contains(_on)) On(null);
                break;
        }
    }

    private void Show(UiButton button, in LobbyButton look)
    {
        button.Visible = look.Shown && !Stopped;
        button.Disabled = look.Disabled;
        button.Rename(look.Label);
        button.Bright = look.Bright;
    }

    // ---------- Keys ----------

    private List<IPress> Stops()
    {
        if (Stopped) return _model.Stopped is null ? [] : [_again, _home];
        List<IPress> all = [_copyCode, .. _seats.Select(s => s.Remove), _copyAddress, _more, .. _cards, .. _trips, _room, _lock, _yes, _no, _ready, _go, _leave];
        // Visible here means "belongs to the page now"; whether the page itself can be seen does not matter.
        all.RemoveAll(p => !((Control)p).Visible);
        return all;
    }

    private void On(IPress? next)
    {
        if (_on is not null && GodotObject.IsInstanceValid((Control)_on)) _on.Marked = false;
        _on = next;
        if (next is null) return;
        next.Marked = true;
        var c = (Control)next;
        if (c.GetParent() == _scroll.Body) _scroll.Reveal(c.Position.Y, c.Position.Y + c.Size.Y);
        else if (c.GetParent() == _help.Body) _help.Reveal(c.Position.Y, c.Position.Y + c.Size.Y);
    }

    public override bool Back()
    {
        On(Stopped ? _home : _leave);
        return true;
    }

    public override bool Key(string code)
    {
        if (_model.Begun) return true;
        switch (code)
        {
            case "Enter" or "NumpadEnter" or "Space":
                _on?.Press();
                return true;
            case "ArrowUp" or "ArrowDown" or "ArrowLeft" or "ArrowRight":
                var by = code is "ArrowDown" or "ArrowRight" ? 1 : -1;
                if (_on is CardButton card && code is "ArrowUp" or "ArrowDown")
                {
                    var next = Array.IndexOf(_cards, (CardButton)_on!) + by * _columns;
                    if (next >= 0 && next < _cards.Length && !_cards[next].Disabled)
                    {
                        On(_cards[next]);
                        return true;
                    }
                }
                Step(by);
                return true;
            default:
                return _scroll.Visible && _scroll.Key(code, false);
        }
    }

    private void Step(int by)
    {
        var stops = Stops();
        if (stops.Count == 0) return;
        var i = _on is null ? -1 : stops.IndexOf(_on);
        if (i < 0) i = by > 0 ? -1 : 0;
        for (var n = 0; n < stops.Count; n++)
        {
            i = (i + by + stops.Count) % stops.Count;
            if (stops[i].Disabled) continue;
            On(stops[i]);
            return;
        }
    }

    // ---------- Layout ----------

    protected override void Arrange()
    {
        float r = M.Rem, lot = Shell.Lot(M).X;
        var low = M.Height <= 620;
        float top = (low ? 0.06f : 0.09f) * M.Height, bottom = (low ? 0.96f : 0.95f) * M.Height;
        _back.Fit(M, lot);
        _texts.Fit(M);
        ArrangeLeft(lot, top, bottom);
        float x = lot + 2.6f * r, width = Mathf.Min(52 * r, M.Width - 2.4f * r - x);
        if (Stopped) ArrangeOver(x, Mathf.Min(38 * r, width));
        else ArrangeRight(x, width, top, bottom);
        _texts.QueueRedraw();
    }

    private void ArrangeLeft(float lot, float top, float bottom)
    {
        float r = M.Rem, right = lot - 1.6f * r, width = right - M.Edge;
        var low = M.Height <= 620;
        var size = M.Width <= 900 ? 2.1f : M.Width <= 1080 ? 2.6f : 3.3f;
        var y = _texts.Add(Style.Big, size, 1, LobbyModel.Title, M.Edge, top, width, Style.Ink, 1) + r;

        // Ship, code and the button beside it; the button below if there is no room.
        var code = new Letters(Style.Mono, M.Font(M.Width <= 900 ? 1.6f : 2.1f));
        var word = new Letters(Style.Text, M.Font(1));
        _copyCode.Fit(M);
        float high = Mathf.Max(code.Size, _copyCode.Size.Y), gap = 0.9f * r, spacing = 0.1f * code.Size;
        var codeWidth = _model.Code.Sum(c => code.Width(c.ToString()) + spacing) - spacing;
        var whole = word.Width(CrewTexts.Ship) + gap + codeWidth;
        var beside = whole + gap + _copyCode.Size.X <= width;
        _copyCode.Position = new Vector2(right - _copyCode.Size.X, beside ? y + (high - _copyCode.Size.Y) / 2 : y + high + 0.5f * r).Round();
        var end = beside ? _copyCode.Position.X - gap : right;
        _texts.Add(word, CrewTexts.Ship, end - whole, y, high, Style.Dim);
        _texts.Add(code, _model.Code, end - codeWidth, y, high, Style.Ink, spacing);
        y += high + (beside ? 0 : 0.5f * r + _copyCode.Size.Y) + (low ? 1.2f : 2) * r;
        if (Stopped) return;

        foreach (var seat in _seats)
        {
            seat.Fit(M, lot - M.Edge);
            seat.Position = new Vector2(M.Edge, Mathf.Round(y));
            y += seat.Size.Y;
        }
        y += (low ? 1 : 1.7f) * r;

        // How the others get here.
        var area = Mathf.Min(30 * r, width);
        var small = 0.92f;
        float h = 0, full = area;
        _leftTexts.Fit(M);
        if (_model.Addresses.Count > 0)
        {
            var first = _model.Addresses[0];
            h = _leftTexts.Add(Style.Text, small, 1.42f, Loc.L("Adresse für die anderen", "Address for the others"), 0, h, full, Style.Dim, 1);
            h = _leftTexts.Add(Style.Text, 1.06f, 1.4f, first.Address, 0, h, full, Style.Ink, 1) + 0.5f * r;
            _copyAddress.Fit(M);
            _copyAddress.Position = new Vector2(full - _copyAddress.Size.X, h).Round();
            _more.Fit(M);
            _more.Position = new Vector2(_copyAddress.Position.X - 1.1f * r - _more.Size.X, h + (_copyAddress.Size.Y - _more.Size.Y) / 2).Round();
            h += _copyAddress.Size.Y;
            if (_all) foreach (var (name, address) in _model.Addresses.Skip(1)) h = _leftTexts.Add(Style.Text, 0.88f, 1.4f, name.Length > 0 ? $"{name}   {address}" : address, 0, h + 0.35f * r, full, Style.Dim, 1);
        }
        foreach (var help in _model.Help) h = _leftTexts.Add(Style.Text, small, 1.42f, help, 0, h + 0.55f * r, full, Style.Dim, 1);
        _leftTexts.Size = new Vector2(full, h);
        _help.Fit(M, new Rect2(right - full - 0.8f * r, y, full + 0.8f * r, Mathf.Max(0, bottom - y)), h);
    }

    private void ArrangeRight(float x, float width, float top, float bottom)
    {
        var r = M.Rem;
        // The bar below: message on the left, buttons on the right.
        var stacked = M.Width <= 900;
        var buttons = new List<UiButton> { _ready, _go, _leave };
        buttons.RemoveAll(b => !b.Visible);
        float bar = 0, barHeight = 0;
        foreach (var b in buttons)
        {
            b.Fit(M);
            bar += b.Size.X + (bar > 0 ? 0.8f * r : 0);
            barHeight = Mathf.Max(barHeight, b.Size.Y);
        }
        var room = stacked ? width : width - bar - 1.4f * r;
        List<(string Text, float Size, float Line, Color Color)> say = [(_model.Notice.Say, 1.12f, 1.4f, Style.Ink), (_model.Notice.More ?? "", 1, 1.45f, Style.Dim), (_model.MikaNote, 1, 1.45f, Style.Dim)];
        say.RemoveAll(s => string.IsNullOrEmpty(s.Text));
        var height = say.Sum(s => _texts.Measure(Style.Text, s.Size, s.Line, s.Text, room));
        var message = Mathf.Max(3.2f * r, height);
        var foot = stacked ? message + r + barHeight : Mathf.Max(message, barHeight);
        var line = Mathf.Round(bottom - foot - 0.9f * r);
        _texts.Rule(x, line, width);
        var y = line + 0.9f * r + (stacked ? 0 : (foot - height) / 2);
        foreach (var s in say) y = _texts.Add(Style.Text, s.Size, s.Line, s.Text, x, y, room, s.Color);
        var at = stacked ? x : x + width - bar;
        foreach (var b in buttons)
        {
            b.Position = new Vector2(at, stacked ? bottom - barHeight : line + 0.9f * r + (foot - b.Size.Y) / 2).Round();
            at += b.Size.X + 0.8f * r;
        }

        // Everything above it can be scrolled. 0.3 rem on the left and above for the frame around what the keys are on.
        float pad = 0.4f * r, inner = width - pad;
        _rightTexts.Fit(M);
        y = _rightTexts.Add(Style.Medium, 1.12f, 1.3f, LobbyModel.WhoAreYou, pad, pad, inner, Style.Ink) + 0.7f * r;
        _columns = stacked ? 1 : 2;
        var gap = 0.8f * r;
        var card = (inner - (_columns - 1) * gap) / _columns;
        for (var i = 0; i < _cards.Length; i += _columns)
        {
            var row = _cards.AsSpan(i, Math.Min(_columns, _cards.Length - i));
            var tall = 0f;
            foreach (var c in row) tall = Mathf.Max(tall, c.Fit(M, Mathf.Round(card)));
            for (var k = 0; k < row.Length; k++)
            {
                row[k].Stretch(tall);
                row[k].Position = new Vector2(pad + k * (card + gap), y).Round();
            }
            y += tall + (i + _columns < _cards.Length ? gap : 0);
        }
        if (_model.Lead)
        {
            if (_trips.Count > 0)
            {
                y = _rightTexts.Add(Style.Medium, 1.12f, 1.3f, LobbyModel.WhichJourney, pad, y + 1.3f * r, inner, Style.Ink) + 0.2f * r;
                foreach (var trip in _trips)
                {
                    trip.Fit(M, inner);
                    trip.Position = new Vector2(pad, y).Round();
                    y += trip.Size.Y;
                }
            }
            y += 1.3f * r;
            _room.Fit(M);
            _lock.Fit(M);
            _room.Position = new Vector2(pad, y).Round();
            var next = _room.Size.X + 2.2f * r;
            if (next + _lock.Size.X > inner)
            {
                y += _room.Size.Y + 0.5f * r;
                next = 0;
            }
            _lock.Position = new Vector2(pad + next, y).Round();
            y += _lock.Size.Y;
            if (_model.AsksRoom)
            {
                y += 0.5f * r;
                _yes.Fit(M);
                _no.Fit(M);
                var words = new Letters(Style.Text, M.Font(1));
                _rightTexts.Bar(pad, y, _yes.Size.Y);
                _rightTexts.Add(words, LobbyModel.AskRoomText, pad + 0.925f * r, y, _yes.Size.Y, Style.Ink);
                _yes.Position = new Vector2(pad + 0.925f * r + words.Width(LobbyModel.AskRoomText) + 0.7f * r, y).Round();
                _no.Position = new Vector2(_yes.Position.X + _yes.Size.X + 0.7f * r, y).Round();
                y += _yes.Size.Y;
            }
        }
        y = _rightTexts.Add(Style.Text, 0.92f, 1.45f, LobbyModel.Small, pad, y + 1.4f * r, inner, Style.Dim);
        if (_model.Forgets.Length > 0) y = _rightTexts.Add(Style.Text, 0.92f, 1.45f, _model.Forgets, pad, y + 0.5f * r, inner, Style.Ink);
        _rightTexts.Size = new Vector2(width, y);
        _scroll.Fit(M, new Rect2(x - pad, top - pad, width + pad + 0.8f * r, line - top + pad), y + 0.4f * r);
    }

    /// <summary>One is not aboard: why, and what can be done.</summary>
    private void ArrangeOver(float x, float width)
    {
        var r = M.Rem;
        var over = _model.Over!.Value;
        var warns = _model.Stopped is not null;
        float y = 0.3f * M.Height, at = warns ? 0.925f * r : 0;
        var end = _texts.Add(Style.Text, 1.36f, 1.4f, over.Say, x + at, y, width - at, Style.Ink);
        if (warns) _texts.Bar(x, y, end - y);
        if (!string.IsNullOrEmpty(over.More)) end = _texts.Add(Style.Text, 1, 1.45f, over.More, x + at, end + 0.35f * r, width - at, Style.Dim);
        if (!warns) return;
        _again.Fit(M);
        _home.Fit(M);
        _again.Position = new Vector2(x, end + 1.4f * r).Round();
        var beside = _again.Size.X + 0.8f * r + _home.Size.X <= width;
        _home.Position = (beside ? new Vector2(_again.Position.X + _again.Size.X + 0.8f * r, _again.Position.Y) : new Vector2(x, _again.Position.Y + _again.Size.Y + 0.8f * r)).Round();
    }
}

/// <summary>Texts, lines and bars at their places; a page fills it anew whenever it is arranged.</summary>
internal sealed partial class TextLayer : Control
{
    private readonly record struct Piece(Letters Font, List<FlowLine>? Lines, string Text, float X, float Y, float Height, float Width, Color Color, float Align, float Spacing);

    private readonly List<Piece> _all = [];
    private readonly List<(Rect2 Where, Color Color)> _bars = [];
    private Metrics _m;

    public TextLayer() => MouseFilter = MouseFilterEnum.Ignore;

    /// <summary>Begins anew.</summary>
    public void Fit(in Metrics m)
    {
        _m = m;
        _all.Clear();
        _bars.Clear();
        QueueRedraw();
    }

    /// <summary>A paragraph. Returns where it ends.</summary>
    public float Add(Font font, float size, float lineHeight, string text, float x, float y, float width, Color color, float align = 0)
    {
        var letters = new Letters(font, _m.Font(size));
        var lines = RichText.Layout(text, width, letters, rich: false);
        var height = size * lineHeight * _m.Rem;
        _all.Add(new Piece(letters, lines, "", x, y, height, width, color, align, 0));
        return y + lines.Count * height;
    }

    /// <summary>One line in a box of this height.</summary>
    public void Add(Letters font, string text, float x, float y, float height, Color color, float spacing = 0) => _all.Add(new Piece(font, null, text, x, y, height, 0, color, 0, spacing));

    public float Measure(Font font, float size, float lineHeight, string text, float width) =>
        RichText.Layout(text, width, new Letters(font, _m.Font(size)), rich: false).Count * size * lineHeight * _m.Rem;

    /// <summary>The orange bar beside something important.</summary>
    public void Bar(float x, float y, float height) => _bars.Add((new Rect2(Mathf.Round(x), Mathf.Round(y), Mathf.Max(1, Mathf.Round(0.125f * _m.Rem)), Mathf.Round(height)), Style.Sig));

    public void Rule(float x, float y, float width) => _bars.Add((new Rect2(Mathf.Round(x), Mathf.Round(y), Mathf.Round(width), _m.Line), Style.Hair));

    public override void _Draw()
    {
        foreach (var (where, color) in _bars) DrawRect(where, color);
        foreach (var p in _all)
        {
            if (p.Lines is { } lines)
            {
                Pen.Lines(this, p.Font, lines, p.X + p.Align * p.Width, p.Y, p.Height, _m.Line, p.Color, Halo.None, p.Align);
                continue;
            }
            var baseline = p.Font.Baseline(p.Y, p.Height);
            if (p.Spacing == 0)
            {
                Pen.Text(this, p.Font, Mathf.Round(p.X), baseline, p.Text, p.Color, Halo.None);
                continue;
            }
            var x = p.X;
            foreach (var c in p.Text)
            {
                var letter = c.ToString();
                Pen.Text(this, p.Font, Mathf.Round(x), baseline, letter, p.Color, Halo.None);
                x += p.Font.Width(letter) + p.Spacing;
            }
        }
    }
}

/// <summary>Picture of the cockpit behind the lobby: dark towards the right, and warmer with everybody who is there (.pic, .glow, .shd, .lot).</summary>
internal sealed partial class LobbyBack : Control
{
    private const float GlowTime = 1.6f;
    private static readonly Vector2[] Where = [new(0.27f, 0.44f), new(0.08f, 0.24f), new(0.46f, 0.18f), new(0.12f, 0.82f)];
    private static Texture2D? _picture;
    private readonly GlowLayer _glow = new();
    private readonly Veil _veil = new();

    public LobbyBack()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        AddChild(_glow);
        AddChild(_veil);
    }

    /// <summary>Who is there, by seat.</summary>
    public bool[] On { get; } = new bool[CrewTables.Max];

    public void Fit(in Metrics m, float lot)
    {
        Size = _glow.Size = _veil.Size = new Vector2(m.Width, m.Height);
        (_veil.M, _veil.Lot) = (m, lot);
        QueueRedraw();
        _glow.QueueRedraw();
        _veil.QueueRedraw();
    }

    public void Tick(float real)
    {
        for (var i = 0; i < On.Length; i++)
        {
            var goal = On[i] ? 1f : 0;
            if (_glow.Share[i] == goal) continue;
            _glow.Share[i] = Mathf.MoveToward(_glow.Share[i], goal, real / GlowTime);
            _glow.QueueRedraw();
        }
    }

    private static Texture2D Picture()
    {
        if (_picture is not null) return _picture;
        using var image = Render.Assets.ReadImage("ui/cockpit.webp", srgb: true);
        return _picture = ImageTexture.CreateFromImage(image);
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("020304"));
        var picture = Picture();
        // background: center 30 % / cover
        var size = picture.GetSize();
        var scale = Mathf.Max(Size.X / size.X, Size.Y / size.Y);
        var part = Size / scale;
        DrawTextureRectRegion(picture, new Rect2(Vector2.Zero, Size), new Rect2(new Vector2((size.X - part.X) * 0.5f, (size.Y - part.Y) * 0.3f), part));
    }

    private sealed partial class GlowLayer : Control
    {
        private static readonly GradientTexture2D Light = Lights.Round(256, (0, new Color(1, 214 / 255f, 160 / 255f, 0.3f)), (0.45f, new Color(1, 190 / 255f, 120 / 255f, 0.1f)), (1, new Color(1, 190 / 255f, 120 / 255f, 0)));

        public GlowLayer()
        {
            MouseFilter = MouseFilterEnum.Ignore;
            // The browser version uses "screen"; adding is the nearest there is without a shader, and the picture is dark.
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        }

        public float[] Share { get; } = new float[CrewTables.Max];

        public override void _Draw()
        {
            var size = Vector2.One * 0.46f * Size.X;
            for (var i = 0; i < Share.Length; i++) if (Share[i] > 0) DrawTextureRect(Light, new Rect2(Where[i] * Size - size / 2, size), false, new Color(1, 1, 1, Share[i]));
        }
    }

    private sealed partial class Veil : Control
    {
        public Metrics M { get; set; }
        public float Lot { get; set; }

        public Veil() => MouseFilter = MouseFilterEnum.Ignore;

        private static Color Night(float alpha) => new(2 / 255f, 3 / 255f, 4 / 255f, alpha);

        public override void _Draw()
        {
            float r = M.Rem, a = Mathf.Max(0.001f, (Lot - 22 * r) / Size.X), b = Mathf.Max(a + 0.001f, (Lot - 9 * r) / Size.X), c = Lot / Size.X;
            Pen.Gradient(this, new Rect2(Vector2.Zero, Size), false, (0, Night(0.42f)), (a, Night(0.6f)), (b, Night(0.76f)), (c, Night(0.8f)), (1, Night(0.82f)));
            DrawRect(new Rect2(Lot, 0, M.Line, Size.Y), Style.Dim);
        }
    }
}
