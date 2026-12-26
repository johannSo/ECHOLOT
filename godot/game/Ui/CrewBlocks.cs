using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>People below each other, each with a bar in their colour (.crewl in src/crew/ui/crew.css).</summary>
public sealed partial class PeopleBlock : Block
{
    /// <summary>Color null = somebody who is away. Below: second line under the name. Beside: on the right.</summary>
    public readonly record struct Row(string? Color, string Name, string Below, string Beside, UiButton? Button = null);

    private readonly List<ButtonRow> _stops = [];
    private readonly Dictionary<UiButton, ButtonRow> _buttons = [];
    private IReadOnlyList<Row> _rows = [];
    private Letters _name = null!, _text = null!, _small = null!;
    private float _height;

    public override float Below => 1.4f;
    public override IReadOnlyList<IStop> Stops => _stops;

    /// <summary>A row that comes again with the same button keeps it, and with it the keys.</summary>
    public void Show(IReadOnlyList<Row> rows)
    {
        foreach (var old in _stops) old.Visible = false;
        _stops.Clear();
        _rows = rows;
        foreach (var row in rows)
        {
            if (row.Button is null) continue;
            if (!_buttons.TryGetValue(row.Button, out var stop))
            {
                _buttons.Add(row.Button, stop = new ButtonRow([row.Button]));
                AddChild(stop);
            }
            stop.Visible = true;
            _stops.Add(stop);
        }
        QueueRedraw();
    }

    protected override float Arrange(float width)
    {
        var r = M.Rem;
        _name = new Letters(Style.Medium, M.Font(1.12f));
        _text = new Letters(Style.Text, M.Font(1));
        _small = new Letters(Style.Text, M.Font(0.92f));
        _height = Mathf.Round((_rows.Any(row => row.Below.Length > 0) ? 3.86f : 3.2f) * r) + M.Line;
        var next = 0;
        for (var i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].Button is not { } button) continue;
            button.Fit(M);
            var stop = _stops[next++];
            stop.Fit(M, button.Size.X);
            stop.Position = new Vector2(width - button.Size.X, i * _height + (_height - button.Size.Y) / 2).Round();
        }
        return _rows.Count * _height;
    }

    public override void _Draw()
    {
        var r = M.Rem;
        for (var i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            float top = i * _height, line = 1.624f * r, low = 1.334f * r, first = (_height - line - (row.Below.Length > 0 ? low : 0)) / 2;
            DrawRect(new Rect2(0, top + 0.75f * r, Mathf.Round(0.25f * r), _height - 1.5f * r), row.Color is { } color ? new Color(color) : Style.Faint);
            Pen.Text(this, _name, 1.1f * r, _name.Baseline(top + first, line), row.Name, Style.Ink, Halo.None);
            if (row.Below.Length > 0) Pen.Text(this, _small, 1.1f * r, _small.Baseline(top + first + line, low), row.Below, Style.Dim, Halo.None);
            var right = Size.X - (row.Button is { } button ? button.Size.X + 1.4f * r : 0);
            var beside = _text.Fitting(row.Beside, right - 2.1f * r - _name.Width(row.Name));
            Pen.Text(this, _text, Mathf.Round(right - _text.Width(beside)), _text.Baseline(top, _height), beside, Style.Dim, Halo.None);
            DrawRect(new Rect2(0, top + _height - M.Line, Size.X, M.Line), Style.Hair);
        }
    }
}

/// <summary>Page "Crew" of the menu under way (.cpage). What stands there comes from <see cref="CrewPage"/>.</summary>
public sealed partial class CrewPageBlock : Block
{
    private readonly CrewPage _page;
    private readonly PeopleBlock _people = new();
    /// <summary>By slot: whoever has the keys on one of them does not suddenly remove somebody else.</summary>
    private readonly UiButton?[] _remove = new UiButton?[CrewTables.Max];
    private readonly CopyButton _copyCode, _copyAddress;
    private readonly ToggleButton _room, _lock;
    private readonly ButtonRow _codeStop, _addressStop;
    private readonly ToggleStop _roomStop, _lockStop;
    private readonly TextLayer _texts = new();

