using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Maths;
using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>Outline of the Kormoran in m, as in src/crew/ui/head.ts.</summary>
internal static class HullShape
{
    /// <summary>From above, nose up.</summary>
    public static readonly Vector2[] Top =
    [
        new(0, -9.8f), new(1.1f, -9), new(1.8f, -7.5f), new(2.3f, -5.5f), new(2.8f, -2.5f), new(3.1f, 3.5f), new(4.5f, 5.4f), new(4.5f, 7), new(3, 7.5f), new(2.5f, 9.5f),
        new(-2.5f, 9.5f), new(-3, 7.5f), new(-4.5f, 7), new(-4.5f, 5.4f), new(-3.1f, 3.5f), new(-2.8f, -2.5f), new(-2.3f, -5.5f), new(-1.8f, -7.5f), new(-1.1f, -9), new(0, -9.8f),
    ];
    /// <summary>From behind.</summary>
    public static readonly Vector2[] Back = [new(-3.1f, 0.5f), new(-2.2f, -1.4f), new(2.2f, -1.4f), new(3.1f, 0.5f), new(2.1f, 1.5f), new(-2.1f, 1.5f), new(-3.1f, 0.5f)];

    public static Vector2[] Scaled(Vector2[] shape, Vector2 middle, float scale) => [.. shape.Select(p => middle + p * scale)];
}

/// <summary>Black for a moment, while the picture changes from one head to another (.headlid).</summary>
public sealed partial class HeadLidPart : Part
{
    protected override void Arrange() => Size = new Vector2(M.Width, M.Height);

    public void Refresh(HeadDisplay? head)
    {
        var alpha = (float)(head?.Lid ?? 0);
        Visible = alpha > 0;
        if (Visible && Modulate.A != alpha) Modulate = new Color(1, 1, 1, alpha);
    }

    public override void _Draw() => DrawRect(new Rect2(Vector2.Zero, Size), Colors.Black);
}

/// <summary>Picture of a sensor head: frame, bearing, outline of the ship with the direction of view, zoom and power (.headui).</summary>
public sealed partial class HeadPart(HeadDisplay head, Func<IReadOnlyList<Member>> members) : Part
{
    private const float Reach = 13;
    private Letters _title = null!, _text = null!, _side = null!, _pitch = null!;
    private Vector2[] _hull = [];
    private readonly Vector2[] _cone = new Vector2[4], _tip = new Vector2[3];
    private Vector2 _ship;
    private float _scale;
    private bool _cruising;
    private double _yaw = 9, _pitchAt = 9, _hold = -1, _power = -1;
    private int _version = -1, _frame;
    private string _pitchText = "";

    protected override void Arrange()
    {
        Size = new Vector2(M.Width, M.Height);
        _title = new Letters(Style.Big, M.Font(1.7f));
        _text = new Letters(Style.Text, M.Font(1));
        _side = new Letters(Style.Text, M.Font(0.95f));
        _pitch = new Letters(Style.Text, M.Font(0.9f));
        Place();
    }

    private void Place()
    {
        var r = M.Rem;
        _scale = 6.6f * r / 26;
        _ship = new Vector2(M.Edge + 2.7f * r, M.Height - (_cruising ? 8.4f * r : M.Edge) - 2.9f * r);
        _hull = HullShape.Scaled(HullShape.Top, _ship, _scale);
    }

    public void Refresh(bool cruising)
    {
        On = head.On;
        if (!On) return;
        if (cruising != _cruising)
        {
            _cruising = cruising;
            Place();
            _version = -1;
        }
        // The colours of the others move in the strip as well: look now and then even if the own head stands still.
        var quiet = Math.Abs(head.Yaw - _yaw) < 0.002 && Math.Abs(head.Pitch - _pitchAt) < 0.002 && Math.Abs(head.Hold - _hold) < 0.01 && Math.Abs(head.Power - _power) < 0.004 && head.Version == _version;
        if (quiet && ++_frame % 4 != 0) return;
        if (Math.Round(head.Pitch / MathX.Deg) != Math.Round(_pitchAt / MathX.Deg))
        {
            var degrees = (int)Math.Round(head.Pitch / MathX.Deg);
            _pitchText = degrees == 0 ? "0°" : $"{(degrees > 0 ? "+" : "−")}{Math.Abs(degrees)}°";
        }
        (_yaw, _pitchAt, _hold, _power, _version) = (head.Yaw, head.Pitch, head.Hold, head.Power, head.Version);
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawFrame();
        DrawStrip();
        DrawInfo();
        if (head.Hold <= 0) return;
        var middle = Size / 2;
        DrawArc(middle, 1.76f * M.Rem, 0, Mathf.Tau, 64, Style.Faint, 0.16f * M.Rem, true);
        DrawArc(middle, 1.76f * M.Rem, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * (float)head.Hold, 64, Style.Sig, 0.16f * M.Rem, true);
    }

