using Echolot.Core;
using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>Current objective with its hint, top left.</summary>
public sealed partial class GoalPart : Part
{
    private const float DropTime = 1;
    private string _title = "", _hint = "";
    private int _fresh;
    private float _drop = DropTime;
    private Letters _big = null!, _small = null!;
    private List<FlowLine> _titleLines = [], _hintLines = [];

    /// <summary>Lower edge in px; without an objective a little above where it would begin.</summary>
    public float Bottom => On ? Position.Y + Tall : Position.Y - 10;

    private float Tall
    {
        get
        {
            var height = Pen.Height(_big, _titleLines, 1.12f * 1.3f * M.Rem, M.Line);
            return _hintLines.Count > 0 ? height + 0.2f * M.Rem + Pen.Height(_small, _hintLines, 0.94f * 1.38f * M.Rem, M.Line) : height;
        }
    }

    public void Refresh(string? title, string hint, int fresh)
    {
        On = title is not null;
        if (title is null) return;
        if (fresh != _fresh)
        {
            _fresh = fresh;
            _drop = 0;
        }
        if (title == _title && hint == _hint) return;
        (_title, _hint) = (title, hint);
        Break();
        QueueRedraw();
    }

    protected override void Arrange()
    {
        _big = new Letters(Style.Medium, M.Font(1.12f));
        _small = new Letters(Style.Text, M.Font(0.94f));
        MoveTo(M.Edge, M.Edge * 0.9f);
        Break();
    }

    private void Break()
    {
        _titleLines = RichText.Layout(_title, 22 * M.Rem, _big, rich: false);
        _hintLines = RichText.Layout(_hint, 22 * M.Rem, _small);
    }

    public override void Tick(float real)
    {
        base.Tick(real);
        if (!On || _drop >= DropTime) return;
        _drop = Mathf.Min(DropTime, _drop + real);
        QueueRedraw();
    }

    public override void _Draw()
    {
        float r = M.Rem, titleHeight = 1.12f * 1.3f * r, hintHeight = 0.94f * 1.38f * r;
        var height = Tall;
        var width = r + Mathf.Max(Pen.Width(_titleLines), Pen.Width(_hintLines));
        Pen.Shadow(this, Pen.CornerTopLeft, -1.2f * M.Edge, -1.2f * M.Edge, width + 9 * r, height + 4.5f * r);
        var line = Mathf.Max(1, Mathf.Round(0.125f * r));
        var grown = 1 - Mathf.Pow(1 - _drop / DropTime, 3);
        DrawRect(new Rect2(0, 0.35f * r, line, (height - 0.65f * r) * grown), Style.Sig);
        var y = Pen.Lines(this, _big, _titleLines, r, 0, titleHeight, M.Line, Style.Ink);
        Pen.Lines(this, _small, _hintLines, r, y + 0.2f * r, hintHeight, M.Line, Style.DimHud);
    }
}

/// <summary>One note, top right.</summary>
public sealed partial class NoteBox(NoteView note) : Control
{
    private Letters _text = null!, _small = null!;
    private List<FlowLine> _lines = [];
    private Metrics _m;
    private float _in, _out = 1;

    public NoteView Note { get; } = note;
    public float Height { get; private set; }
    /// <summary>A text that needs several lines fills the box, as in the browser.</summary>
    public float Wide => _lines.Count > 1 ? 20 * _m.Rem : Mathf.Max(Pen.Width(_lines), Note.Kind == "log" ? _small.Width(LogTitle) : 0) + 1.7f * _m.Rem + Border;