    public CrewPageBlock(CrewPage page, Action<Action> refit)
    {
        _page = page;
        _copyCode = new CopyButton(CrewTexts.CopyCode, () => page.Code) { Changed = () => refit(static () => { }) };
        _copyAddress = new CopyButton(CrewTexts.CopyAddress, () => page.Address ?? "") { Changed = () => refit(static () => { }) };
        _room = new ToggleButton(CrewTexts.SameRoom, page.Room);
        _lock = new ToggleButton(CrewTexts.Lock, page.Lock);
        _codeStop = new ButtonRow([_copyCode]);
        _addressStop = new ButtonRow([_copyAddress]);
        _roomStop = new ToggleStop(_room);
        _lockStop = new ToggleStop(_lock);
        foreach (var c in (Control[])[_texts, _people, _codeStop, _addressStop, _roomStop, _lockStop]) AddChild(c);
    }

    public override IReadOnlyList<IStop> Stops =>
    [
        .. _people.Stops, _codeStop,
        .. _page.Address is null ? (IStop[])[] : [_addressStop],
        .. _page.Leads ? (IStop[])[_roomStop, _lockStop] : [],
    ];

    /// <summary>Takes over what the page says; call it inside Pane.Refit.</summary>
    public void TakeOver()
    {
        _people.Show([.. _page.Lines.Select(l => new PeopleBlock.Row(l.Color, l.Name, l.Who, l.Where,
            l.CanRemove ? _remove[l.Slot] ??= new UiButton(UiButton.Look.Small, CrewTexts.Remove, () => _page.Kick(l.Slot)) : null))]);
        (_room.On, _lock.On) = (_page.SameRoom, _page.Locked);
        _addressStop.Visible = _page.Address is not null;
        _roomStop.Visible = _lockStop.Visible = _page.Leads;
    }

    protected override float Arrange(float width)
    {
        var r = M.Rem;
        _texts.Fit(M);
        _people.Position = new Vector2(0, 0.4f * r);
        _people.Lay(M, width);
        var y = 0.4f * r + _people.Size.Y + 1.4f * r;
        if (_page.Wait.Length > 0) y = _texts.Add(Style.Text, 1.12f, 1.4f, _page.Wait, 0, y, width, Style.Ink) + r;
        var word = new Letters(Style.Text, M.Font(1));
        var code = new Letters(Style.Mono, M.Font(2.1f));
        _copyCode.Fit(M);
        float high = 2.1f * r, spacing = 0.1f * code.Size, x = 0;
        _texts.Add(word, CrewTexts.Ship, x, y, high, Style.Dim);
        x += word.Width(CrewTexts.Ship) + 0.9f * r;
        _texts.Add(code, _page.Code, x, y, high, Style.Ink, spacing);
        x += _page.Code.Sum(c => code.Width(c.ToString()) + spacing) - spacing + 0.9f * r;
        _codeStop.Fit(M, _copyCode.Size.X);
        _codeStop.Position = new Vector2(x, y + (high - _copyCode.Size.Y) / 2).Round();
        y += high + 0.8f * r;
        if (_page.Address is { } address)
        {
            var font = new Letters(Style.Text, M.Font(1.02f));
            _copyAddress.Fit(M);
            _addressStop.Fit(M, _copyAddress.Size.X);
            _texts.Add(font, address, 0, y, _copyAddress.Size.Y, Style.Ink);
            _addressStop.Position = new Vector2(font.Width(address) + r, y).Round();
            y += _copyAddress.Size.Y;
        }
        if (_page.Leads)
        {
            y += 1.3f * r;
            _roomStop.Fit(M);
            _lockStop.Fit(M);
            _roomStop.Position = new Vector2(0, y).Round();
            var next = _roomStop.Size.X + 2.2f * r;
            if (next + _lockStop.Size.X > width)
            {
                y += _roomStop.Size.Y + 0.5f * r;
                next = 0;
            }
            _lockStop.Position = new Vector2(next, y).Round();
            y += _lockStop.Size.Y;
        }
        y = _texts.Add(Style.Text, 0.92f, 1.45f, CrewPage.Hint, 0, y + r, width, Style.Dim);
        _texts.Size = new Vector2(width, y);
        return y;
    }

    /// <summary>A switch as something the keys of a page can be on.</summary>
    private sealed partial class ToggleStop : Control, IStop
    {
        private readonly ToggleButton _toggle;

        public ToggleStop(ToggleButton toggle)
        {
            MouseFilter = MouseFilterEnum.Ignore;
            AddChild(_toggle = toggle);
        }

        public void Fit(in Metrics m)
        {
            _toggle.Fit(m);
            Size = _toggle.Size;
        }

        public void Mark(bool on) => _toggle.Marked = on;

        public bool Key(string code)
        {
            if (code is not ("Enter" or "NumpadEnter" or "Space")) return false;
            _toggle.Press();
            return true;
        }
    }
}
