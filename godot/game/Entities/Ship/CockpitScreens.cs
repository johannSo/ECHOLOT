using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Ship;

/// <summary>
/// Port of CockpitScreens in src/entities/cockpitScreens.ts: the six displays. All share one <see cref="Canvas2D"/>, so at
/// most one is drawn per frame and there is never a long one; a display whose picture did not change is not drawn at all.
/// The pages are in CockpitScreens.Pages.cs.
/// </summary>
public sealed partial class CockpitScreens
{
    private const int W = 640, H = 496, ReceiverW = 640, ReceiverH = 401;

    private static class Ink
    {
        public static readonly Color Back = new("06080a"), White = new("ede6d6"), Dim = new("9a9588"), Faint = new("3b3d3c"), Line = new("6a6a63"),
            Accent = new("ff7a33"), Ok = new("93bd86"), Warn = new("eaa53c"), Red = new("ea4a34"), Sky = new("3f6f8f"), SkyDark = new("1f4058"),
            Ground = new("7a5c3e"), GroundDark = new("46331f"), Cool = new("8fb7c9"), Well = new("0d1012");
    }

    private sealed class Page(int width, int height, double every, Action<ShipTelemetry> draw)
    {
        public readonly int Width = width, Height = height;
        /// <summary>Seconds between two drawings, as in the browser version.</summary>
        public readonly double Every = every;
        public readonly Action<ShipTelemetry> Draw = draw;
        public MipPicture Picture = null!;
        public double Age = every;
        public ulong Fingerprint;
    }

    private readonly Canvas2D c;
    private readonly double _scale;
    private readonly Page[] _pages;
    private double _time, _beat, _historyT;
    private int _next;
    /// <summary>Display that Godot has drawn in the last frame and that has to be copied now, or −1.</summary>
    private int _drawn = -1;
    /// <summary>Displays that are due at once, whatever their age (first look, after a long time outside).</summary>
    private int _urgent;
    private string _objective = "", _hint = "", _radioWho = "", _radioText = "";
    private string _altitudeRef = "", _bodyId = "";

    /// <summary>Radar height and altitude during the last 30 s, a ring.</summary>
    private readonly (double Radar, double Altitude)[] _history = new (double, double)[120];
    private int _historyCount, _historyAt;

    /// <summary>0 = off … 1 = on; values in between show the self-test.</summary>
    public double Power { get; set; } = 1;
    /// <summary>All displays show something current.</summary>
    public bool Settled => _urgent == 0 && _drawn < 0;
    /// <summary>For tests: pages laid out so far, and how many of them had changed and were drawn by Godot.</summary>
    public int Layouts { get; private set; }
    public int Drawings { get; private set; }

    /// <param name="parent">Carries the viewport.</param>
    /// <param name="scale">Pixels per unit: 1 → 640 pixels.</param>
    public CockpitScreens(Node parent, double scale)
    {
        _scale = scale;
        c = new Canvas2D(parent, new Vector2I((int)Math.Round(W * scale), (int)Math.Round(H * scale)), "b612-mono-latin-400-normal.woff2");
        _pages =
        [
            new Page(W, H, 1 / 14.0, FlightPage), new Page(W, H, 1 / 5.0, NavigationPage), new Page(W, H, 1 / 5.0, SystemsPage),
            new Page(W, H, 1 / 12.0, SurfacePage), new Page(W, H, 1 / 4.0, MissionPage), new Page(ReceiverW, ReceiverH, 1 / 14.0, ReceiverPage),
        ];
        foreach (var page in _pages) page.Picture = new MipPicture((int)Math.Round(page.Width * scale), (int)Math.Round(page.Height * scale));
        Refresh();
    }

    public Texture2D Picture(int i) => _pages[i].Picture.Texture;

    public void SetObjective(string text, string hint)
    {
        if (text == _objective && hint == _hint) return;
        (_objective, _hint) = (text, hint);
        _pages[4].Age = 9;
    }

    public void SetRadio(string who, string text)
    {
        (_radioWho, _radioText) = (who, text);
        _pages[4].Age = 9;
    }

    /// <summary>Every display as soon as possible: one per frame.</summary>
    public void Refresh() => _urgent = (1 << _pages.Length) - 1;