    private void DrawFrame()
    {
        float r = M.Rem, away = 0.8f * r, arm = 1.6f * r, line = Mathf.Max(1, 0.07f * r);
        var ink = new Color(Style.Ink, 0.55f);
        for (var i = 0; i < 4; i++)
        {
            var corner = new Vector2(i % 2 == 0 ? away : Size.X - away, i < 2 ? away : Size.Y - away);
            float x = i % 2 == 0 ? 1 : -1, y = i < 2 ? 1 : -1;
            DrawRect(new Rect2(corner, new Vector2(x * arm, y * line)).Abs(), ink);
            DrawRect(new Rect2(corner, new Vector2(x * line, y * arm)).Abs(), ink);
        }
    }

    private static string SideOf(int degrees) => degrees switch
    {
        0 => Loc.L("vorn", "ahead"),
        90 => Loc.L("rechts", "right"),
        180 => Loc.L("hinten", "behind"),
        _ => Loc.L("links", "left"),
    };

    /// <summary>Bearing to the ship: strokes, four words, where the others look (their colour), and what is wanted as a diamond.</summary>
    private void DrawStrip()
    {
        float r = M.Rem, wide = (M.Width <= 1080 ? 15 : 24) * r, top = 0.8f * M.Edge, middle = M.Width / 2, perDegree = wide / 110;
        Pen.Shadow(this, Pen.Spot, middle - wide / 2 - 3 * r, top - 1.4f * r, middle + wide / 2 + 3 * r, top + 4.6f * r);
        float At(double degrees) => middle + (float)(MathX.WrapPi(degrees * MathX.Deg + head.Yaw) / MathX.Deg) * perDegree;
        float Fade(float x) => Mathf.Clamp((wide / 2 - Mathf.Abs(x - middle)) / (3 * r), 0, 1);
        for (var degrees = 0; degrees < 360; degrees += 15)
        {
            var x = At(degrees);
            var fade = Fade(x);
            if (fade <= 0) continue;
            var big = degrees % 90 == 0;
            var ink = new Color(Style.Ink, fade * (big ? 0.95f : 0.55f));
            DrawRect(new Rect2(Mathf.Round(x), top + 1.55f * r, M.Line, (big ? 0.6f : 0.35f) * r), ink);
            if (!big) continue;
            var word = SideOf(degrees);
            Pen.Text(this, _side, Mathf.Round(x - _side.Width(word) / 2), Mathf.Round(top + 1.2f * r), word, ink, Halo.Hud);
        }
        foreach (var m in members())
        {
            if (m.Me || m.Lost || m.Body is not null || CrewTables.HeadOf(m.Station) is null) continue;
            var x = At(-m.AimYaw / MathX.Deg);
            if (Fade(x) > 0) DrawRect(new Rect2(x - 0.35f * r, top + 2.3f * r, 0.7f * r, 0.16f * r), new Color(new Color(m.Color), Fade(x)));
        }
        if (head.WishAt is { } wish)
        {
            var x = Mathf.Clamp(At(wish / MathX.Deg), middle - wide / 2 + 0.6f * r, middle + wide / 2 - 0.6f * r);
            Pen.Diamond(this, new Vector2(x, top + 1.85f * r), 0.38f * r, Style.Sig);
        }
        (_tip[0], _tip[1], _tip[2]) = (new Vector2(middle, top + 2.35f * r), new Vector2(middle + 0.32f * r, top + 2.85f * r), new Vector2(middle - 0.32f * r, top + 2.85f * r));
        Pen.Shape(this, _tip, Style.Ink);
        Pen.Text(this, _pitch, Mathf.Round(middle - _pitch.Width(_pitchText) / 2), _pitch.Baseline(top + 3 * r, 1.08f * r), _pitchText, Style.Ink);
    }