    public void Fit(in Metrics m)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _m = m;
        _text = new Letters(Style.Text, m.Font(0.96f));
        _small = new Letters(Style.Text, m.Font(0.84f));
        _lines = RichText.Layout(Note.Text, (20 - 1.7f) * m.Rem - Border, _text, balanced: true);
        Height = m.Rem + Pen.Height(_text, _lines, LineHeight, m.Line) + SmallHeight;
        Modulate = new Color(1, 1, 1, _in * _out);
        QueueRedraw();
    }

    private float Border => Note.Kind == "info" ? 0 : Mathf.Max(1, Mathf.Floor(0.125f * _m.Rem));
    private float LineHeight => 0.96f * 1.35f * _m.Rem;
    private float SmallHeight => Note.Kind == "log" ? 0.84f * 1.35f * _m.Rem : 0;

    /// <summary>Slides in from the right and fades out at the end.</summary>
    public void Tick(float real, float y)
    {
        var moving = _in < 1 || Note.Leaving;
        _in = Mathf.Min(1, _in + real / 0.35f);
        _out = Note.Leaving ? Mathf.Max(0, _out - real / 0.5f) : 1;
        if (moving) Modulate = new Color(1, 1, 1, _in * _out);
        var slide = Mathf.Pow(1 - _in, 3) * _m.Rem;
        var p = new Vector2(Mathf.Round(slide), Mathf.Round(y));
        if (Position != p) Position = p;
    }

    public override void _Draw()
    {
        var r = _m.Rem;
        var width = Wide;
        var box = new Rect2(-width, 0, width, Height);
        DrawRect(box, Style.Shade);
        if (Border > 0) DrawRect(new Rect2(-Border, 0, Border, Height), Note.Kind == "log" ? Style.Ear : Style.Sig);
        float x = Mathf.Round(-width + 0.85f * r), y = 0.5f * r;
        if (Note.Kind == "log")
        {
            Pen.Text(this, _small, x, _small.Baseline(y, SmallHeight), LogTitle, Style.Dim, Halo.None);
            y += SmallHeight;
        }
        Pen.Lines(this, _text, _lines, x, y, LineHeight, _m.Line, Style.Ink, Halo.None, frame: Style.Dim);
    }

    private static string LogTitle => Loc.L("Im Logbuch", "In the logbook");
}

/// <summary>Column of notes.</summary>
public sealed partial class NotesPart : Part
{
    private readonly List<NoteBox> _boxes = [];
    private int _version;
    private float _down;

    /// <summary>So far the column stands lower, because the list of the crew is above it, px.</summary>
    public float Down
    {
        set
        {
            if (_down == value) return;
            _down = value;
            MoveTo(M.Width - M.Edge, M.Edge * 0.9f + _down);
        }
    }

    /// <summary>A page of the menu is open while the others fly on: the notes stand at the lower right, where nothing else is.</summary>
    public bool Low { get; set; }

    public bool Any => _boxes.Count > 0;
    public float Left => Position.X - (_boxes.Count > 0 ? _boxes.Max(b => b.Wide) : 0);
    public float Bottom => Position.Y + (_boxes.Count > 0 ? _boxes.Sum(b => b.Height + 0.5f * M.Rem) - 0.5f * M.Rem : 0);

    protected override void Arrange()
    {
        MoveTo(M.Width - M.Edge, M.Edge * 0.9f + _down);
        foreach (var box in _boxes) box.Fit(M);
    }

    public void Refresh(UiState state)
    {
        On = true;
        if (state.NoteVersion == _version) return;
        _version = state.NoteVersion;
        for (var i = _boxes.Count - 1; i >= 0; i--)
        {
            if (state.Notes.Contains(_boxes[i].Note)) continue;
            _boxes[i].QueueFree();
            _boxes.RemoveAt(i);
        }
        foreach (var note in state.Notes)
        {
            if (_boxes.Exists(b => b.Note == note)) continue;
            var box = new NoteBox(note);
            box.Fit(M);
            _boxes.Add(box);
            AddChild(box);
        }
    }

    public override void Tick(float real)
    {
        base.Tick(real);
        var y = 0f;
        foreach (var box in _boxes)
        {
            box.Tick(real, y);
            y += box.Height + 0.5f * M.Rem;
        }
        var top = Low ? Mathf.Round(M.Height - 1.4f * M.Rem - y) : M.Edge * 0.9f + _down;
        if (Position.Y != top) MoveTo(M.Width - M.Edge, top);
    }
}

/// <summary>Hints with their keys, one below the other in the middle of the picture.</summary>
public sealed partial class PromptsPart : Part
{
    private readonly record struct Row(string Key, string Text, double? Progress, bool Bare, bool Hot);

    private readonly List<Row> _rows = [];
    private int _version = -1;
    private float _bottom = -1;
    private bool _filmOnly;
    private Letters _text = null!, _cap = null!, _hotText = null!, _hotCap = null!;

    /// <summary>Upper edge and half of the width in px; for whatever has to stay beside it.</summary>
    public (float Top, float Half) Extent
    {
        get
        {
            float height = 0, half = 0;
            foreach (var row in _rows)
            {
                height += RowHeight(row) + 0.5f * M.Rem;
                half = Mathf.Max(half, ((row.Hot ? _hotText : _text).Width(row.Text) + 6 * M.Rem) / 2);
            }
            return (Position.Y - height, half);
        }
    }