    /// <summary>Once per frame while somebody can see them.</summary>
    public void Update(double dt, ShipTelemetry t)
    {
        _time += dt;
        if (_altitudeRef != t.AltitudeRef || _bodyId != t.Body.Id) _historyCount = 0;
        (_altitudeRef, _bodyId) = (t.AltitudeRef, t.Body.Id);
        _beat += dt * (t.HeartRate / 60);
        _historyT += dt;
        if (_historyT > 0.25)
        {
            _historyT = 0;
            _history[_historyAt] = (t.RadarAlt ?? double.NaN, t.Altitude);
            _historyAt = (_historyAt + 1) % _history.Length;
            _historyCount = Math.Min(_history.Length, _historyCount + 1);
        }

        foreach (var page in _pages) page.Age += dt;
        if (_drawn >= 0)
        {
            // All displays share one canvas: the next one waits until this one has been drawn and copied.
            if (!c.Drawn) return;
            _pages[_drawn].Picture.TakeFrom(c.Picture);
            _drawn = -1;
        }
        var best = -1;
        double over = 1;
        for (var k = 0; k < _pages.Length; k++)
        {
            var i = (_next + k) % _pages.Length;
            var overdue = (_urgent & (1 << i)) != 0 ? 1e6 : _pages[i].Age / _pages[i].Every;
            if (overdue < over || (best >= 0 && overdue == over)) continue;
            over = overdue;
            best = i;
        }
        if (best < 0) return;
        _next = best + 1;
        _urgent &= ~(1 << best);
        if (!Paint(best, t)) return;
        _drawn = best;
        Drawings++;
    }

    /// <summary>Entry of the history, 0 = oldest of the last 120; null before the beginning.</summary>
    private (double Radar, double Altitude)? History(int i)
    {
        var back = _history.Length - i;
        return back > _historyCount ? null : _history[(_historyAt - back + 2 * _history.Length) % _history.Length];
    }

    private bool Paint(int i, ShipTelemetry t)
    {
        var page = _pages[i];
        page.Age = 0;
        Layouts++;
        c.Begin(_scale);
        c.FillStyle = Ink.Back;
        c.FillRect(0, 0, page.Width, page.Height);
        var k = Power * 1.25 - i * 0.05;
        if (k > 0.02)
        {
            // The glare shield hides the uppermost rim from the pilot's seat: the picture sits a little lower and is smaller.
            if (i < 5)
            {
                var q = i is 2 or 4 ? 0.945 : 0.972;
                c.Translate(page.Width * (1 - q) / 2, page.Height * (1 - q));
                c.Scale(q, q);
            }
            if (k < 1) Boot(page, i, k);
            else page.Draw(t);
        }
        return c.End(ref page.Fingerprint);
    }

    // ---------- Helpers ----------

    private const double Tau = Math.PI * 2, Deg = 180 / Math.PI;

    /// <summary>Number in the format of the language; "−0" becomes "0", no number becomes a dash.</summary>
    private static string Num(double x, int decimals = 0)
    {
        if (!double.IsFinite(x)) return "––";
        var text = Loc.Dec(x, decimals);
        if (!text.StartsWith('-')) return text;
        foreach (var sign in text) if (sign is >= '1' and <= '9') return "−" + text[1..];
        return text[1..];
    }

    private static string Thousands(double x)
    {
        var text = Num(MathX.Round(x));
        var digits = text.StartsWith('−') ? text.Length - 1 : text.Length;
        if (digits <= 3 || !double.IsFinite(x)) return text;
        for (var at = text.Length - 3; at > text.Length - digits; at -= 3) text = text.Insert(at, Loc.L("\u2009", ","));
        return text;
    }

    private static (string Value, string Unit) Distance(double m)
    {
        var a = Math.Abs(m);
        if (a < 1e4) return (Thousands(m), "m");
        if (a < 1e5) return (Num(m / 1e3, 1), "km");
        if (a < 1e9) return (Thousands(m / 1e3), "km");
        return a < 7.5e10 ? (Num(m / 1e9, 2), Loc.L("Mio km", "M km")) : (Num(m / 1.495978707e11, 3), Loc.L("AE", "AU"));
    }

    private static (string Value, string Unit) Velocity(double v)
    {
        var a = Math.Abs(v);
        if (a < 100) return (Num(v, 1), "m/s");
        if (a < 1e4) return (Num(v), "m/s");
        return (a < 1e6 ? Num(v / 1e3, 2) : Thousands(v / 1e3), "km/s");
    }

    private static string Duration(double s)
    {
        if (!double.IsFinite(s) || s < 0) return "––";
        if (s >= 2 * 86400) return $"{Num(s / 86400, 1)} d";
        int h = (int)(s / 3600), m = (int)(s % 3600 / 60), rest = (int)(s % 60);
        return h > 0 ? $"{h:00}:{m:00}:{rest:00}" : $"{m:00}:{rest:00}";
    }

    private static string Percent => Loc.L(" %", "%");

    /// <summary>Warnings are keys (flight.ts), only what is shown gets translated.</summary>
    private static string Warning(string key) => !Loc.En ? key : key switch
    {
        "TREIBSTOFF" => "FUEL", "SINKRATE" => "SINK RATE", "FAHRWERK" => "GEAR", "AUSSENDRUCK" => "EXT PRESSURE", _ => key,
    };

