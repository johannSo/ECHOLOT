using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Ui;
using Echolot.Core.World;
using Xunit.Abstractions;
using static Echolot.Tests.Golden;

namespace Echolot.Tests;

/// <summary>Logic of the interface. The reference in goldens/ui.json comes from the classes of src/ui themselves.</summary>
[Collection("Language")]
public class UiTests : IDisposable
{
    private static readonly JsonElement Data = Load("ui");
    private readonly ITestOutputHelper _output;

    public UiTests(ITestOutputHelper output)
    {
        _output = output;
        Loc.Lang = Lang.De;
    }

    public void Dispose() => Loc.Lang = Lang.De;

    // ---------- Texts ----------

    private delegate string Writer(ref CharWriter w, double v);

    private static string Joined(Writer write, double v)
    {
        var w = new CharWriter(stackalloc char[64]);
        var unit = write(ref w, v);
        return w.Text.ToString() + "|" + unit;
    }

    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    public void Formats_MatchWeb(string lang)
    {
        Loc.Lang = Loc.Parse(lang, Lang.De);
        var data = Data.GetProperty(lang);
        foreach (var r in data.Items("num")) Assert.Equal(r[2].GetString(), Fmt.Number(r[0].D(), r[1].GetInt32()));
        foreach (var r in data.Items("dist")) Assert.Equal($"{r[1]}|{r[2]}", Joined(Fmt.Dist, r[0].D()));
        foreach (var r in data.Items("speed")) Assert.Equal($"{r[1]}|{r[2]}", Joined(Fmt.Speed, r[0].D()));
        foreach (var r in data.Items("press")) Assert.Equal($"{r[1]}|", Joined((ref CharWriter w, double v) => { Fmt.Pressure(ref w, v); return ""; }, r[0].D()));
        foreach (var r in data.Items("temp")) Assert.Equal($"{r[1]}|", Joined((ref CharWriter w, double v) => { Fmt.Temp(ref w, v); return ""; }, r[0].D()));
        foreach (var r in data.Items("date"))
        {
            Assert.Equal(r[1].GetInt32(), Fmt.Day(r[0].D()));
            Assert.Equal(r[2].GetString(), Fmt.Date(r[0].D()));
        }
    }

    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    public void SubtitlePages_MatchWeb(string lang)
    {
        var count = 0;
        foreach (var r in Data.GetProperty(lang).Items("pages"))
        {
            var pages = RichText.Pages(r.S("t"), r.GetProperty("max").GetInt32());
            Assert.Equal(r.Items("out").Select(p => p.GetString()), pages);
            count++;
        }
        Assert.True(count > 500);
    }

    [Fact]
    public void SubtitlePages_WordLongerThanAPage_IsCut() => Assert.All(RichText.Pages(new string('a', 250), 44), p => Assert.True(p.Length <= 44));

    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    public void KeysInText_MatchWeb(string lang)
    {
        Loc.Lang = Loc.Parse(lang, Lang.De);
        foreach (var r in Data.GetProperty(lang).Items("rich"))
        {
            // The browser puts key and next word into one element, here the word stays part of the text after the key.
            var expected = string.Concat(r.Items("out").Select(p => p.ValueKind == JsonValueKind.String ? p.GetString() : $"[{p.GetProperty("kids")[0].GetProperty("kids")[0]}]" + p.GetProperty("kids")[1].GetString()![1..]));
            Assert.Equal(expected, string.Concat(RichText.Parse(r.S("t")).Select(p => p.Key ? $"[{p.Text}]" : p.Text)));
        }
    }

    /// <summary>Every letter 10 wide, a key 30.</summary>
    private sealed class TenWide : ITextMeasure
    {
        public double Text(string text) => text.Length * 10;
        public double Key(string name) => 30;
    }

    private static string Plain(FlowLine line) => string.Concat(line.Runs.Select(r => r.Key ? $"[{r.Text}]" : r.Text));

    [Fact]
    public void Lines_BreakAtSpaces_KeyStaysWithItsWord()
    {
        var lines = RichText.Layout("Danach T  Reiseflug wählen", 200, new TenWide());
        Assert.Equal(["Danach[T]\u00a0Reiseflug", "wählen"], lines.Select(Plain));
        Assert.Equal([0, 70, 100], lines[0].Runs.Select(r => r.X));
        lines = RichText.Layout("Danach T  Reiseflug wählen", 190, new TenWide());
        Assert.Equal(["Danach", "[T]\u00a0Reiseflug", "wählen"], lines.Select(Plain));
    }

    [Fact]
    public void Lines_Balanced_AreAsFewAndAboutTheSameLength()
    {
        const string text = "aaaa bbbb cccc dddd eeee ffff gg";
        Assert.Equal(["aaaa bbbb cccc dddd eeee ffff", "gg"], RichText.Layout(text, 290, new TenWide()).Select(Plain));
        Assert.Equal(["aaaa bbbb cccc", "dddd eeee ffff gg"], RichText.Layout(text, 290, new TenWide(), balanced: true).Select(Plain));
    }