    protected override void Arrange()
    {
        _text = new Letters(Style.Text, M.Font(1.08f));
        _cap = new Letters(Style.Medium, M.Font(0.95f));
        _hotText = new Letters(Style.Medium, M.Font(1.32f));
        _hotCap = new Letters(Style.Medium, M.Font(1.08f));
        _bottom = -1;
    }

    /// <param name="bottom">Distance of the lower edge from the bottom of the picture; the column glides there.</param>
    /// <param name="filmOnly">Only what belongs to a scene: the displays are off.</param>
    public void Refresh(UiState state, float bottom, float real, bool filmOnly = false)
    {
        if (filmOnly != _filmOnly || state.PromptVersion != _version)
        {
            _filmOnly = filmOnly;
            _version = state.PromptVersion;
            _rows.Clear();
            foreach (var p in state.Prompts) if (p.Film || !filmOnly) _rows.Add(new Row(p.Key, p.Text, p.Progress, p.Bare, p.Hot));
            QueueRedraw();
        }
        On = _rows.Count > 0;
        if (_bottom < 0 || !On) _bottom = bottom;
        else if (_bottom != bottom)
        {
            _bottom = Mathf.Lerp(_bottom, bottom, 1 - Mathf.Exp(-real * 12));
            if (Mathf.Abs(_bottom - bottom) < 0.5f) _bottom = bottom;
        }
        MoveTo(M.Width / 2, M.Height - _bottom);
    }

    private float RowHeight(in Row row) => Mathf.Round(row.Bare ? (0.56f + (row.Hot ? 1.32f : 1.08f) * 1.45f) * M.Rem : (row.Hot ? 2.3f : 2) * M.Rem);

    public override void _Draw()
    {
        var r = M.Rem;
        var y = 0.5f * r;
        foreach (var row in _rows) y -= RowHeight(row) + 0.5f * r;
        foreach (var row in _rows)
        {
            var height = RowHeight(row);
            y = Mathf.Round(y);
            if (row.Bare) DrawBare(row, y, height);
            else DrawRow(row, y, height);
            y += height + 0.5f * r;
        }
    }

    private void DrawBare(in Row row, float y, float height)
    {
        var letters = row.Hot ? _hotText : _text;
        var width = letters.Width(row.Text) + 3.2f * M.Rem;
        Pen.Band(this, new Rect2(-width / 2, y, width, height), 0.2f);
        Pen.Text(this, letters, Mathf.Round(-width / 2 + 1.6f * M.Rem), letters.Baseline(y, height), row.Text, row.Hot ? Style.GoalInk : Style.Ink);
    }

    private void DrawRow(in Row row, float y, float height)
    {
        float r = M.Rem, line = M.Line;
        var key = row.Key.Length > 0;
        var (letters, capLetters) = row.Hot ? (_hotText, _hotCap) : (_text, _cap);
        var capText = capLetters.Width(row.Key);
        var cap = Mathf.Round(key ? Mathf.Max(2 * r, capText + r + 2 * line) : 7 * r);
        var capHeight = key ? height : Mathf.Round(0.375f * r);
        var width = cap + 0.7f * r + letters.Width(row.Text) + 1.6f * r;
        var x = Mathf.Round(-width / 2);
        Pen.Gradient(this, new Rect2(x, y, width, height), false, (0, Style.Band), (0.65f, Style.Band), (1, Pen.Clear));
        var box = new Rect2(x, Mathf.Round(y + (height - capHeight) / 2), cap, capHeight);
        DrawRect(box, row.Hot ? Style.Sig : Style.Shade);
        if (!row.Hot) Pen.Frame(this, box, Style.DimHud, line);
        if (key) Pen.Text(this, capLetters, Mathf.Round(x + (cap - capText) / 2), capLetters.Baseline(y, height), row.Key, row.Hot ? Colors.Black : Style.Ink, Halo.None);
        if (row.Progress is > 0)
        {
            var bar = Mathf.Round(0.1875f * r);
            DrawRect(new Rect2(x, box.End.Y - bar, cap * (float)row.Progress, bar), Style.Sig);
        }
        Pen.Text(this, letters, Mathf.Round(x + cap + 0.7f * r), letters.Baseline(y, height), row.Text, row.Hot ? Style.GoalInk : Style.Ink);
    }
}

/// <summary>What is being said, with speaker and the key that skips it.</summary>
public sealed partial class SubtitlePart : Part
{
    private static readonly Color Falk = new("f0b98f"), Recording = new("dfe9ec");
    private Letters _who = null!, _say = null!, _skip = null!;
    private string? _votes;
    private List<FlowLine> _lines = [];
    private string _spoken = "", _speaker = "", _skipKey = "", _skipText = "";
    /// <summary>With a crew nobody skips alone: votes stand there instead of the hint about holding the key.</summary>
    public bool Crewed { get; set; }

