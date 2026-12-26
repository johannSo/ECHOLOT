using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>Who is where: one line per person at the upper right (.cstrip in src/crew/ui/crew.css).</summary>
public sealed partial class CrewStripPart : Part
{
    private const float RowHeight = 1.7f;
    private static readonly Color LowAir = new("ffa877");
    private readonly CrewRow[] _rows = new CrewRow[CrewTables.Max];
    private readonly Color[] _colors = new Color[CrewTables.Max];
    private int _count, _version = -1;
    private float _wide;
    private Letters _name = null!, _me = null!, _word = null!, _key = null!;

    /// <summary>Height of the list in px, 0 = not shown.</summary>
    public float Tall => On ? _count * RowHeight * M.Rem : 0;
    /// <summary>Its left edge in px from the left of the picture.</summary>
    public float Left => Position.X - _wide;
    public float Bottom => Position.Y + Tall;

    protected override void Arrange()
    {
        _name = new Letters(Style.Medium, M.Font(1));
        _me = new Letters(Style.Text, M.Font(1));
        _word = new Letters(Style.Text, M.Font(0.9f));
        _key = new Letters(Style.Medium, M.Font(0.8f));
        MoveTo(M.Width - M.Edge, M.Edge * 0.9f);
        Measure();
    }

    public void Refresh(CrewHud hud)
    {
        On = hud.Shown > 0;
        if (hud.Version == _version) return;
        _version = hud.Version;
        _count = hud.Shown;
        for (var i = 0; i < _count; i++)
        {
            _rows[i] = hud.Rows[i];
            _colors[i] = new Color(_rows[i].Color);
        }
        Measure();
        QueueRedraw();
    }

    private float WordWidth(in CrewRow row) => Mathf.Max(4.4f * M.Rem, _word.Width(row.Word));
    private Letters NameOf(in CrewRow row) => row.Me ? _me : _name;
    /// <summary>Colour, sign and the spaces between them.</summary>
    private float Signs => (0.25f + 0.6f + 1.35f + 0.55f) * M.Rem;

    private void Measure()
    {
        _wide = 0;
        for (var i = 0; i < _count; i++) _wide = Mathf.Max(_wide, NameOf(_rows[i]).Width(_rows[i].Name) + 0.7f * M.Rem + WordWidth(_rows[i]) + Signs);
    }

    public override void _Draw()
    {
        float r = M.Rem, height = RowHeight * r;
        Pen.Gradient(this, new Rect2(-_wide - 6 * r, -Position.Y, _wide + 6 * r + M.Edge, _count * height + Position.Y + 3.2f * r), false, (0, Pen.Clear), (0.3f, new Color(Style.Band, 0.24f)), (1, new Color(Style.Band, 0.5f)));
        for (var i = 0; i < _count; i++) DrawRow(_rows[i], _colors[i], i * height, height);
    }

    private void DrawRow(in CrewRow row, Color color, float y, float height)
    {
        float r = M.Rem, x = -0.25f * r;
        var pale = row.Gone ? 0.5f : 1;
        var bar = new Rect2(Mathf.Round(x), Mathf.Round(y + (height - 1.25f * r) / 2), Mathf.Round(0.25f * r), Mathf.Round(1.25f * r));
        if (row.Gone) Pen.Frame(this, bar, color, M.Line);
        else DrawRect(bar, color);
        x -= (0.6f + 1.35f / 2) * r;
        var middle = new Vector2(x, y + height / 2);
        if (row.Key.Length > 0)
        {
            var box = new Rect2((middle - new Vector2(0.625f, 0.625f) * r).Round(), new Vector2(1.25f, 1.25f) * r);
            Pen.Frame(this, box, new Color(Style.Faint, Style.Faint.A * pale), M.Line);
            Pen.Text(this, _key, Mathf.Round(middle.X - _key.Width(row.Key) / 2), _key.Baseline(box.Position.Y, box.Size.Y), row.Key, new Color(Style.Ink, pale));
        }
        else if (row.Sign != RowSign.None) DrawSign(row.Sign, middle, new Color(Style.Ink, pale));
        x -= (1.35f / 2 + 0.55f) * r;
        Pen.Text(this, _word, Mathf.Round(x - _word.Width(row.Word)), _word.Baseline(y, height), row.Word, row.Low ? LowAir : Style.DimHud);
        x -= WordWidth(row) + 0.7f * r;
        var letters = NameOf(row);
        var ink = row.Me ? Style.DimHud : Style.Ink;
        Pen.Text(this, letters, Mathf.Round(x - letters.Width(row.Name)), letters.Baseline(y, height), row.Name, new Color(ink, ink.A * pale));
    }