    // ---------- Markers ----------

    [Fact]
    public void TagStack_MatchesWeb()
    {
        var stack = new TagStack();
        foreach (var r in Data.Items("stack"))
        {
            var tags = r.Items("in").Select(t => new Tag { X = t[0].D(), Y = t[1].D(), W = t[2].D(), H = t[3].D(), Gap = t[4].D() }).ToList();
            stack.Arrange(tags, 6.4, -360, 192);
            foreach (var (e, t) in r.Items("out").Zip(tags))
            {
                Near(e[0].D(), t.X);
                Near(e[1].D(), t.Y);
                Near(e[2].D(), t.Up, 1e-9);
            }
        }
    }

    private static string EdgeName(MarkerEdge e) => e switch { MarkerEdge.Left => "edge l", MarkerEdge.Right => "edge r", MarkerEdge.Top => "edge t", MarkerEdge.Bottom => "edge b", _ => "" };

    private static DVec3? Point(JsonElement e) => e.ValueKind == JsonValueKind.Array ? e.V() : null;

    /// <summary>Everything of a recorded scene, ready to be asked for its markers.</summary>
    private static (GameCore Game, Markers Markers) Scene(JsonElement s)
    {
        var g = new GameCore(new MemoryStorage(), 1);
        if (s.S("body") != "earth") g.World.SetRef(s.S("body"));
        g.Add(new Flight(g)).Cam = s.S("cam");
        g.SetMode(s.S("mode"));
        var view = s.GetProperty("view");
        (g.View.Pos, g.View.Quat, g.View.Fov) = (view.V("pos"), view.Q("quat"), view.D("fov"));
        var ship = s.GetProperty("ship");
        (g.Ship.Pos, g.Ship.Vel, g.Ship.Speed, g.Ship.Alt) = (ship.V("pos"), ship.V("vel"), ship.D("speed"), ship.D("alt"));
        g.Ship.Landed = ship.GetProperty("landed").GetBoolean();
        var nav = s.GetProperty("nav") is { ValueKind: JsonValueKind.Object } n ? new TravelTarget(n.S("body"), n.TryGetProperty("place", out var p) ? p.GetString() : null) : null;
        var use = Point(s.GetProperty("use"));
        var listener = s.GetProperty("receiver").GetBoolean();
        var markers = new Markers(g, new HudSources
        {
            Nav = () => nav,
            Using = () => use,
            Listener = new ListenerSource { Shown = () => listener, Level = () => 0.5, Wave = new float[256] },
        });
        foreach (var d in s.Items("defs"))
        {
            DVec3? pos = d.V("pos");
            markers.Set(d.S("id"), new MarkerDef(() => pos, d.S("label"), d.S("kind"), d.D("minDist"), d.TryGetProperty("edge", out _) ? true : null, d.GetProperty("bare").GetBoolean()));
        }
        return (g, markers);
    }

    [Fact]
    public void Markers_MatchWeb()
    {
        int compared = 0, held = 0, prograde = 0;
        var worst = 0.0;
        foreach (var (s, index) in Data.Items("markers").Select((s, i) => (s, i)))
        {
            var (_, markers) = Scene(s);
            var frames = s.Items("frames").ToArray();
            for (var f = 0; f < 8; f++)
            {
                markers.Update(s.D("w"), s.D("h"), s.D("rem"), s.GetProperty("talking").GetBoolean());
                if (f is not (0 or 7)) continue;
                var expected = frames[f == 0 ? 0 : 1];
                var nodes = expected.GetProperty("nodes").EnumerateObject().ToDictionary(n => n.Name, n => n.Value);
                var shown = markers.Views.Where(v => v.Opacity > 0).ToDictionary(v => v.Key);
                Assert.True(nodes.Keys.Order().SequenceEqual(shown.Keys.Order()), $"scene {index}: {string.Join(' ', nodes.Keys)} / {string.Join(' ', shown.Keys)}");
                foreach (var (key, e) in nodes)
                {
                    var v = shown[key];
                    var what = $"scene {index} {key}";
                    var at = e.Items("at").Select(x => x.D()).ToArray();
                    // The browser version rounds to a tenth of a pixel; far outside the picture that is still exact enough.
                    worst = Math.Max(worst, Math.Max(Math.Abs(at[0] - v.X), Math.Abs(at[1] - v.Y)));
                    Near(at[0], v.X, 1e-7, 0.051 / 1e-7, what);
                    Near(at[1], v.Y, 1e-7, 0.051 / 1e-7, what);
                    Near(e.D("op"), v.Opacity, 1e-9, 1, what);
                    Near(e.D("up"), v.Up, 1e-9, 1, what);
                    Near(e.D("r"), v.Radius, 1e-9, 1, what);
                    Near(e.D("turn"), v.Edge == MarkerEdge.None ? 0 : v.Turn, 1e-6, 1, what);
                    Assert.True(e.S("edge") == EdgeName(v.Edge), what);
                    Assert.True(e.S("name") == v.Name && e.S("dist") == v.Distance.Text, $"{what}: {e.S("dist")} / {v.Distance.Text}");
                    Assert.True(e.GetProperty("quiet").GetBoolean() == v.Quiet, what);
                    if (v.Kind == "body") Assert.True(e.GetProperty("target").GetBoolean() == v.Target, what);
                    compared++;
                    if (v.Edge != MarkerEdge.None) held++;
                }
                var pro = expected.GetProperty("pro");
                Assert.True(pro.ValueKind == JsonValueKind.Array == markers.ProgradeOn, $"scene {index} direction of flight");
                if (!markers.ProgradeOn) continue;
                prograde++;
                Near(pro[0].D(), markers.ProgradeX, 1e-7, 0.051 / 1e-7);
                Near(pro[1].D(), markers.ProgradeY, 1e-7, 0.051 / 1e-7);
            }
        }
        _output.WriteLine($"{compared} markers, {held} of them at the edge, {prograde} × direction of flight; largest deviation {worst:F3} px");
        Assert.True(compared > 900 && held > 300 && prograde > 30);
    }