    private string SkipText(string? votes) => !Crewed ? Loc.L("\u00a0weiter · halten: Gespräch überspringen", "\u00a0next · hold: skip conversation")
        : Loc.L("\u00a0weiter", "\u00a0next") + (votes is null ? "" : $"   ·   {votes}");

    protected override void Arrange()
    {
        _who = new Letters(Style.Text, M.Font(0.88f));
        _say = new Letters(Style.Text, M.Font(1.32f));
        _skip = new Letters(Style.Text, M.Font(0.8f));
        Break();
    }

    private void Break() => _lines = RichText.Layout(_spoken, HudLayout.SubtitleWidth(M.Width, M.Rem), _say, rich: false, balanced: true);

    public void Refresh(UiState state, float bottom)
    {
        On = state.SubtitleShown;
        if (state.Spoken is not { } spoken) return;
        MoveTo(M.Width / 2, M.Height - bottom);
        if (spoken == _spoken && state.Speaker == _speaker && state.SkipKey == _skipKey && ReferenceEquals(state.SkipVotes, _votes)) return;
        (_spoken, _speaker, _skipKey, _votes) = (spoken, state.Speaker, state.SkipKey, state.SkipVotes);
        _skipText = SkipText(_votes);
        Break();
        QueueRedraw();
    }

    public override void _Draw()
    {
        float r = M.Rem, whoHeight = 0.88f * 1.3f * r, sayHeight = 1.32f * 1.36f * r, skipHeight = Mathf.Max(0.8f * 1.5f * r, Mathf.Round(_skip.KeySize * 1.4f) + 2 * M.Line);
        var who = UiState.SpeakerName(_speaker);
        var skip = _skipText;
        var skipWidth = (float)_skip.Key(_skipKey) + _skip.Width(skip);
        // A text of two lines fills the whole width, as in the browser.
        var text = _lines.Count > 1 ? (float)HudLayout.SubtitleWidth(M.Width, r) : Pen.Width(_lines);
        var width = Mathf.Max(Mathf.Max(text, _who.Width(who)), skipWidth) + 6 * r;
        var height = 0.5f * r + whoHeight + _lines.Count * sayHeight + 0.3f * r + skipHeight + 0.65f * r;
        var y = -height;
        Pen.Band(this, new Rect2(Mathf.Round(-width / 2), Mathf.Round(y), width, height), 0.16f);
        y += 0.5f * r;
        var whoColor = _speaker switch { "falk" => Falk, "johanna" => Style.Ear, _ => Style.Dim };
        Pen.Text(this, _who, Mathf.Round(-_who.Width(who) / 2), _who.Baseline(y, whoHeight), who, whoColor, Halo.Subtitle);
        y += whoHeight;
        y = Pen.Lines(this, _say, _lines, 0, y, sayHeight, M.Line, _speaker == "johanna" ? Recording : Style.Ink, Halo.Subtitle, 0.5f);
        y += 0.3f * r;
        var x = -skipWidth / 2;
        var baseline = _skip.Baseline(y, skipHeight);
        _skip.DrawKey(this, x, baseline, _skipKey, Style.Dim, M.Line);
        Pen.Text(this, _skip, Mathf.Round(x + (float)_skip.Key(_skipKey)), baseline, skip, Style.Dim, Halo.Subtitle);
    }
}

/// <summary>Name of a place in large letters, with date.</summary>
public sealed partial class TitlePart : Part
{
    private Letters _big = null!, _small = null!;
    private List<FlowLine> _lines = [];
    private string _title = "", _above = "";
    /// <summary>A whole sentence of the crew's journey (.card.satz): smaller, and at the top.</summary>
    private bool _sentence;
    private int _version;
    private float _t, _gone = 1;
    private bool _shown;

    protected override void Arrange()
    {
        _small = new Letters(Style.Text, M.Font(1.15f));
        Break();
    }

    private float BigSize => _sentence ? M.Width <= 760 ? 2 : 2.9f : 5.4f;
    private float BigHeight => (_sentence ? 1.05f : 0.95f) * BigSize * M.Rem;
    private float SmallHeight => 1.15f * 1.45f * M.Rem;
    private float Tall => (_above.Length > 0 ? SmallHeight + 0.5f * M.Rem : 0) + _lines.Count * BigHeight;