    /// <summary>The ship from above with the direction of view, name of the head, zoom and power.</summary>
    private void DrawInfo()
    {
        var r = M.Rem;
        Pen.Shadow(this, Pen.CornerBottomLeft, 0, _ship.Y - 6.6f * r, M.Edge + 24 * r, M.Height);
        var port = _ship + new Vector2((float)head.Port.X, (float)head.Port.Z) * _scale;
        var length = (4 + Reach * Mathf.Max(0.12f, (float)Math.Cos(head.Pitch))) * _scale;
        Vector2 Edge(double turn) => port - new Vector2((float)Math.Sin(head.Yaw + turn), (float)Math.Cos(head.Yaw + turn)) * length;
        (_cone[0], _cone[1], _cone[2], _cone[3]) = (port, Edge(head.Half), Edge(0), Edge(-head.Half));
        DrawColoredPolygon(_cone, new Color(Style.Ink, 0.2f));
        DrawPolyline(_hull, Style.Ink, 1.1f, true);
        DrawCircle(port, 0.7f * _scale, Style.Sig);

        float x = _ship.X + 4.3f * r, bottom = _ship.Y + 2.9f * r;
        var low = bottom - 0.94f * 1.5f * r;
        var name = _title.Baseline(low - 1.7f * 1.2f * r, 1.7f * 1.2f * r);
        Pen.Text(this, _title, x, name, head.Title, Style.Ink);
        Pen.Text(this, _text, Mathf.Round(x + _title.Width(head.Title) + 0.9f * r), name, head.Zoom, Style.DimHud);
        var middle = new Vector2(x + 0.625f * r, low + 0.7f * r);
        DrawArc(middle, 0.5f * r, 0, Mathf.Tau, 32, Style.Faint, 0.15f * r, true);
        if (head.Power > 0) DrawArc(middle, 0.5f * r, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * (float)head.Power, 32, head.PowerFlows ? Style.Sig : Style.Ink, 0.15f * r, true);
        Pen.Text(this, _side, Mathf.Round(x + 1.8f * r), _side.Baseline(low, 1.4f * r), head.PowerText, head.PowerFlows ? Style.Ink : Style.DimHud);
    }
}

/// <summary>Keys of the head, one below the other above the outline of the ship (.hkeys).</summary>
public sealed partial class HeadKeysPart(HeadDisplay head) : Part
{
    private Letters _text = null!;
    private int _version = -1;
    private float _wide;

    protected override void Arrange()
    {
        _text = new Letters(Style.Text, M.Font(0.94f));
        _version = -1;
    }

    private float Row => 0.94f * 1.75f * M.Rem;
    /// <summary>Right, upper and lower edge in px.</summary>
    public (float Right, float Top, float Bottom) Extent => (Position.X + _wide, Position.Y - head.Keys.Count * Row, Position.Y);

    public void Refresh(bool cruising)
    {
        On = head.KeysOn;
        if (!On) return;
        MoveTo(M.Edge, M.Height - (cruising ? 15.8f * M.Rem : M.Edge + 7.4f * M.Rem));
        if (head.Version == _version) return;
        _version = head.Version;
        _wide = 0;
        foreach (var k in head.Keys) _wide = Mathf.Max(_wide, (float)_text.Key(k.Key) + 0.6f * M.Rem + _text.Width(k.Word));
        QueueRedraw();
    }

    public override void _Draw()
    {
        var r = M.Rem;
        var y = -head.Keys.Count * Row;
        Pen.Shadow(this, Pen.Spot, -1.2f * M.Edge - 4 * r, y - 1.6f * r, _wide + 4 * r, 1.6f * r);
        foreach (var k in head.Keys)
        {
            var ink = head.KeysHot ? Style.Ink : Style.DimHud;
            var baseline = _text.Baseline(y, Row);
            _text.DrawKey(this, 0, baseline, k.Key, ink, M.Line);
            Pen.Text(this, _text, Mathf.Round((float)_text.Key(k.Key) + 0.4f * r), baseline, k.Word, ink);
            y += Row;
        }
    }
}

/// <summary>The hull is in the way, and which head would see it (.hway).</summary>
public sealed partial class HeadWayPart(HeadDisplay head) : Part
{
    private Letters _text = null!;
    private string? _way;

    protected override void Arrange()
    {
        _text = new Letters(Style.Text, M.Font(0.98f));
        MoveTo(M.Width / 2, 0.8f * M.Edge + 5.1f * M.Rem);
    }