    [Fact]
    public void Gauge_MatchesWeb()
    {
        int free = 0, held = 0;
        foreach (var (s, index) in Data.Items("gauges").Select((s, i) => (s, i)))
        {
            var g = new GameCore(new MemoryStorage(), 1);
            g.World.SetRef("moon");
            g.SetMode("eva");
            var view = s.GetProperty("view");
            (g.View.Pos, g.View.Quat, g.View.Fov) = (view.V("pos"), view.Q("quat"), view.D("fov"));
            var e = s.GetProperty("gauge");
            var gauge = new MarkerGauge(e.D("p"), e.GetProperty("on").GetBoolean(), (int)e.D("n"), (int)e.D("of"), e.D("r"));
            DVec3? at = s.V("at"), near = s.V("near");
            var markers = new Markers(g, new HudSources());
            markers.Set("ring", new MarkerDef(() => at, "Schürfer", "gauge") { Gauge = () => gauge });
            markers.Set("poi", new MarkerDef(() => near, "Felsblock", "poi"));
            markers.Set("ship", new MarkerDef(() => near, "Kormoran", "ship"));
            for (var f = 0; f < 8; f++) markers.Update(s.D("w"), s.D("h"), s.D("rem"), false);
            foreach (var n in s.GetProperty("out").EnumerateObject())
            {
                var v = markers.Views.Single(x => x.Key == n.Name);
                var what = $"gauge {index} {n.Name}";
                var pos = n.Value.Items("at").Select(x => x.D()).ToArray();
                Near(pos[0], v.X, 1e-7, 0.051 / 1e-7, what);
                Near(pos[1], v.Y, 1e-7, 0.051 / 1e-7, what);
                Near(n.Value.D("up"), v.Up, 1e-9, 1, what);
                Near(n.Value.D("op"), v.Opacity, 1e-9, 1, what);
                Assert.True(n.Value.S("edge") == EdgeName(v.Edge) && n.Value.S("dist") == v.Distance.Text, what);
            }
            var ring = s.GetProperty("ring");
            var shown = markers.Views.Single(x => x.Key == "m:ring");
            Near(ring.D("g"), shown.Radius);
            Near(ring.D("p"), shown.Fill);
            Assert.Equal(ring.GetProperty("open").GetBoolean(), shown.Open);
            Assert.Equal(ring.Items("pips").Select(x => x.GetBoolean()), Enumerable.Range(0, shown.Pips).Select(i => i < shown.PipsOn));
            if (shown.Edge == MarkerEdge.None) free++;
            else held++;
        }
        _output.WriteLine($"{free} in the picture, {held} at its edge");
        Assert.True(free >= 40 && held >= 10);
    }

    [Fact]
    public void ShipMarkerAtTheEdge_IsHiddenDuringAFight()
    {
        var g = new GameCore(new MemoryStorage(), 1);
        var scan = g.Add(new Scan(g));
        var markers = new Markers(g, new HudSources());
        DVec3? behind = g.View.Pos + new DVec3(0, 0, 100), ahead = g.View.Pos + new DVec3(0, 0, -100);
        markers.Set("ship", new MarkerDef(() => behind, "Kormoran", "ship"));
        markers.Set("goal", new MarkerDef(() => behind, "Tür", "goal"));
        g.SetMode("eva");
        scan.Fight = true;
        markers.Update(1280, 720, 16, false);
        Assert.Equal([0.0, 1.0], markers.Views.Select(v => v.Opacity));
        behind = ahead;
        markers.Update(1280, 720, 16, false);
        Assert.Equal([1.0, 1.0], markers.Views.Select(v => v.Opacity));
        Assert.Equal(0.09 * 720, HudLayout.PromptBottom(720, 16, false, false, false, true), 9);
        Assert.Equal(0.21 * 720, HudLayout.PromptBottom(720, 16, false, false, true, true), 9);
    }