    private void Break()
    {
        _big = new Letters(Style.Big, M.Font(BigSize));
        _lines = RichText.Layout(_title, (_sentence ? M.Width <= 760 ? 0.46f : 0.6f : 0.8f) * M.Width, _big, rich: false, balanced: true);
    }

    public void Refresh(UiState state, float bottom, float real)
    {
        if (state.TitleVersion != _version)
        {
            _version = state.TitleVersion;
            (_title, _above, _sentence) = (state.TitleBig, state.TitleSmall, state.TitleIsSentence);
            _t = 0;
            Break();
            QueueRedraw();
        }
        _shown = state.TitleShown;
        _gone = _shown ? 0 : Mathf.Min(1, _gone + real / 0.9f);
        Visible = _gone < 1 && !state.Covered;
        if (!Visible) return;
        MoveTo(0.07f * M.Width, _sentence ? 0.24f * M.Height + Tall : M.Height - bottom);
        if (_t < 2)
        {
            _t += real;
            QueueRedraw();
        }
        if (Modulate.A != 1 - _gone) Modulate = new Color(1, 1, 1, 1 - _gone);
    }

    public override void _Draw()
    {
        float r = M.Rem, bigHeight = BigHeight, smallHeight = SmallHeight;
        var above = _above.Length > 0 ? smallHeight + 0.5f * r : 0;
        var top = -(above + _lines.Count * bigHeight);
        // The line drops down first, then the letters appear.
        var drop = 1 - Mathf.Pow(1 - Mathf.Min(1, _t / 0.9f), 3);
        DrawRect(new Rect2(0, Mathf.Round(top + 0.3f * r), Mathf.Round(0.125f * r), (-top - 0.65f * r) * drop), Style.Sig);
        var ink = new Color(Style.Ink, 1 - Mathf.Pow(1 - Mathf.Clamp((_t - 0.25f) / 1.4f, 0, 1), 2));
        var halo = ink.A >= 1 ? Halo.Title : Halo.None;
        if (_above.Length > 0) Pen.Text(this, _small, Mathf.Round(1.35f * r), _small.Baseline(top, smallHeight), _above, ink, halo);
        Pen.Lines(this, _big, _lines, 1.2f * r, top + above, bigHeight, M.Line, ink, halo);
    }
}

/// <summary>Black bars of a film scene.</summary>
public sealed partial class FilmBars : Part
{
    private float _in, _drawn = -1;

    public void Refresh(bool on, float real)
    {
        _in = Mathf.Clamp(_in + (on ? real : -real) / 0.9f, 0, 1);
        Visible = _in > 0;
        if (_in == _drawn) return;
        _drawn = _in;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var height = Mathf.Round(0.095f * M.Height * Mathf.SmoothStep(0, 1, _in));
        DrawRect(new Rect2(0, 0, M.Width, height), Colors.Black);
        DrawRect(new Rect2(0, M.Height - height, M.Width, height), Colors.Black);
    }
}

/// <summary>Warnings of the ship, black on orange and blinking.</summary>
public sealed partial class WarningsPart : Part
{
    private Letters _text = null!;
    private IReadOnlyList<string> _warnings = [];
    private int _version;
    private float _t;

    protected override void Arrange()
    {
        _text = new Letters(Style.Medium, M.Font(1.12f));
        MoveTo(M.Width / 2, 0.17f * M.Height);
    }

    public void Refresh(Readouts r, float real)
    {
        _warnings = r.Warnings;
        On = _warnings.Count > 0;
        if (r.WarningVersion != _version)
        {
            _version = r.WarningVersion;
            QueueRedraw();
        }
        var dark = _t >= 0.5f;
        _t = (_t + real) % 1;
        if (On && dark != _t >= 0.5f) SelfModulate = new Color(1, 1, 1, _t >= 0.5f ? 0.55f : 1);
    }

    public override void _Draw()
    {
        var r = M.Rem;
        var width = 0f;
        foreach (var w in _warnings) width = Mathf.Max(width, _text.Width(w));
        width = Mathf.Round(width + 1.6f * r);
        var height = Mathf.Round((0.36f + 1.12f * 1.45f) * r);
        var y = 0f;
        foreach (var w in _warnings)
        {
            DrawRect(new Rect2(Mathf.Round(-width / 2), y, width, height), Style.Sig);
            Pen.Text(this, _text, Mathf.Round(-_text.Width(w) / 2), _text.Baseline(y, height), w, Colors.Black, Halo.None);
            y += height + Mathf.Round(0.3f * r);
        }
    }
}
