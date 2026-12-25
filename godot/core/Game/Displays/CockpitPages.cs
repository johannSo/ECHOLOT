using Echolot.Core.Maths;
using Echolot.Core.Ui;

namespace Echolot.Core.Game;

/// <summary>
/// Port of the drawing in the class CockpitScreens of src/entities/cockpitScreens.ts: what the six displays show, drawn on
/// any <see cref="ICanvas"/>. The pages are in the other files of this class, statement by statement.
/// </summary>
/// <remarks>Whoever draws begins a page of <see cref="Size"/>, calls <see cref="Draw"/> and ends the page.</remarks>
public sealed partial class CockpitPages(ICanvas c)
{
    public const int Count = 6;
    private const int W = 640, H = 496, ReceiverW = 640, ReceiverH = 401;

    private static class Ink
    {
        public static readonly Rgba Back = Rgba.Hex("06080a"), White = Rgba.Hex("ede6d6"), Dim = Rgba.Hex("9a9588"), Faint = Rgba.Hex("3b3d3c"), Line = Rgba.Hex("6a6a63"),
            Accent = Rgba.Hex("ff7a33"), Ok = Rgba.Hex("93bd86"), Warn = Rgba.Hex("eaa53c"), Red = Rgba.Hex("ea4a34"), Sky = Rgba.Hex("3f6f8f"), SkyDark = Rgba.Hex("1f4058"),
            Ground = Rgba.Hex("7a5c3e"), GroundDark = Rgba.Hex("46331f"), Cool = Rgba.Hex("8fb7c9"), Well = Rgba.Hex("0d1012");
    }

    private double _time, _beat, _historyT;
    private string _objective = "", _hint = "", _radioWho = "", _radioText = "";
    private string _altitudeRef = "", _bodyId = "";

    /// <summary>Radar height and altitude during the last 30 s, a ring.</summary>
    private readonly (double Radar, double Altitude)[] _history = new (double, double)[120];
    private int _historyCount, _historyAt;

    /// <summary>0 = off … 1 = on; values in between show the self-test.</summary>
    public double Power { get; set; } = 1;

    /// <summary>In units of the page.</summary>
    public static (int Width, int Height) Size(int i) => i < 5 ? (W, H) : (ReceiverW, ReceiverH);

    /// <summary>Seconds between two drawings, as in the browser version.</summary>
    public static DisplayTurns Turns() => new(1 / 14.0, 1 / 5.0, 1 / 5.0, 1 / 12.0, 1 / 4.0, 1 / 14.0);

    /// <summary>True = something new.</summary>
    public bool SetObjective(string text, string hint)
    {
        if (text == _objective && hint == _hint) return false;
        (_objective, _hint) = (text, hint);
        return true;
    }

    public void SetRadio(string who, string text) => (_radioWho, _radioText) = (who, text);

    /// <summary>Clocks and history. Once per frame while somebody can see the displays.</summary>
    public void Step(double dt, ShipTelemetry t)
    {
        _time += dt;
        if (_altitudeRef != t.AltitudeRef || _bodyId != t.Body.Id) _historyCount = 0;
        (_altitudeRef, _bodyId) = (t.AltitudeRef, t.Body.Id);
        _beat += dt * (t.HeartRate / 60);
        _historyT += dt;
        if (_historyT <= 0.25) return;
        _historyT = 0;
        _history[_historyAt] = (t.RadarAlt ?? double.NaN, t.Altitude);
        _historyAt = (_historyAt + 1) % _history.Length;
        _historyCount = Math.Min(_history.Length, _historyCount + 1);
    }

    /// <summary>Entry of the history, 0 = oldest of the last 120; null before the beginning.</summary>
    private (double Radar, double Altitude)? History(int i)
    {
        var back = _history.Length - i;
        return back > _historyCount ? null : _history[(_historyAt - back + 2 * _history.Length) % _history.Length];
    }