    [Fact]
    public void Markers_StayTheSameObject_AndGoWhenTakenAway()
    {
        var g = new GameCore(new MemoryStorage(), 1);
        var markers = new Markers(g, new HudSources());
        DVec3? pos = g.View.Pos + new DVec3(0, 0, -100);
        markers.Set("a", new MarkerDef(() => pos, "Tür", "goal"));
        markers.Update(1280, 720, 16, false);
        var view = Assert.Single(markers.Views);
        Near(640, view.X);
        Near(360, view.Y);
        Assert.Equal("100 m", view.Distance.Text);
        pos = null;
        markers.Update(1280, 720, 16, false);
        Assert.Equal(0, view.Opacity);
        Assert.Same(view, Assert.Single(markers.Views));
        Assert.True(markers.Has("goal"));
        markers.Set("a", null);
        Assert.Empty(markers.Views);
        Assert.False(markers.Has("goal"));
    }

    // ---------- Queues ----------

    private static (GameCore, UiState) Ui(string mode = "flight")
    {
        var g = new GameCore(new MemoryStorage(), 1);
        var ui = new UiState(g) { NeverAskForMouse = true };
        g.SetMode(mode);
        return (g, ui);
    }

    private static void Run(UiState ui, double seconds, double dt = 1 / 60.0, bool paused = false)
    {
        for (var n = (int)Math.Round(seconds / dt); n > 0; n--)
        {
            ui.Update(paused ? 0 : dt, dt);
            ui.Late();
        }
    }

    [Fact]
    public void Subtitle_PagesShareTheTimeByLength()
    {
        var (_, ui) = Ui();
        const string first = "Kurz die Lage. Seit elf Tagen hört unser Teleskop etwas auf der Mondrückseite.", second = "Einen Rhythmus.";
        ui.PageLength = 80;
        ui.Subtitle("falk", first + " " + second, 9);
        var share = 9.0 * (first.Length + 12) / (first.Length + second.Length + 24);
        Run(ui, share - 0.1);
        Assert.Equal(first, ui.Spoken);
        Run(ui, 0.2);
        Assert.Equal(second, ui.Spoken);
        Run(ui, 9.2 - share - 0.1);
        Assert.Equal(second, ui.Spoken);
        Run(ui, 0.3);
        Assert.Null(ui.Spoken);
        Assert.False(ui.Talking);
    }

    [Fact]
    public void Subtitle_NewOneReplaces_EmptyClears_SettingHides()
    {
        var (g, ui) = Ui();
        ui.Subtitle("lot", "Eins.", 5);
        ui.Subtitle("falk", "Zwei.", 5);
        Run(ui, 0.1);
        Assert.Equal(("falk", "Zwei."), (ui.Speaker, ui.Spoken));
        ui.Subtitle("lot", "", 0);
        Run(ui, 0.1);
        Assert.Null(ui.Spoken);
        g.Settings.Subtitles = false;
        ui.Subtitle("lot", "Drei.", 5);
        Assert.False(ui.Talking);
    }

    [Fact]
    public void Notes_AtMostFour_SameTextStaysLonger()
    {
        var (_, ui) = Ui();
        for (var i = 1; i <= 5; i++) ui.Notify($"Nummer {i}");
        Assert.Equal(["Nummer 2", "Nummer 3", "Nummer 4", "Nummer 5"], ui.Notes.Select(n => n.Text));
        Run(ui, 4);
        ui.Notify("Nummer 3");
        Run(ui, 1.2);
        Assert.Equal([true, false, true, true], ui.Notes.Select(n => n.Leaving));
        Run(ui, 0.6);
        Assert.Equal(["Nummer 3"], ui.Notes.Select(n => n.Text));
        Run(ui, 4);
        Assert.Empty(ui.Notes);
        ui.Notify("Logbuch: Station Daedalus", "log");
        Assert.Equal("Station Daedalus", ui.Notes[0].Text);
        ui.Notify(new string('x', 130));
        Run(ui, 9.9);
        Assert.False(Assert.Single(ui.Notes).Leaving);
    }