    /// <summary>A little figure for whoever walks outside, a ring in a ring for a capsule; both in a field of 16 units.</summary>
    private void DrawSign(RowSign sign, Vector2 middle, Color ink)
    {
        float u = 1.05f * M.Rem / 16, line = 1.3f * u;
        Vector2 At(float x, float y) => middle + new Vector2(x - 8, y - 8) * u;
        if (sign == RowSign.Capsule)
        {
            DrawArc(middle, 6 * u, 0, Mathf.Tau, 32, ink, line, true);
            DrawArc(middle, 2.8f * u, 0, Mathf.Tau, 24, ink, line, true);
            return;
        }
        DrawArc(At(8, 3.5f), 1.9f * u, 0, Mathf.Tau, 20, ink, line, true);
        DrawLine(At(8, 5.6f), At(8, 10.6f), ink, line, true);
        DrawLine(At(3.6f, 7.6f), At(12.4f, 7.6f), ink, line, true);
        DrawLine(At(8, 10.6f), At(5, 14.6f), ink, line, true);
        DrawLine(At(8, 10.6f), At(11, 14.6f), ink, line, true);
    }
}

/// <summary>Below the objective: the own part in it, and what the crew has to do altogether (.cside).</summary>
public sealed partial class CrewSidePart : Part
{
    private const float Wide = 22;
    private int _version = -1;
    private string? _role;
    private string _hint = "";
    private IReadOnlyList<CrewTask> _jobs = [];
    private Letters _big = null!, _small = null!, _job = null!;
    private List<FlowLine> _roleLines = [], _hintLines = [];
    private readonly List<(List<FlowLine> Lines, bool Done)> _jobLines = [];

    protected override void Arrange()
    {
        _big = new Letters(Style.Medium, M.Font(1));
        _small = new Letters(Style.Text, M.Font(0.92f));
        _job = new Letters(Style.Text, M.Font(0.95f));
        Break();
    }

    private void Break()
    {
        _roleLines = _role is null ? [] : RichText.Layout(_role, Wide * M.Rem, _big, rich: false);
        _hintLines = _role is null ? [] : RichText.Layout(_hint, Wide * M.Rem, _small);
        _jobLines.Clear();
        foreach (var job in _jobs) _jobLines.Add((RichText.Layout(job.Text, (Wide - 1.2f) * M.Rem, _job, rich: false), job.Done));
    }

    /// <param name="top">Lower edge of the objective.</param>
    public void Refresh(CrewHud hud, float top)
    {
        On = hud.RoleText is not null || hud.Jobs.Count > 0;
        MoveTo(M.Edge, top);
        if (hud.Version == _version) return;
        _version = hud.Version;
        if (_role == hud.RoleText && _hint == hud.RoleHint && ReferenceEquals(_jobs, hud.Jobs)) return;
        (_role, _hint, _jobs) = (hud.RoleText, hud.RoleHint, hud.Jobs);
        Break();
        QueueRedraw();
    }

    public override void _Draw()
    {
        float r = M.Rem, y = 0;
        if (_role is not null)
        {
            y += 0.75f * r;
            var top = y;
            y = Pen.Lines(this, _big, _roleLines, r, y, 1.3f * r, M.Line, Style.Ink);
            if (_hintLines.Count > 0) y = Pen.Lines(this, _small, _hintLines, r, y + 0.15f * r, 0.92f * 1.38f * r, M.Line, Style.DimHud);
            DrawRect(new Rect2(0, top + 0.3f * r, Mathf.Max(1, Mathf.Round(0.125f * r)), y - top - 0.6f * r), Style.DimHud);
        }
        if (_jobLines.Count > 0) y += 0.75f * r;
        foreach (var (lines, done) in _jobLines)
        {
            y += 0.12f * r;
            var ink = done ? Style.DimHud : Style.Ink;
            var middle = new Vector2(1.32f * r, y + 0.6f * r);
            Pen.Diamond(this, middle, 0.31f * r, ink);
            if (!done) Pen.Diamond(this, middle, 0.31f * r - 1.4f * M.Line, new Color(0.02f, 0.025f, 0.03f));
            var height = 0.95f * 1.35f * r;
            Pen.Lines(this, _job, lines, 2.2f * r, y, height, M.Line, ink);
            foreach (var line in lines)
            {
                if (done) DrawRect(new Rect2(2.2f * r, Mathf.Round(y + 0.55f * height), (float)line.Width, M.Line), ink);
                y += height;
            }
            y += 0.12f * r;
        }
    }
}