    public void Refresh()
    {
        On = head.On && head.Way is not null;
        if (!On || ReferenceEquals(_way, head.Way)) return;
        _way = head.Way;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_way is null) return;
        float r = M.Rem, width = _text.Width(_way), height = 0.98f * 1.45f * r + 0.6f * r;
        DrawRect(new Rect2(Mathf.Round(-width / 2 - 0.8f * r), 0, Mathf.Round(width + 1.6f * r), height), Style.Shade);
        Pen.Text(this, _text, Mathf.Round(-width / 2), _text.Baseline(0, height), _way, Style.Ink, Halo.None);
    }
}

/// <summary>Pilot during the cruise: who needs a free view, and which way to roll (.hroll).</summary>
public sealed partial class HullRollPart(HeadDisplay head) : Part
{
    private Letters _text = null!, _small = null!;
    private Vector2[] _hull = [];
    private readonly RollRow[] _drawn = new RollRow[3];
    private int _count;
    private List<FlowLine> _keys = [];

    protected override void Arrange()
    {
        _text = new Letters(Style.Text, M.Font(0.98f));
        _small = new Letters(Style.Text, M.Font(0.9f));
        MoveTo(M.Edge, M.Height - 9.4f * M.Rem);
        _hull = HullShape.Scaled(HullShape.Back, new Vector2(3, -3) * M.Rem, M.Rem / 4);
        string left = KeyNames.Of("rollLeft"), right = KeyNames.Of("rollRight");
        _keys = RichText.Layout(Loc.L($"{left}  oder {right}  Rumpf rollen", $"{left}  or {right}  roll the hull"), 40 * M.Rem, _small);
    }

    public void Refresh()
    {
        On = head.RollCount > 0;
        if (!On) return;
        var same = _count == head.RollCount;
        for (var i = 0; i < head.RollCount && same; i++)
        {
            var (now, old) = (head.Rolls[i], _drawn[i]);
            same = now.Free == old.Free && ReferenceEquals(now.Text, old.Text) && Math.Abs(now.X - old.X) < 0.01 && Math.Abs(now.Y - old.Y) < 0.01;
        }
        if (same) return;
        _count = head.RollCount;
        for (var i = 0; i < _count; i++) _drawn[i] = head.Rolls[i];
        QueueRedraw();
    }

    public override void _Draw()
    {
        float r = M.Rem, u = r / 4;
        var middle = new Vector2(3, -3) * r;
        Pen.Shadow(this, Pen.Spot, -1.2f * M.Edge - 2 * r, -8 * r, 24 * r, 2 * r);
        DrawArc(middle, 9 * u, 0, Mathf.Tau, 64, Style.Faint, M.Line, true);
        DrawPolyline(_hull, Style.Ink, 1.1f, true);
        DrawLine(middle + new Vector2(-3, -0.5f) * u, middle + new Vector2(-4.6f, -3) * u, Style.Ink, 1.1f, true);
        DrawLine(middle + new Vector2(3, -0.5f) * u, middle + new Vector2(4.6f, -3) * u, Style.Ink, 1.1f, true);
        var height = 0.98f * 1.5f * r;
        var y = -3 * r - (_count * height + 0.3f * r + 0.9f * 1.6f * r) / 2;
        for (var i = 0; i < _count; i++, y += height)
        {
            var row = _drawn[i];
            var color = new Color(row.Color);
            var at = middle + new Vector2((float)row.X, -(float)row.Y) * 9 * u;
            DrawCircle(at, 1.7f * u, row.Free ? color : new Color(Style.Shade, 0.8f));
            // Dashed while the hull is in the way.
            if (row.Free) DrawArc(at, 1.7f * u, 0, Mathf.Tau, 20, color, 2, true);
            else for (var k = 0; k < 6; k++) DrawArc(at, 1.7f * u, k * Mathf.Tau / 6, (k + 0.5f) * Mathf.Tau / 6, 4, new Color(color, 0.6f), 2, true);
            DrawRect(new Rect2(7 * r, Mathf.Round(y + (height - 0.5f * r) / 2), 0.5f * r, 0.5f * r), color);
            Pen.Text(this, _text, 8 * r, _text.Baseline(y, height), row.Text, Style.Ink);
        }
        Pen.Lines(this, _small, _keys, 7 * r, y + 0.3f * r, 0.9f * 1.45f * r, M.Line, Style.DimHud);
    }
}