    [Fact]
    public void Prompts_SameIdReplaces_OthersStandBelow()
    {
        var (g, ui) = Ui("eva");
        ui.Prompt("interact", "Klappe öffnen", new PromptOpts("F", 0.45));
        ui.Prompt("mission", "LEER  Abheben");
        ui.Prompt("scan", "Kein Messziel im Strahl");
        ui.Prompt("interact", "Einsteigen", new PromptOpts("F"));
        Assert.Equal(["Einsteigen", "Abheben", "Kein Messziel im Strahl"], ui.Prompts.Select(p => p.Text));
        Assert.Equal(["F", "Leertaste", ""], ui.Prompts.Select(p => p.Key));
        Assert.Equal([false, false, true], ui.Prompts.Select(p => p.Bare));
        var version = ui.PromptVersion;
        ui.Prompt("mission", "LEER  Abheben", new PromptOpts { Hot = true });
        Assert.Equal([false, true, false], ui.Prompts.Select(p => p.Hot));
        Assert.True(ui.PromptVersion > version);
        ui.Prompt("mission", "LEER  Abheben");
        Assert.DoesNotContain(ui.Prompts, p => p.Hot);
        g.Input.Pad.Connected = true;
        g.Input.Pad.Buttons[0] = 1;
        g.Input.BeginFrame(0.02);
        ui.Prompt("interact", "Einsteigen", new PromptOpts("F"));
        ui.Prompt("mission", "LEER  Abheben");
        Assert.Equal(["A", "RT", ""], ui.Prompts.Select(p => p.Key));
        // Leaving the game takes the hint of the thing in front away, the others belong to somebody else.
        g.SetMode("menu");
        Assert.Equal(["mission", "scan"], ui.Prompts.Select(p => p.Id));
    }

    [Fact]
    public void Title_EndsAfterItsTime_NewOneEndsTheOld_AddsTheDate()
    {
        var (_, ui) = Ui();
        var first = ui.Title("Rückseite", "Mond · Krater Daedalus", 5);
        Assert.Equal("Mond · Krater Daedalus · Tag 1, 1. März 2080", ui.TitleSmall);
        var second = ui.Title("Krater", "Tag 4, 4. März 2080", 2);
        Assert.True(first.IsDone);
        Assert.Equal("Tag 4, 4. März 2080", ui.TitleSmall);
        Run(ui, 1.9);
        Assert.False(second.IsDone);
        Run(ui, 0.2);
        Assert.True(second.IsDone);
        Assert.False(ui.TitleShown);
    }

    [Fact]
    public void Fade_RunsSmoothly_AlsoInThePause()
    {
        var (g, ui) = Ui();
        var done = ui.Fade(0, 1, new DVec3(1, 0.5, 0));
        Assert.Equal(new DVec3(1, 0.5, 0), g.Pipeline.FadeColor);
        Run(ui, 0.25, paused: true);
        Near(1 - 0.25 * 0.25 * 2.5, g.Pipeline.Fade, 1e-9);
        Near(1, ui.HudOpacity);
        Run(ui, 0.5);
        Near(0.15625 * 1.4, ui.HudOpacity, 1e-9);
        Assert.False(done.IsDone);
        Run(ui, 0.3);
        Assert.Equal(0, g.Pipeline.Fade);
        Assert.True(done.IsDone);
        // Back from black: the colour may change; at half light it may not.
        _ = ui.Fade(1, 1, DVec3.One);
        Assert.Equal(DVec3.One, g.Pipeline.FadeColor);
        Run(ui, 0.5);
        var before = ui.Fade(1, 1, DVec3.Zero);
        Assert.Equal(DVec3.One, g.Pipeline.FadeColor);
        Assert.True(ui.Fade(1, 0).IsDone && before.IsDone);
        Assert.Equal(1, g.Pipeline.Fade);
    }

    private sealed record Screen(bool Pauses, bool KeepHud = false) : IScreen;

    private sealed class ClosingScreen(Action closed) : IScreen
    {
        public bool Pauses => true;
        public bool KeepHud => false;
        public void Closed() => closed();
    }

    /// <summary>x.closed?.(); this.syncPause(): what a screen ends with still belongs to the pause.</summary>
    [Fact]
    public void Screens_CloseBeforeThePauseEnds()
    {
        var (g, ui) = Ui();
        var order = new List<string>();
        g.Events.On<bool>("paused", on => order.Add($"paused {on}"));
        var log = new ClosingScreen(() => order.Add($"closed, open {ui.MenuOpen}, paused {g.Paused}"));
        ui.Push(log);
        Assert.True(ui.Pop(log));
        Assert.False(ui.Pop(log));
        Assert.Equal(["paused True", "closed, open False, paused True", "paused False"], order);
    }

