using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.Ui;
using Echolot.Core.World;
using static Echolot.Tests.Golden;

namespace Echolot.Tests;

/// <summary>Contents of the menus, map, logbook, credits and photo mode. The reference in goldens/screens.json comes from the classes of src/ui themselves.</summary>
[Collection("Language")]
public class ScreensTests : IDisposable
{
    private static readonly JsonElement Data = Load("screens");

    public ScreensTests() => Loc.Lang = Lang.De;

    public void Dispose()
    {
        Loc.Lang = Lang.De;
        KeyNames.Layout = null;
    }

    private static JsonElement In(string part, string lang)
    {
        Loc.Lang = Loc.Parse(lang, Lang.De);
        return Data.GetProperty(part).GetProperty(lang);
    }

    private static string[] Strings(JsonElement e) => [.. e.EnumerateArray().Select(x => x.GetString()!)];

    private static void Alike(string[] web, string[] ours) => Assert.Equal<IEnumerable<string>>(web, ours);

    private static string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    /// <summary>As the exporter reads a page: trimmed, without empty texts.</summary>
    private static string[] Seen(IEnumerable<string?> texts) => [.. texts.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t!.Trim())];

    private static GameCore Game(JsonElement o, bool cruise = true)
    {
        var g = new GameCore(new MemoryStorage(), 1);
        if (cruise) g.Add(new Cruise(g));
        if (o.TryGetProperty("jd", out var jd)) g.World.Jd = jd.D();
        g.World.Update(0);
        if (Text(o, "ref") is { } body && body != "earth") g.World.SetRef(body);
        g.Ship.Pos = MathX.LatLonToDir(12, 34) * (g.World.Ref.R + 4e5);
        g.Ship.Landed = Flag(o, "landed");
        g.SetMode(Text(o, "mode") ?? "flight");
        return g;
    }

    // ---------- Texts ----------

    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    public void FinishedTexts_MatchWeb(string lang)
    {
        var data = In("texts", lang);
        void Same(string name, Func<double, string> f)
        {
            foreach (var r in data.Items(name)) Assert.Equal(r[1].GetString(), f(r[0].D()));
        }
        Same("sig", Fmt.Sig);
        Same("distS", Fmt.DistText);
        Same("speedS", Fmt.SpeedText);
        Same("press", Fmt.PressureText);
        Same("span", Fmt.Span);
        Same("days", Fmt.Days);
        Same("rot", Fmt.Rotation);
        Same("clock", Fmt.Clock);
        foreach (var r in data.Items("latlon")) Assert.Equal(r[2].GetString(), Fmt.LatLon(r[0].D(), r[1].D()));
        foreach (var r in data.Items("bodies"))
        {
            var b = Bodies.Get(r[0].GetString()!);
            Assert.Equal((r[1].GetString(), r[2].GetString(), r[3].GetString()), (Facts.About(b.Id), Facts.KindOf(b), Facts.LandText(b)));
            Near(r[4].D(), Facts.DayLength(b), 1e-12);
        }
    }

    // ---------- Menus ----------

    private static void SameEntries(JsonElement web, List<MenuEntry> ours)
    {
        // "Fly together" comes in phase G; "Quit" exists only here. Its id is that of the way to the main menu there.
        var expected = web.EnumerateArray().Where(i => Text(i, "id") != "crew").Select(i => (Text(i, "label"), Text(i, "hint"), Flag(i, "disabled"))).ToList();
        Assert.Equal(expected, ours.Where(i => i.Id != "quit").Select(i => ((string?)i.Label, i.Hint, i.Disabled)));
        Assert.Equal("quit", ours[^1].Id);
    }

    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    public void Menus_MatchWeb(string lang)
    {
        var data = In("menus", lang);
        var save = new SaveSummary("Mond", "2030-02-03T04:05:06.000Z", false);
        var done = save with { Done = true };
        SameEntries(data.GetProperty("main").GetProperty("none"), MenuTexts.Main(null));
        SameEntries(data.GetProperty("main").GetProperty("running"), MenuTexts.Main(save));
        SameEntries(data.GetProperty("main").GetProperty("done"), MenuTexts.Main(done));
        foreach (var p in data.Items("pauses"))
        {
            var g = Game(p);
            Alike(Strings(p.GetProperty("head")), [MenuTexts.Paused, .. MenuTexts.PauseLines(g)]);
            SameEntries(p.GetProperty("items"), MenuTexts.Pause(g.Mode));
        }
        void Same(JsonElement web, Question q) => Alike(Strings(web), [q.Title, q.Text, q.Yes, MenuTexts.Cancel]);
        Same(data.GetProperty("quit"), MenuTexts.Interrupt("menu"));
        var confirm = data.GetProperty("confirm");
        Same(confirm.GetProperty("newRunning"), MenuTexts.NewJourney(save));
        Same(confirm.GetProperty("newDone"), MenuTexts.NewJourney(done));
        Same(confirm.GetProperty("freeNone"), MenuTexts.FreeFlight(null));
        Same(confirm.GetProperty("freeRunning"), MenuTexts.FreeFlight(save));
    }

    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    public void Settings_MatchWeb(string lang)
    {
        var web = Strings(In("menus", lang).GetProperty("settings"));
        var ours = new List<string> { Loc.L("Einstellungen", "Settings"), "Sprache / Language", "Deutsch", "English" };
        foreach (var group in SettingsPage.Groups(new Settings(), () => { }))
        {
            ours.Add(group.Title);
            foreach (var row in group.Rows)
            {
                ours.Add(row.Label);
                if (row is ChoiceRow choice) ours.AddRange(choice.Options);
                else if (row is RangeRow range) ours.Add(range.Show(range.Get()));
                if (row.Note is not null) ours.Add(row.Note);
            }
        }
        ours.Add(SettingsPage.FullScreen);
        Assert.Equal(web, ours);
    }

    [Fact]
    public void Settings_EveryRowChangesOneThing_AndTellsIt()
    {
        var s = new Settings { Fov = 62 };
        var told = 0;
        var rows = SettingsPage.Groups(s, () => told++).SelectMany(g => g.Rows).ToList();
        var storage = new MemoryStorage();
        foreach (var row in rows)
        {
            s.Store(storage);
            var before = storage.Get(Settings.Key);
            var count = told;
            if (row is RangeRow range)
            {
                range.Put(range.Min);
                Near(range.Min, range.Get(), 0);
                range.Move(1);
                Near(range.Min + range.Step, range.Get(), 1e-12);
                range.Move(1000);
                Near(range.Max, range.Get(), 0);
                Near(1, range.Share, 0);
                // Every place on the way is one the settings file accepts.
                while (range.Get() > range.Min) range.Move(-1);
                Near(range.Min, range.Get(), 0);
            }
            else if (row is ChoiceRow choice)
            {
                var other = (choice.Get() + 1) % choice.Options.Count;
                choice.Set(other);
                Assert.Equal(other, choice.Get());
            }
            Assert.True(told > count, row.Label);
            s.Store(storage);
            Assert.NotEqual(before, storage.Get(Settings.Key));
            var read = Settings.Load(storage);
            var again = new MemoryStorage();
            read.Store(again);
            Assert.Equal(storage.Get(Settings.Key), again.Get(Settings.Key));
        }
        Assert.Equal(13, rows.Count);
    }

    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    public void ControlsPage_MatchesWeb(string lang)
    {
        var web = Strings(In("menus", lang).GetProperty("controls"));
        var ours = new List<string> { Loc.L("Steuerung", "Controls") };
        foreach (var group in Controls.All)
        {
            ours.Add(group.Title);
            foreach (var row in group.Rows)
            {
                ours.AddRange(row.Labels());
                ours.Add(row.What);
            }
        }
        ours.Add(Controls.Footer);
        Assert.Equal(web, ours);
    }

    // ---------- Logbook ----------

    private static IEnumerable<string?> Texts(LogItem item)
    {
        if (item.Talk is { } talk) return [talk.Title, .. talk.Lines.SelectMany(l => (string[])[LogPages.Speaker(l.Who), l.Text])];
        var p = item.Entry!;
        return [p.Title, p.Where, .. p.Paragraphs, .. p.Facts.SelectMany(f => (string?[])[f.Label, f.Value]), p.Source];
    }

    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    public void Logbook_MatchesWeb(string lang)
    {
        foreach (var state in In("log", lang).EnumerateArray())
        {
            var log = new Logbook(new GameCore(new MemoryStorage(), 1));
            log.Restore(Strings(state.GetProperty("got")));
            var heard = Strings(state.GetProperty("heard")).ToHashSet();
            var pages = new LogPages(log, heard.Contains, state.GetProperty("done").GetBoolean());
            var tabs = state.Items("tabs").ToList();
            Assert.Equal(tabs.Count, LogPages.Tabs.Count);
            for (var t = 0; t < tabs.Count; t++)
            {
                var tab = LogPages.Tabs[t];
                Assert.Equal(Text(tabs[t], "title"), LogPages.TabName(tab));
                var items = pages.Items(tab);
                Assert.Equal(tabs[t].Items("list").Select(i => (i[0].GetString(), i[1].GetString(), i[2].GetString())), items.Select(i => ((string?)i.Id, (string?)i.Label, i.Small)));
                Assert.Equal(tabs[t].Items("pages").Select(p => string.Join("\n", Strings(p))), items.Select(i => string.Join("\n", Seen(Texts(i)))));
                Assert.Equal(Strings(tabs[t].GetProperty("none")).SingleOrDefault(), pages.Below(tab));
            }
        }
    }

    // ---------- Credits ----------

    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    public void Credits_MatchWeb(string lang)
    {
        var data = In("credits", lang);
        Alike(Strings(data.GetProperty("sources")), [CreditsText.Title, .. CreditsText.Sources().Select(b => b.Text)]);
        // The last four texts are the keys at the lower right.
        Assert.Equal(Strings(data.GetProperty("roll"))[..^4], CreditsText.Roll().Select(l => l.Text));
        (double Play, int Entries, bool? Answered)[] ends = [(12345, 40, true), (0, 63, false), (0, 1, null)];
        var i = 0;
        foreach (var e in data.Items("ends"))
        {
            var (play, entries, answered) = ends[i++];
            Alike(Strings(e.GetProperty("head")), [MenuTexts.Home, MenuTexts.HomeLine(WorldModel.JdStart)]);
            Assert.Equal(e.Items("items").Select(x => (x[0].GetString(), x[1].GetString())), MenuTexts.End().Select(x => ((string?)x.Id, (string?)x.Label)));
            var page = MenuTexts.EndPage(WorldModel.JdStart, play, entries, 63, answered);
            Alike(Strings(e.GetProperty("pane")), [page.Title, page.Text, .. page.Facts.SelectMany(f => (string[])[f.Label, f.Value])]);
        }
    }

    [Fact]
    public void RollingCredits_RunFasterOnDemand_AndEndByThemselves()
    {
        var roll = new CreditsRoll(1000, 3000);
        Near(720, roll.Y, 1e-9);
        roll.Tick(1);
        Near(658, roll.Y, 1e-9);
        roll.Fast = true;
        roll.Tick(1);
        Near(286, roll.Y, 1e-9);
        roll.Fast = false;
        var t = 0.0;
        for (; !roll.Done; t += 0.1) roll.Tick(0.1);
        Near(-2440, roll.Y, 1e-9);
        // The rest of the way, and five seconds of standing still.
        Near((286 + 2440) / 62.0 + 5, t, 0.3);
    }

    // ---------- Map ----------

    private static MapSources Sources(JsonElement o)
    {
        var nav = o.TryGetProperty("nav", out var n) && n.ValueKind == JsonValueKind.Object ? new TravelTarget(Text(n, "body")!, Text(n, "place")) : null;
        var posts = o.TryGetProperty("posts", out var p) ? Strings(p) : [];
        return new MapSources
        {
            Nav = () => nav,
            CanTravel = (_, _) => Text(o, "no") is { } reason ? new Permission(false, reason) : new Permission(true),
            CanLaunch = () => new Permission(!Flag(o, "ground")),
            Done = Flag(o, "done"),
            Posts = posts.Length,
            AllPosts = 11,
            HasPost = posts.Contains,
        };
    }

    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    public void MapPanel_MatchesWeb(string lang)
    {
        foreach (var state in In("info", lang).EnumerateArray())
        {
            var g = Game(state);
            var map = new SystemMap(g, Sources(state));
            Assert.Equal((Text(state, "level"), Text(state, "selected"), Text(state, "place")), (map.LevelId, map.Selected, map.Info.Place));
            Alike(Strings(state.GetProperty("top"))[..2], [map.Title, map.Date]);
            var l = map.Legend;
            Assert.Equal(Strings(state.GetProperty("legend")), Seen([l.About, l.SelectKey, l.Select, l.EnterKey, l.Enter, l.Posts]));
            foreach (var web in state.GetProperty("bodies").EnumerateObject())
            {
                map.Pick(web.Name);
                var i = map.Info;
                IEnumerable<string?> ours =
                [
                    i.Name, i.Kind, i.About, i.Landing, i.Post, .. i.Destinations.SelectMany(d => (string[])[d.Name, d.Where]), .. i.Readings.SelectMany(r => (string[])[r.Label, r.Value]), MapInfo.Go, i.Advice,
                ];
                Assert.Equal(string.Join(" ", Strings(web.Value.GetProperty("all"))), string.Join(" ", Seen(ours)));
                var choices = web.Value.Items("choices").ToList();
                Assert.Equal(choices.Count, i.Destinations.Count);
                for (var k = 0; k < choices.Count; k++)
                {
                    map.Choose(k);
                    Assert.Equal((choices[k][0].GetString(), choices[k][1].GetBoolean(), choices[k][2].GetString()), (i.Place ?? "", !i.Open, i.Advice));
                }
            }
        }
    }

    /// <summary>Remembers what the exporter remembers; letters are half as wide as the font is high.</summary>
    private sealed class Notes : IMapCanvas
    {
        public readonly List<(string What, double[] Numbers)> Drawn = [];
        public double Alpha { private get; set; }
        public double Width(string text, double size, bool medium) => text.Length * size * 0.5;
        public void Ring(ReadOnlySpan<MapPoint> points) { }
        public void Dot(double x, double y) { }
        public void Orbit(ReadOnlySpan<MapPoint> points, bool chosen, double alpha) { }
        public void Course(in MapPoint from, in MapPoint bend, in MapPoint to, double phase) => Drawn.Add(("course", [bend.X, bend.Y, to.X, to.Y]));
        public void Sun(double x, double y, double r) { }
        public void Body(string id, double x, double y, double half) => Drawn.Add(("image", [x - half, y - half, half * 2]));
        public void Choice(double x, double y, double r) { }
        public void Label(string text, double x, double y, double size, double align, double width, MapInk ink) => Drawn.Add(("text " + text + (align == 0 ? "left" : align == 1 ? "right" : "center"), [x, y, Alpha]));
        public void Post(double x, double y) { }
        public void Wish(string name, string color, double x, double y, double width, double? line) => Drawn.Add(("wish " + name + color, [x, y, line ?? double.NaN]));
        public void Ship(double x, double y) { }
    }

    private static (string, double[]) Read(JsonElement d) => d[0].GetString() == "text"
        ? ("text " + d[1].GetString() + d[4].GetString(), [d[2].D(), d[3].D(), d[5].D()])
        : (d[0].GetString()!, [.. d.EnumerateArray().Skip(1).Select(x => x.D())]);

    [Fact]
    public void MapPicture_MatchesWeb()
    {
        var pictures = 0;
        foreach (var scene in Data.Items("map"))
        {
            var g = Game(scene);
            var nav = scene.GetProperty("nav");
            var map = new SystemMap(g, new MapSources { Nav = () => nav.ValueKind == JsonValueKind.Object ? new TravelTarget(Text(nav, "body")!, Text(nav, "place")) : null, HasPost = id => id is "moon" or "mars" });
            foreach (var step in scene.Items("steps"))
            {
                var id = Text(step, "id");
                switch (Text(step, "what"))
                {
                    case "pick": map.Pick(id!); break;
                    case "enter": map.Enter(id!); break;
                    case "turn":
                        map.Drag(0.8 / 0.006, (1.1 - 0.62) / 0.005);
                        map.Wheel(-Math.Log(1.7) / 0.0012);
                        break;
                    case "key": Assert.True(map.Key(id!)); break;
                    case "back": map.Back(); break;
                }
                var notes = new Notes();
                for (var i = step.GetProperty("n").GetInt32(); i > 0; i--)
                {
                    map.Tick(step.GetProperty("dt").D(), scene.GetProperty("w").D(), scene.GetProperty("h").D(), scene.GetProperty("rem").D(), scene.GetProperty("info").D());
                    notes.Drawn.Clear();
                    map.Draw(notes);
                }
                Assert.Equal((Text(step, "level"), Text(step, "selected")), (map.LevelId, map.Selected));
                Near(step.GetProperty("yaw").D(), map.Yaw, 1e-9);
                Near(step.GetProperty("tilt").D(), map.Tilt, 1e-9);
                Near(step.GetProperty("zoom").D(), map.Zoom, 1e-9);
                var web = step.Items("drawn").Select(Read).ToList();
                Assert.Equal(web.Select(d => d.Item1), notes.Drawn.Select(d => d.What));
                for (var i = 0; i < web.Count; i++) for (var k = 0; k < web[i].Item2.Length; k++) Near(web[i].Item2[k], notes.Drawn[i].Numbers[k], 1e-3);
                foreach (var hit in step.Items("hits")) Assert.NotNull(map.At(hit[1].D(), hit[2].D()));
                pictures++;
            }
        }
        Assert.Equal(144, pictures);
    }

    [Fact]
    public void Map_WithTheKeysOnly_LeadsToACourse()
    {
        var g = Game(JsonDocument.Parse("{}").RootElement);
        TravelTarget? course = null;
        g.Events.On<TravelTarget>("travel", t => course = t);
        var closed = false;
        var map = new SystemMap(g, new MapSources()) { Close = () => closed = true };
        Assert.Equal(("sun", "earth"), (map.LevelId, map.Selected));
        map.Key("ArrowRight");
        map.Key("ArrowRight");
        Assert.Equal("ceres", map.Selected);
        map.Key("ArrowRight");
        map.Key("ArrowRight");
        Assert.Equal("saturn", map.Selected);
        map.Key("Enter");
        Assert.Equal("saturn", map.LevelId);
        while (map.Selected != "titan") map.Key("ArrowDown");
        map.Key("Enter");
        Assert.Equal(0, map.Row);
        map.Key("ArrowDown");
        map.Key("Enter");
        Assert.Equal("ligeia", map.Info.Place);
        map.Key("ArrowUp");
        map.Key("ArrowUp");
        Assert.Equal(map.Info.Destinations.Count, map.Row);
        map.Key("Enter");
        Assert.True(closed);
        Assert.Equal(new TravelTarget("titan", "ligeia"), course);
    }

    [Fact]
    public void Map_WhereNothingCanBeSet_TheButtonIsLeftOut()
    {
        var g = Game(JsonDocument.Parse("{}").RootElement);
        var map = new SystemMap(g, new MapSources { CanTravel = (_, _) => new Permission(false, "Nein") });
        map.Pick("mars");
        map.Key("Tab");
        Assert.Equal(0, map.Row);
        map.Key("ArrowUp");
        Assert.Equal(map.Info.Destinations.Count - 1, map.Row);
        map.SetCourse();
        Assert.True(map.Key("ArrowLeft"));
        Assert.Equal(-1, map.Row);
    }

    // ---------- Photo mode ----------

    [Fact]
    public void PhotoCamera_MatchesWeb()
    {
        foreach (var run in Data.Items("photo"))
        {
            var mode = Text(run, "mode")!;
            var g = Game(JsonDocument.Parse($$"""{"ref":"{{(mode == "dive" ? "europa" : "moon")}}","mode":"{{mode}}"}""").RootElement);
            var flight = g.Add(new Flight(g));
            flight.Cam = Text(run, "cam")!;
            var eva = new Eva(g);
            if (mode == "eva") g.Add(eva);
            eva.View = Text(run, "view")!;
            var start = run.GetProperty("start");
            eva.Pos = start.GetProperty("eva").V();
            g.Ship.Pos = start.GetProperty("ship").V();
            g.View.Pos = start.GetProperty("pos").V();
            g.View.Quat = start.GetProperty("quat").Q();
            g.View.Fov = start.GetProperty("fov").D();
            g.Pipeline.ExposureBias = 1;
            var camera = new PhotoCamera(g);
            Assert.Equal(run.GetProperty("first").D(), camera.FocalLength);
            foreach (var f in run.Items("frames"))
            {
                switch (Text(f, "what"))
                {
                    case "keys":
                        foreach (var code in Strings(run.GetProperty("keys"))) Assert.True(camera.KeyDown(code));
                        break;
                    case "mouse":
                        camera.ReleaseAll();
                        camera.Drag(run.GetProperty("mouse")[0].D(), run.GetProperty("mouse")[1].D());
                        camera.Wheel(run.GetProperty("wheel").D());
                        break;
                    case "sliders":
                        camera.FocalLength = run.GetProperty("focal").D();
                        camera.Exposure = run.GetProperty("ev").D();
                        camera.Tilt = run.GetProperty("tilt").D();
                        break;
                }
                for (var i = f.GetProperty("n").GetInt32(); i > 0; i--) camera.Tick(1 / 60.0);
                Assert.True(g.View.Pos.DistanceTo(f.GetProperty("pos").V()) < 1e-5, $"{mode} {Text(f, "what")}: {g.View.Pos.DistanceTo(f.GetProperty("pos").V())} m");
                Near(1, Math.Abs(g.View.Quat.Dot(f.GetProperty("quat").Q())), 1e-10);
                Near(f.GetProperty("fov").D(), g.View.Fov, 1e-9);
                Near(f.GetProperty("near").D(), g.View.Near, 0);
                Near(f.GetProperty("bias").D(), g.Pipeline.ExposureBias, 1e-12);
            }
            var texts = new List<string>();
            var first = camera;
            first.FocalLength = run.GetProperty("first").D();
            first.Exposure = 0;
            first.Tilt = 0;
            foreach (var s in first.Sliders())
            {
                texts.Add(s.Label);
                texts.Add(s.Show(s.Get()));
            }
            Assert.Equal(Strings(run.GetProperty("texts"))[..6], texts);
            camera.Close();
            var after = run.GetProperty("after");
            Assert.Equal((1.0, Text(after, "cam")), (g.Pipeline.ExposureBias, flight.Cam));
            if (mode == "eva") Assert.Equal(Text(after, "view"), eva.View);
        }
    }

    [Fact]
    public void PhotoCamera_WideView_KeepsToTheSlider()
    {
        // 90° would be 12 mm: the slider begins at 14 mm, and so does the picture.
        var g = new GameCore(new MemoryStorage(), 1);
        g.View.Pos = new DVec3(0, 0, 2e6);
        g.View.Fov = 90;
        var camera = new PhotoCamera(g);
        Assert.Equal(14, camera.FocalLength);
        camera.Tick(1 / 60.0);
        Near(2 * Math.Atan(12 / 14.0) / MathX.Deg, g.View.Fov, 1e-9);
    }

    // ---------- Loading screen ----------

    [Fact]
    public void LoadingScreen_WaitsForThePicture()
    {
        var b = new BootProgress();
        Assert.Equal("0 %", b.Percent);
        b.Stage(3, 6, "shipView");
        Assert.Equal("Kormoran", b.What);
        Assert.Equal(0.55 * 3 / 6 * 0.9, b.Shown, 1e-12);
        b.Stage(5, 6, "guide");
        Assert.Equal("Bordsysteme", b.What);

        // Every system is ready, the picture is not: it never gets beyond its share, however long that takes.
        for (var i = 0; i < 600; i++)
        {
            var before = b.Shown;
            b.Tick(1 / 60.0, true, 0.5);
            Assert.True(b.Shown >= before);
        }
        Assert.False(b.Done);
        Assert.Equal("Erde und Kormoran", b.What);
        Assert.Equal(0.55 + 0.44 * 0.5, b.Shown, 0.005);
        Loc.Lang = Lang.En;
        Assert.Equal("Earth and Kormoran", b.What);
        Assert.Equal("77%", b.Percent);
        Loc.Lang = Lang.De;

        // Once everything is there it runs to the end, but not before the picture has stood for a moment.
        var time = 0.0;
        while (!b.Done && time < 10)
        {
            b.Tick(1 / 60.0, true, 1);
            time += 1 / 60.0;
        }
        Assert.InRange(time, 0.45, 2);
    }

    [Fact]
    public void LoadingScreen_DoesNotWaitForever()
    {
        var b = new BootProgress();
        var time = 0.0;
        while (!b.Done && time < 100)
        {
            b.Tick(1 / 60.0, true, 0.2);
            time += 1 / 60.0;
        }
        Assert.InRange(time, 45, 47);
    }
}