    public void Draw(int i, ShipTelemetry t)
    {
        var (width, height) = Size(i);
        c.FillStyle = Ink.Back;
        c.FillRect(0, 0, width, height);
        var k = Power * 1.25 - i * 0.05;
        if (k <= 0.02) return;
        // The glare shield hides the uppermost rim from the pilot's seat: the picture sits a little lower and is smaller.
        if (i < 5)
        {
            var q = i is 2 or 4 ? 0.945 : 0.972;
            c.Translate(width * (1 - q) / 2, height * (1 - q));
            c.Scale(q, q);
        }
        if (k < 1)
        {
            Boot(i, k);
            return;
        }
        switch (i)
        {
            case 0: FlightPage(t); break;
            case 1: NavigationPage(t); break;
            case 2: SystemsPage(t); break;
            case 3: SurfacePage(t); break;
            case 4: MissionPage(t); break;
            default: ReceiverPage(t); break;
        }
    }

    // ---------- Helpers ----------

    private const double Tau = Math.PI * 2, Deg = 180 / Math.PI;

    /// <summary>Warnings are keys (flight.ts), only what is shown gets translated.</summary>
    private static string Warning(string key) => !Loc.En ? key : key switch
    {
        "TREIBSTOFF" => "FUEL", "SINKRATE" => "SINK RATE", "FAHRWERK" => "GEAR", "AUSSENDRUCK" => "EXT PRESSURE", _ => key,
    };

    private void Text(string s, double x, double y, double size, Rgba? color = null, TextAlign align = TextAlign.Left, bool bold = false)
    {
        c.FontSize = size;
        c.FontBold = bold;
        c.FillStyle = color ?? Ink.White;
        c.Align = align;
        c.FillText(s, x, y);
    }

    /// <summary>Text that shrinks to a largest width.</summary>
    private void Fit(string s, double x, double y, double size, double max, Rgba? color = null, TextAlign align = TextAlign.Left, bool bold = false)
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

    private void Line(ReadOnlySpan<double> p, Rgba color, double width = 2)
    {
        c.BeginPath();
        c.MoveTo(p[0], p[1]);
        for (var i = 2; i < p.Length; i += 2) c.LineTo(p[i], p[i + 1]);
        c.StrokeStyle = color;
        c.LineWidth = width;
        c.Stroke();
    }

    private void Box(double x, double y, double w, double h, Rgba color, Rgba? fill = null)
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

    private void Ring(double x, double y, double r, Rgba color, double width)
    {
        c.BeginPath();
        c.Arc(x, y, r, 0, Tau);
        c.StrokeStyle = color;
        c.LineWidth = width;
        c.Stroke();
    }

    private void Dot(double x, double y, double r, Rgba color)
    {
        c.FillStyle = color;
        c.BeginPath();
        c.Arc(x, y, r, 0, Tau);
        c.Fill();
    }

    private void Shape(ReadOnlySpan<double> p, Rgba fill)
    {
        c.FillStyle = fill;
        c.BeginPath();
        for (var i = 0; i < p.Length; i += 2) c.LineTo(p[i], p[i + 1]);
        c.ClosePath();
        c.Fill();
    }

    private void Head(string title, string right, Rgba? color = null)
    {
        Text(title, 14, 21, 21, Ink.Dim);
        Fit(right, W - 14, 21, 21, 360, color ?? Ink.Dim, TextAlign.Right);
        Line([0, 40, W, 40], Ink.Faint);
    }

    /// <summary>Label, below it a value with its unit, right-aligned.</summary>
    private void Value(string label, string value, string unit, double x, double y, double w, double size = 32, Rgba? color = null)
    {
        Text(label, x, y, 19, Ink.Dim);
        Text(unit, x + w, y + size * 0.95 + 4, 19, Ink.Dim, TextAlign.Right);
        var unitWidth = Measure(unit, 19);
        Fit(value, x + w - unitWidth - 8, y + size * 0.95, size, w - unitWidth - 8, color, TextAlign.Right);
    }

    /// <summary>Self-test while the power comes up.</summary>
    private void Boot(int i, double k)
    {
        var (width, height) = Size(i);
        if (k < 0.16)
        {
            c.FillRectVertical(0, 0, width, height, Rgba.Hex("20262a"), Rgba.Hex("101315"));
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
        Box(40, height - 80, width - 80, 18, Ink.Line);
        c.FillStyle = Ink.Accent;
        c.FillRect(43, height - 77, (width - 86) * MathX.Clamp((k - 0.16) / 0.8, 0, 1), 12);
    }
}