    [Fact]
    public void Screens_StopTheGame_AndGiveItBack()
    {
        var (g, ui) = Ui();
        var events = new List<object?>();
        g.Events.On("paused", events.Add);
        g.Input.KeyDown("KeyW");
        ui.Subtitle("lot", "Hallo.", 5);
        ui.Late();
        Screen menu = new(true), choice = new(false);
        ui.Push(choice);
        Assert.False(g.Paused);
        Assert.True(ui is { MenuOpen: true, HudShown: false, SubtitleShown: true });
        Assert.False(g.Input.Enabled);
        ui.Push(menu);
        Assert.True(g.Paused && !ui.SubtitleShown);
        Assert.True(ui.Pop(menu));
        Assert.False(ui.Pop(menu));
        Assert.False(g.Paused || g.Input.Enabled);
        ui.Pop(choice);
        Assert.True(g.Input.Enabled && ui.HudShown);
        Assert.Equal(0, g.Input.Held("forward"));
        Assert.Equal([true, false], events);
        ui.HudOn = false;
        Assert.False(ui.HudShown);
    }

    [Fact]
    public void MouseIsAskedFor_OnlyAfterAWhileWithoutIt()
    {
        var (g, ui) = Ui();
        ui.NeverAskForMouse = false;
        Run(ui, 1.5);
        Assert.Empty(ui.Prompts);
        Run(ui, 0.2);
        Assert.Equal("Klick ins Bild", Assert.Single(ui.Prompts).Key);
        g.Input.SetLocked(true);
        Run(ui, 0.1);
        Assert.Empty(ui.Prompts);
    }

    [Fact]
    public void Leaving_TheMenu_FadesStartsAndFadesIn()
    {
        var (g, ui) = Ui("boot");
        var flight = g.Add(new Flight(g));
        var flow = new MenuFlow(g, ui);
        flow.ToMenu();
        flow.Update(1);
        Near(4.2e5, g.View.Pos.Length - g.World.Ref.R, 1e-6);
        Assert.InRange((g.Ship.Pos - g.View.Pos).Length, 40, 55);
        Assert.Equal(("menu", "chase"), (g.Mode, flight.Cam));
        bool closed = false, started = false;
        _ = flow.Leave(() => { Assert.True(closed); started = true; return GameTask.Completed; }, () => closed = true);
        Assert.True(flow.Leaving);
        for (var i = 0; i < 70; i++) { ui.Update(0, 1 / 60.0); g.Tasks.Run(); }
        Assert.True(started);
        Assert.Equal(("flight", "cockpit"), (g.Mode, flight.Cam));
        Assert.InRange(g.Pipeline.Fade, 0.001, 0.2);
        for (var i = 0; i < 140; i++) { ui.Update(0, 1 / 60.0); g.Tasks.Run(); }
        Assert.Equal(1, g.Pipeline.Fade);
        Assert.False(flow.Leaving);
    }

    // ---------- Displays ----------

    [Fact]
    public void Layout_FollowsTheWindow()
    {
        Near(15.984, HudLayout.Rem(1280, 720), 1e-9);
        Near(20.976, HudLayout.Rem(1920, 1080), 1e-9);
        Near(21.012, HudLayout.Rem(2560, 1080), 1e-9);
        Near(14, HudLayout.Rem(640, 360), 1e-9);
        Assert.Equal(104, HudLayout.PageLength(1280, 15.984));
        Assert.Equal(60, HudLayout.PageLength(800, 14));
        // A subtitle of two lines is 7.4 rem high: prompts never lie on it.
        foreach (var (width, height) in new[] { (1280.0, 720.0), (1920, 1080), (2560, 1080) })
        {
            var rem = HudLayout.Rem(width, height);
            foreach (var landing in new[] { false, true })
                Assert.True(HudLayout.PromptBottom(height, rem, false, landing, true) >= HudLayout.SubtitleBottom(height, rem, false, false, landing) + 7.4 * rem);
        }
    }

    [Fact]
    public void Readouts_Flight()
    {
        var (g, _) = Ui();
        g.Add(new Flight(g)).Cam = "chase";
        g.SetRef("moon");
        var hud = new Readouts(g, new HudSources());
        var up = MathX.LatLonToDir(0, 20);
        var north = new DVec3(0, 1, 0);
        var s = g.Ship;
        (s.Pos, s.Quat) = (up * (1737400 + 84), MathX.LookQuat(north.Cross(up), up));
        s.Vel = up * -4.2 + north * 1.8 + north.Cross(up) * 2.6;
        (s.Speed, s.Alt, s.RadarAlt, s.VSpeed, s.Gear, s.Warp, s.Fuel) = (5.4, 87, 84, -4.2, 1, 3.4, 0.17);
        s.Warnings.Add("TREIBSTOFF");
        hud.Update();
        Assert.True(hud is { Outside: true, Landing: true, Sinking: true, FuelLow: true, SinkBad: false });
        Assert.Equal(["5,4", "m/s", "87", "m", "090°", "×3,4", "4,2 m/s", "84 m", "", "verriegelt"],
            [hud.Speed.Text, hud.SpeedUnit.Text, hud.Altitude.Text, hud.AltitudeUnit.Text, hud.Heading.Text, hud.Warp.Text, hud.Climb.Text, hud.Radar.Text, hud.Pressure.Text, hud.Gear.Text]);
        Near(1.8, Math.Abs(hud.DriftX), 1e-6);
        Near(2.6, hud.DriftY, 1e-6);
        Assert.Equal(["3,2 m/s", "–", "4,2 m/s"], [hud.DriftText.Text, hud.SlopeText.Text, hud.SinkText.Text]);
        Near(0, hud.Pitch, 1e-6);
        Assert.Equal(["Treibstoff unter 20 %"], hud.Warnings);
        var version = hud.FlightVersion;
        for (var i = 0; i < 20; i++) hud.Update();
        Assert.Equal(version, hud.FlightVersion);
        s.Speed = 12640;
        for (var i = 0; i < 5; i++) hud.Update();
        Assert.Equal(("12,64", "km/s"), (hud.Speed.Text, hud.SpeedUnit.Text));
    }