/// <summary>Countdown to the common launch (.cnt).</summary>
public sealed partial class CountPart : Part
{
    private const float Beat = 0.9f;
    private Letters _label = null!, _number = null!;
    private int _seconds = -1;
    private float _t = Beat;

    protected override void Arrange()
    {
        _label = new Letters(Style.Text, M.Font(1.15f));
        _number = new Letters(Style.Big, M.Font(8));
        MoveTo(M.Width / 2, 0.17f * M.Height);
    }

    public void Refresh(CrewHud hud)
    {
        On = hud.Seconds is not null;
        if (hud.Seconds is not { } now || now == _seconds) return;
        _seconds = now;
        _t = 0;
    }

    public override void Tick(float real)
    {
        base.Tick(real);
        if (!On || _t >= Beat) return;
        _t = Mathf.Min(Beat, _t + real);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var r = M.Rem;
        var label = Loc.L("Start in", "Launch in");
        Pen.Text(this, _label, Mathf.Round(-_label.Width(label) / 2), _label.Baseline(0, 1.15f * 1.45f * r), label, Style.Ink, Halo.Title);
        var left = 1 - _t / Beat;
        var scale = 1 + 0.14f * left * left;
        var text = _seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        float top = 1.15f * 1.45f * r, height = 8 * 0.95f * r;
        var middle = top + height / 2;
        // Grows around its middle; at rest it is drawn as it is.
        if (scale > 1) DrawSetTransform(new Vector2(0, middle * (1 - scale)), 0, new Vector2(scale, scale));
        Pen.Text(this, _number, -_number.Width(text) / 2, _number.Baseline(top, height), text, Style.Ink, Halo.Title);
        DrawSetTransform(Vector2.Zero);
    }
}

/// <summary>Black picture for whoever comes aboard a flying ship, with three sentences about what has happened so far (.cover).</summary>
public sealed partial class CoverPart : Part
{
    private const float FadeOut = 1;
    private Letters _head = null!, _text = null!, _foot = null!, _bare = null!;
    private int _version = -1;
    private float _lot, _alpha;
    private IReadOnlyList<string> _sentences = [];
    private string _below = "";
    private readonly List<List<FlowLine>> _lines = [];
    private List<FlowLine> _footLines = [];

    protected override void Arrange()
    {
        Size = new Vector2(M.Width, M.Height);
        _head = new Letters(Style.Big, M.Font(2.7f));
        _text = new Letters(Style.Text, M.Font(1.32f));
        _foot = new Letters(Style.Text, M.Font(1));
        _bare = new Letters(Style.Text, M.Font(1.12f));
        _lot = Shell.Lot(M).X;
        Break();
    }

    private void Break()
    {
        var width = Mathf.Min(34 * M.Rem, M.Width - _lot - 5.8f * M.Rem);
        _lines.Clear();
        foreach (var sentence in _sentences) _lines.Add(RichText.Layout(sentence, width, _text, rich: false));
        _footLines = RichText.Layout(_below, width, _sentences.Count > 0 ? _foot : _bare, rich: false);
    }

    /// <summary>It is there at once and goes within a second.</summary>
    public void Refresh(CrewHud hud, float real)
    {
        _alpha = hud.Covered ? 1 : Mathf.Max(0, _alpha - real / FadeOut);
        if (Visible != _alpha > 0) Visible = _alpha > 0;
        if (Modulate.A != _alpha) Modulate = new Color(1, 1, 1, _alpha);
        if (!hud.Covered || hud.Version == _version) return;
        _version = hud.Version;
        (_sentences, _below) = (hud.SoFar, hud.CoverFoot);
        Break();
        QueueRedraw();
    }

    public override void _Draw()
    {
        float r = M.Rem, x = _lot + 1.8f * r, y = 0.22f * M.Height;
        DrawRect(new Rect2(Vector2.Zero, Size), Colors.Black);
        DrawRect(new Rect2(_lot, 0, M.Line, M.Height), Style.Dim);
        if (_lines.Count == 0)
        {
            Pen.Lines(this, _bare, _footLines, x, y, 1.12f * 1.45f * r, M.Line, Style.Dim, Halo.None);
            return;
        }
        Pen.Text(this, _head, x, _head.Baseline(y, 2.7f * 1.05f * r), Loc.L("Bisher", "So far"), Style.Ink, Halo.None);
        y += (2.7f * 1.05f + 1.4f) * r;
        foreach (var lines in _lines) y = Pen.Lines(this, _text, lines, x, y, 1.32f * 1.5f * r, M.Line, Style.Ink, Halo.None) + r;
        Pen.Lines(this, _foot, _footLines, x, y + 0.8f * r, 1.45f * r, M.Line, Style.Dim, Halo.None);
    }
}