    private void Text(string s, double x, double y, double size, Color? color = null, TextAlign align = TextAlign.Left, bool bold = false)
    {
        c.FontSize = size;
        c.FontBold = bold;
        c.FillStyle = color ?? Ink.White;
        c.Align = align;
        c.FillText(s, x, y);
    }

    /// <summary>Text that shrinks to a largest width.</summary>
    private void Fit(string s, double x, double y, double size, double max, Color? color = null, TextAlign align = TextAlign.Left, bool bold = false)
    {
        var w = Measure(s, size, bold);
        Text(s, x, y, w > max ? size * max / w : size, color, align, bold);
    }

    private double Measure(string s, double size, bool bold = false)
    {
        c.FontSize = size;
        c.FontBold = bold;
        return c.MeasureText(s);
    }

    private void Line(ReadOnlySpan<double> p, Color color, double width = 2)
    {
        c.BeginPath();
        c.MoveTo(p[0], p[1]);
        for (var i = 2; i < p.Length; i += 2) c.LineTo(p[i], p[i + 1]);
        c.StrokeStyle = color;
        c.LineWidth = width;
        c.Stroke();
    }

    private void Box(double x, double y, double w, double h, Color color, Color? fill = null)
    {
        if (fill is { } inner)
        {
            c.FillStyle = inner;
            c.FillRect(x, y, w, h);
        }
        c.StrokeStyle = color;
        c.LineWidth = 2;
        c.StrokeRect(x, y, w, h);
    }

    private void Ring(double x, double y, double r, Color color, double width)
    {
        c.BeginPath();
        c.Arc(x, y, r, 0, Tau);
        c.StrokeStyle = color;
        c.LineWidth = width;
        c.Stroke();
    }

    private void Dot(double x, double y, double r, Color color)
    {
        c.FillStyle = color;
        c.BeginPath();
        c.Arc(x, y, r, 0, Tau);
        c.Fill();
    }

    private void Shape(ReadOnlySpan<double> p, Color fill)
    {
        c.FillStyle = fill;
        c.BeginPath();
        for (var i = 0; i < p.Length; i += 2) c.LineTo(p[i], p[i + 1]);
        c.ClosePath();
        c.Fill();
    }

    private void Head(string title, string right, Color? color = null)
    {
        Text(title, 14, 21, 21, Ink.Dim);
        Fit(right, W - 14, 21, 21, 360, color ?? Ink.Dim, TextAlign.Right);
        Line([0, 40, W, 40], Ink.Faint);
    }

    /// <summary>Label, below it a value with its unit, right-aligned.</summary>
    private void Value(string label, string value, string unit, double x, double y, double w, double size = 32, Color? color = null)
    {
        Text(label, x, y, 19, Ink.Dim);
        Text(unit, x + w, y + size * 0.95 + 4, 19, Ink.Dim, TextAlign.Right);
        var unitWidth = Measure(unit, 19);
        Fit(value, x + w - unitWidth - 8, y + size * 0.95, size, w - unitWidth - 8, color, TextAlign.Right);
    }

    private void Boot(Page page, int i, double k)
    {
        if (k < 0.16)
        {
            c.FillRectVertical(0, 0, page.Width, page.Height, new Color("20262a"), new Color("101315"));
            return;
        }
        var name = i switch
        {
            0 => Loc.L("FLUGLAGE", "ATTITUDE"), 1 => "NAVIGATION", 2 => Loc.L("BORDSYSTEME", "SYSTEMS"),
            3 => Loc.L("OBERFLÄCHE", "SURFACE"), 4 => "MISSION", _ => Loc.L("EMPFÄNGER", "RECEIVER"),
        };
        ReadOnlySpan<string> lines =
        [
            $"{Loc.L("MFA", "MFD")}-{i + 1}  {name}", Loc.L("SPEICHER ........ OK", "MEMORY .......... OK"), "BUS A / BUS B ... OK",
            Loc.L("SENSOREN ........ OK", "SENSORS ......... OK"), Loc.L("UHR SYNCHRON .... OK", "CLOCK SYNC ...... OK"),
        ];
        for (var q = 0; q < Math.Min((int)(k * 7), lines.Length); q++) Text(lines[q], 40, 90 + q * 42, 26, q > 0 ? Ink.Dim : Ink.White);
        Box(40, page.Height - 80, page.Width - 80, 18, Ink.Line);
        c.FillStyle = Ink.Accent;
        c.FillRect(43, page.Height - 77, (page.Width - 86) * MathX.Clamp((k - 0.16) / 0.8, 0, 1), 12);
    }
}