    [Fact]
    public void KeyNames_FollowLayoutAndLanguage()
    {
        KeyNames.Layout = code => code == "KeyZ" ? "y" : null;
        Assert.Equal(["Y", "G", "Leertaste", "1"], [KeyNames.Of("decouple"), KeyNames.Of("gear"), KeyNames.Of("up"), KeyNames.Of("seat1")]);
        Loc.Lang = Lang.En;
        Assert.Equal("Space", KeyNames.Of("up"));
        KeyNames.Layout = null;
    }

    [Fact]
    public void Dive_MatchesWeb()
    {
        var n = 0;
        foreach (var language in (Lang[])[Lang.De, Lang.En])
        {
            Loc.Lang = language;
            foreach (var s in Data.GetProperty("dive").Items(Loc.L("de", "en")))
            {
                var i = s.GetProperty("in");
                var e = s.GetProperty("out");
                var r = new Readouts(new GameCore(new MemoryStorage(), 1), new HudSources());
                r.UpdateDive(i.D("depth"), i.Q("quat"), i.D("speed"), i.GetProperty("lamp").GetBoolean(), i.D("iceDepth"), i.D("floorDepth"));
                Assert.Equal(1, r.DiveVersion);
                string[] expected = [e.S("depth") + " " + e.S("unit"), e.S("pressure"), e.S("water"), e.S("heading"), e.S("speed"), e.S("lamp")];
                Assert.Equal<string[]>(expected, [r.Depth.Text + " m", r.WaterPressure.Text, r.Water.Text, r.DiveHeading.Text, r.DiveSpeed.Text, r.DiveLampText]);
                Assert.Equal(e.D("lead"), r.DepthLead.Value, 0.0011);
                // Nothing has changed, so nothing is drawn again.
                r.UpdateDive(i.D("depth"), i.Q("quat"), i.D("speed"), i.GetProperty("lamp").GetBoolean(), i.D("iceDepth"), i.D("floorDepth"));
                Assert.Equal(1, r.DiveVersion);
                n++;
            }
        }
        Assert.Equal(48, n);
    }

    private sealed class RecordedIce(JsonElement e) : IIceDisplay
    {
        public string? Label => e.GetProperty("label").GetString();
        public string Note => e.S("note");
        public double Sample => e.D("sample");

        public double Ring(out DVec3 at)
        {
            var sight = e.GetProperty("sight");
            at = sight.ValueKind == JsonValueKind.Object ? sight.V("at") : default;
            return sight.ValueKind == JsonValueKind.Object ? sight.D("r") : 0;
        }

        public (DVec3 Pos, double R, double Crack)? Grip =>
            e.GetProperty("held") is { ValueKind: JsonValueKind.Object } h ? (h.V("at"), h.D("r"), h.D("crack")) : null;
    }

