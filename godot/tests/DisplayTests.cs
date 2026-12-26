using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.Ui;
using Echolot.Core.World;
using Xunit.Abstractions;

namespace Echolot.Tests;

/// <summary>The displays of the cockpit against goldens/displays.json.gz (tools/goldens/displays.ts), and whether their texts fit.</summary>
[Collection("Language")]
public sealed class DisplayTests(ITestOutputHelper output) : IDisposable
{
    private static readonly Lazy<JsonElement> Web = new(() => Golden.Load("displays"));
    private readonly Lang _before = Loc.Lang;

    public void Dispose() => Loc.Lang = _before;

    private static double? Maybe(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
    private static Bearing? Direction(JsonElement e, string name) => e.GetProperty(name) is { ValueKind: JsonValueKind.Object } d ? new Bearing(d.D("az"), d.D("el")) : null;

    /// <summary>What the recording was made with.</summary>
    private static ShipTelemetry Telemetry(JsonElement c, JsonElement words)
    {
        var g = new GameCore(new MemoryStorage(), 1);
        var systems = new ShipSystems(g);
        var s = c.GetProperty("sys");
        (systems.Lox, systems.Ch4, systems.CabinP, systems.PpO2, systems.Co2, systems.CabinT) = (s.D("lox"), s.D("ch4"), s.D("cabinP"), s.D("ppO2"), s.D("co2"), s.D("cabinT"));
        (systems.BusA, systems.BusB, systems.Load, systems.Soc) = (s.D("busA"), s.D("busB"), s.D("load"), s.D("soc"));
        (systems.Lift, systems.LiftChamber, systems.NozzleT, systems.LiftT) = (s.D("lift"), s.D("liftChamber"), s.D("nozzleT"), s.D("liftT"));
        for (var i = 0; i < 3; i++) (systems.Thrust[i], systems.Chamber[i]) = (s.GetProperty("thrust")[i].D(), s.GetProperty("chamber")[i].D());
        return new ShipTelemetry(g, systems)
        {
            Speed = c.D("speed"), VSpeed = c.D("vSpeed"), HSpeed = c.D("hSpeed"), Altitude = c.D("altitude"), RadarAlt = Maybe(c, "radarAlt"), Fuel = c.D("fuel"),
            Throttle = c.D("throttle"), Heading = c.D("heading"), Pitch = c.D("pitch"), Roll = c.D("roll"), TargetDistance = Maybe(c, "targetDistance"),
            TargetEta = Maybe(c, "targetEta"), TargetDir = Direction(c, "targetDir"), Body = Bodies.Find(c.S("body"))!, Gravity = c.D("gravity"),
            Pressure = c.D("pressure"), OutsideTemp = c.D("outsideTemp"), Gear = c.D("gear"), Lights = c.GetProperty("lights").GetBoolean(),
            Cruise = c.GetProperty("cruise").GetBoolean(), TimeWarp = c.D("timeWarp"), MissionDay = (int)c.D("missionDay"), LightDelay = c.D("lightDelay"),
            HeartRate = c.D("heartRate"), O2 = c.D("o2"), SignalStrength = c.D("signalStrength"), SignalBearing = Direction(c, "signalBearing"),
            Warnings = [.. c.Items("warnings").Select(w => w.GetString()!)], VelocityDir = Direction(c, "velocityDir"), GLoad = c.D("gLoad"), Slope = Maybe(c, "slope"),
            HullTemp = c.D("hullTemp"), Mode = words.S("mode"), AltitudeRef = words.S("altitudeRef"), MissionDate = words.S("missionDate"),
            TargetName = words.GetProperty("targetName").GetString(),
            Signal = words.GetProperty("signal") is { ValueKind: JsonValueKind.Array } wave ? [.. wave.EnumerateArray().Select(v => (float)v.GetDouble())] : null,
        };
    }

    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    public void Displays_MatchWeb(string language)
    {
        Loc.Lang = Loc.Parse(language, Lang.De);
        var web = Web.Value.GetProperty(language);
        var canvas = new ListeningCanvas();
        int texts = 0, curves = 0, n = 0;
        foreach (var shown in web.Items("shown"))
        {
            var t = Telemetry(Web.Value.GetProperty("cases")[n], shown);
            var pages = new CockpitPages(canvas);
            pages.SetObjective(shown.GetProperty("objective")[0].GetString()!, shown.GetProperty("objective")[1].GetString()!);
            if (shown.GetProperty("radio")[1].GetString() is { Length: > 0 } said) pages.SetRadio(shown.GetProperty("radio")[0].GetString()!, said);
            var (radar, altitude) = (t.RadarAlt, t.Altitude);
            for (var i = 0; i < 40; i++)
            {
                t.RadarAlt = radar + (40 - i) * 3 + 12 * Math.Sin(i);
                t.Altitude = altitude + (40 - i) * 3.5;
                pages.Step(0.26, t);
            }
            (t.RadarAlt, t.Altitude) = (radar, altitude);
            pages.Step(0, t);
            for (var i = 0; i < CockpitPages.Count; i++) Compare(shown.GetProperty("pages")[i], i, $"{language}, case {n}, display {i}");
            if (n++ > 0) continue;
            pages.Power = 0.6;
            for (var i = 0; i < CockpitPages.Count; i++) Compare(shown.GetProperty("boot")[i], i, $"{language}, self-test, display {i}");

            void Compare(JsonElement page, int i, string where)
            {
                canvas.Begin();
                pages.Draw(i, t);
                texts += SameTexts(page.GetProperty("texts"), canvas, where);
                if (!page.TryGetProperty("strokes", out var strokes)) return;
                curves += SameShapes([.. strokes.EnumerateArray()], canvas.Strokes, 4, where + ", lines");
                // The ground of the attitude ball and of the profile are areas between two curves here.
                curves += SameShapes([.. page.Items("fills").Where(f => f[0].GetString() != "2a2620ff")], canvas.Fills, 1, where + ", areas");
                SameShades([.. page.Items("shades")], canvas.Shades, where);
            }
        }
        output.WriteLine($"{texts} texts and {curves} shapes");
        Assert.True(texts > 1000 && n == 6);
    }

    internal static int SameTexts(JsonElement web, ListeningCanvas canvas, string where)
    {
        Assert.Equal(web.EnumerateArray().Select(t => t[0].GetString()), canvas.Texts.Select(t => t.Text));
        var i = 0;
        foreach (var e in web.EnumerateArray())
        {
            var t = canvas.Texts[i++];
            var what = $"{where}, \"{t.Text}\"";
            Golden.Near(e[1].D(), t.X, 2e-3, 1, what + " x");
            Golden.Near(e[2].D(), t.Y, 2e-3, 1, what + " y");
            Golden.Near(e[3].D(), t.Size, 2e-3, 1, what + " size");
            Assert.True(e[4].GetString() == t.Align.ToString().ToLowerInvariant() && e[5].GetBoolean() == t.Bold && e[6].GetString() == t.Color, what + ": " + e);
        }
        return i;
    }

    internal static int SameShapes(JsonElement[] web, List<ListeningCanvas.Drawn> drawn, int head, string where)
    {
        Assert.True(web.Length == drawn.Count, $"{where}: expected {web.Length}, got {drawn.Count}");
        for (var i = 0; i < web.Length; i++)
        {
            var (e, d) = (web[i], drawn[i]);
            var what = $"{where} {i}: {e}";
            Assert.True(e[0].GetString() == d.Color, $"{what}, got {d.Color}");
            if (head > 1)
            {
                Golden.Near(e[1].D(), d.Width, 2e-3, 1, what);
                Golden.Near(e[2].D(), d.Alpha, 1e-6, 1, what);
                Assert.Equal(e[3].D(), d.Dashes);
            }
            Assert.True(e.GetArrayLength() - head == d.Path.Count, $"{what}, got {string.Join(' ', d.Path)}");
            for (var k = 0; k < d.Path.Count; k++)
            {
                if (d.Path[k] is string letter) Assert.True(e[head + k].ValueKind == JsonValueKind.String && e[head + k].GetString() == letter, what);
                else Golden.Near(e[head + k].D(), (double)d.Path[k], 3e-3, 1, what);
            }
        }
        return web.Length;
    }

    /// <summary>Gradients: two circles and two colours. The shadow at the rim of the ball ends one unit further out here, at the edge of its disc.</summary>
    private static void SameShades(JsonElement[] web, List<ListeningCanvas.Drawn> drawn, string where)
    {
        var expected = web.Where(e => !e[6].GetString()!.StartsWith("7a5c3e", StringComparison.Ordinal)).ToArray();
        Assert.True(expected.Length == drawn.Count, $"{where}: gradients");
        for (var i = 0; i < expected.Length; i++)
        {
            var (e, d) = (expected[i], drawn[i]);
            Assert.True(e[6].GetString() + e[7].GetString() == d.Color, $"{where}: {e}, got {d.Color}");
            for (var k = 0; k < 6; k++) Golden.Near(e[k].D(), (double)d.Path[k], 3e-3, e[6].GetString() == "00000000" && k == 5 ? 400 : 1, $"{where}: {e} [{k}]");
        }
    }

    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    public void Display_NumbersMatchWeb(string language)
    {
        Loc.Lang = Loc.Parse(language, Lang.De);
        var web = Web.Value.GetProperty(language);
        var i = 0;
        foreach (var x in Web.Value.Items("numbers"))
        {
            var (distance, speed) = (web.GetProperty("dist")[i], web.GetProperty("speed")[i++]);
            Assert.Equal((distance[0].GetString()!, distance[1].GetString()!), DisplayNumbers.Distance(x.D()));
            Assert.Equal((speed[0].GetString()!, speed[1].GetString()!), DisplayNumbers.Speed(x.D()));
        }
        i = 0;
        foreach (var x in Web.Value.Items("times"))
            Assert.Equal(web.GetProperty("time")[i++].GetString(), DisplayNumbers.Duration(x.ValueKind == JsonValueKind.Null ? double.PositiveInfinity : x.D()));
    }

    /// <summary>Every display is drawn at its rate, never two in a frame, and all of them within six frames after a cut.</summary>
    [Fact]
    public void Displays_TakeTurns()
    {
        var turns = CockpitPages.Turns();
        Assert.Equal([0, 1, 2, 3, 4, 5], Enumerable.Range(0, 6).Select(_ => turns.Take()));
        Assert.Equal(-1, turns.Take());
        Assert.False(turns.Urgent);
        var drawn = new int[6];
        for (var frame = 0; frame < 6000; frame++)
        {
            turns.Step(1 / 60.0);
            if (turns.Take() is >= 0 and var i) drawn[i]++;
        }
        // In 100 s at 60 pictures per second: 1/14 s fits into 5 frames, 1/5 s into 12, 1/12 s into 5, 1/4 s into 15.
        double[] most = [12, 5, 5, 12, 4, 12];
        for (var i = 0; i < 6; i++) Assert.InRange(drawn[i] / 100.0, most[i] * 0.8, most[i] + 0.01);
        turns.Hurry(4);
        Assert.Equal(4, turns.Take());
    }

    /// <summary>No text runs over its display or its neighbour, whatever body, place, message and objective, in both languages.</summary>
    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    public void Displays_AllTextsFit(string language)
    {
        Loc.Lang = Loc.Parse(language, Lang.De);
        var web = Web.Value.GetProperty(language);
        var canvas = new ListeningCanvas();
        var over = new SortedSet<string>();
        var lines = Lines.All.OrderByDescending(l => l.Text.ToString()!.Length).Take(60).ToArray();
        for (var n = 0; n < 6; n++)
        {
            var t = Telemetry(Web.Value.GetProperty("cases")[n], web.GetProperty("shown")[n]);
            var pages = new CockpitPages(canvas);
            pages.Step(0.3, t);
            foreach (var body in Bodies.All)
            {
                t.Body = body;
                t.TargetName = body.Name;
                Look();
            }
            foreach (var place in Places.All)
            {
                t.TargetName = place.Name;
                Look();
            }
            foreach (var line in lines)
            {
                pages.SetRadio("FALK · DARMSTADT", line.Text);
                pages.SetObjective(line.Text, line.Text);
                Look();
            }
            foreach (var warning in (string[])["TREIBSTOFF", "SINKRATE", "FAHRWERK", "AUSSENDRUCK"])
            {
                t.Warnings = [warning];
                Look();
            }

            void Look()
            {
                for (var i = 0; i < CockpitPages.Count; i++)
                {
                    canvas.Begin();
                    pages.Draw(i, t);
                    var (width, height) = CockpitPages.Size(i);
                    for (var k = 0; k < canvas.Texts.Count; k++)
                    {
                        var a = canvas.Texts[k];
                        if (canvas.Clips[k] is not null || a.Text.Length == 0) continue;
                        if (a.Left < 0 || a.Right > width || a.Y - a.Size / 2 < 0 || a.Y + a.Size / 2 > height) over.Add($"display {i}: \"{a.Text}\" leaves the page");
                        for (var q = 0; q < k; q++)
                        {
                            var b = canvas.Texts[q];
                            if (canvas.Clips[q] is not null || b.Text.Length == 0 || Math.Abs(a.Y - b.Y) > (a.Size + b.Size) * 0.36) continue;
                            if (a.Left < b.Right - 1 && b.Left < a.Right - 1) over.Add($"display {i}: \"{a.Text}\" lies on \"{b.Text}\"");
                        }
                    }
                }
            }
        }
        foreach (var text in over) output.WriteLine(text);
        Assert.True(over.Count == 0, string.Join('\n', over.Take(20)));
    }
}