    [Fact]
    public void IceDisplay_MatchesWeb()
    {
        int rings = 0, locks = 0;
        foreach (var (s, index) in Data.Items("ice").Select((s, i) => (s, i)))
        {
            var g = new GameCore(new MemoryStorage(), 1);
            g.SetMode(s.S("mode"));
            var view = s.GetProperty("view");
            (g.View.Pos, g.View.Quat, g.View.Fov) = (view.V("pos"), view.Q("quat"), view.D("fov"));
            var e = s.GetProperty("out");
            var r = new IceReadout(g);
            r.Update(new RecordedIce(s.GetProperty("in")), s.GetProperty("chase").GetBoolean(), s.D("w"), s.D("h"), s.D("rem"));
            var what = $"ice {index}";
            Assert.True(e.GetProperty("on").GetBoolean() == r.On, what);
            Assert.True(e.GetProperty("note").GetBoolean() == r.Note.Length > 0, what);
            Compare(e.GetProperty("sight"), r.SightOn, r.SightX, r.SightY, r.SightRadius, what + " sight");
            Compare(e.GetProperty("lock"), r.LockOn, r.LockX, r.LockY, r.LockRadius, what + " lock");
            Assert.True(e.GetProperty("hit").GetBoolean() == r.LockOn, what);
            if (r.SightOn) rings++;
            if (r.LockOn)
            {
                locks++;
                Near(1 - e.D("arc"), r.Crack, 1e-9, 0.00051 / 1e-9, what);
            }
            if (!r.On) continue;
            Near(e.D("p"), r.Sample, 1e-9, 0.00051 / 1e-9, what);
            Assert.True(e.GetProperty("inside").GetBoolean() == r.Below is not null, what);
            if (r.Below is { } below) Near(e.D("y"), below, 1e-9, 1, what);
        }
        _output.WriteLine($"{rings} × ring to aim with, {locks} × ring around a piece");
        Assert.True(rings >= 24 && locks >= 18);

        // The browser version rounds to a tenth of a pixel; the diameter therefore twice as fine as the radius.
        static void Compare(JsonElement ring, bool on, double x, double y, double radius, string what)
        {
            Assert.True(ring.ValueKind == JsonValueKind.Object == on, what);
            if (!on) return;
            var at = ring.Items("at").Select(v => v.D()).ToArray();
            Near(at[0], x, 1e-7, 0.051 / 1e-7, what);
            Near(at[1], y, 1e-7, 0.051 / 1e-7, what);
            Near(ring.D("d"), radius * 2, 1e-7, 0.051 / 1e-7, what);
        }
    }

    private sealed class FakePlacing : IPlacing
    {
        public string Id => "moon";
        public string Kind => "posten";
        public bool Done => false;
        public double Level => 0;
        public string? Word { get; set; } = "Zu nah am Schiff";
        public bool Close { get; set; } = true;
        public DVec3 Pos => default;
        public void Cancel() { }
    }

    [Fact]
    public void Listener_ShowsTheWordOfAPost()
    {
        var g = new GameCore(new MemoryStorage(), 1);
        g.SetMode("eva");
        var level = 0.6;
        var source = false;
        var placing = new FakePlacing();
        IPlacing? now = null;
        string? sending = null;
        var hud = new Readouts(g, new HudSources
        {
            Listener = new ListenerSource { Shown = () => true, Level = () => level, Wave = new float[8], HasSource = () => source },
            Placing = () => now, Sending = () => sending,
        });
        string Text()
        {
            for (var i = 0; i < 5; i++) hud.Update();
            return hud.Reception.Text;
        }

        Assert.Equal("Empfang 60 %", Text());
        now = placing;
        Assert.Equal("Zu nah am Schiff", Text());
        placing.Close = false;
        Assert.Equal("Empfang 60 %", Text());
        now = null;
        sending = "Horchposten sendet";
        Assert.Equal("Empfang 60 %", Text());
        level = 0.01;
        Assert.Equal("Horchposten sendet", Text());
        source = true;
        Assert.Equal("nur Rauschen", Text());
    }

    [Fact]
    public void NothingChanges_NothingIsAllocated()
    {
        var (g, ui) = Ui();
        g.Add(new Flight(g)).Cam = "chase";
        g.SetRef("moon");
        var up = MathX.LatLonToDir(0, 20);
        g.Ship.Pos = up * 1747400;
        g.View.Pos = up * 1747440;
        (g.Ship.Alt, g.Ship.RadarAlt, g.Ship.Speed) = (1e4, 900, 50);
        g.Ship.Warnings.Add("SINKRATE");
        DVec3? bearing = g.World.BodyPos("jupiter"), goal = up * 1737400;
        var nav = new TravelTarget("moon", "daedalus");
        var sources = new HudSources { Nav = () => nav, Listener = new ListenerSource { Shown = () => true, Level = () => 0.6, Wave = new float[256], Bearing = () => bearing } };
        var hud = new Readouts(g, sources);
        var markers = new Markers(g, sources);
        var opts = new PromptOpts("F", 0.5);
        markers.Set("goal", new MarkerDef(() => goal, "Station", "goal"));
        markers.Set("ship", new MarkerDef(() => goal, "Kormoran", "ship"));
        markers.Set("ring", new MarkerDef(() => goal, "Schürfer", "gauge") { Gauge = () => new MarkerGauge(0.4, true, 1, 3, 0.2) });
        ui.Subtitle("lot", "Ein langer Satz für die ganze Zeit.", 1000);
        ui.Notify("Hinweis");

        void Frame()
        {
            ui.Update(1e-4, 1e-4);
            ui.Prompt("interact", "Öffnen", opts);
            markers.Update(1280, 720, 16, ui.Talking);
            hud.Update();
            ui.Late();
        }

        for (var i = 0; i < 200; i++) Frame();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++) Frame();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
