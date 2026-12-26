using System.Text.Json;
using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World;
using Xunit.Abstractions;
using static Echolot.Tests.Golden;

namespace Echolot.Tests;

/// <summary>The dive under Europa against goldens/dive.json.gz, which holds two scripted dives of the browser version's own dive.ts.</summary>
public class DiveTests(ITestOutputHelper output)
{
    private static readonly Lazy<JsonElement> Data = new(() => Load("dive"));
    private static readonly Lazy<IceUnderside> Ice = new(LoadIce);

    private static IceUnderside LoadIce()
    {
        using GlbFile a = new(Geometry("ice_ceiling_a")), b = new(Geometry("ice_ceiling_b"));
        return new IceUnderside(a, b);
    }

    /// <summary>The files the game itself reads.</summary>
    private static byte[] Geometry(string name) => File.ReadAllBytes(PathOf("game", "assets", "props", name + ".geometry"));

    private sealed class FakeStory : IStoryGoal
    {
        public string Name => "story";
        public Goal Goal { get; set; } = new() { Kind = "wait" };
        public Goal ActiveGoal => Goal;
        public bool Recovering => false;
        public bool Done => false;
        public bool Cine { get; set; }
        public bool Choosing => false;
        public Func<DVec3?>? Look;
        public DVec3? LookAt => Look?.Invoke();
    }

    private sealed class FakeUi : IUi
    {
        public readonly List<string> Notes = [];
        public string Name => "ui";
        public bool MenuOpen => false;
        public void Notify(string text, string kind) => Notes.Add(text);
        public GameTask Fade(double to, double seconds, DVec3? color) => GameTask.Completed;
        public void Subtitle(string who, string text, double seconds) { }
        public void Objective(string? text, string? hint) { }
        public void Prompt(string id, string? text, PromptOpts? opts) { }
        public void Marker(string id, MarkerDef? marker) { }
        public GameTask Title(string big, string? small, double seconds) => GameTask.Completed;
        public GameTask<string> Choice(string question, IReadOnlyList<ChoiceOption> options) => GameTask.FromResult("");
        public void Letterbox(bool on) { }
        public void Hud(bool visible) { }
        public GameTask Credits() => GameTask.Completed;
        public void OpenMap() { }
        public void OpenLog(string? id) { }
    }

    /// <summary>Counts what is asked of the picture.</summary>
    private sealed class FakeScene : IDiveScene
    {
        public readonly List<string> Calls = [];
        public GameTask Load() => Told("load");
        public GameTask Warm() => Told("warm");
        public void Show(bool on) => Calls.Add(on ? "show" : "hide");
        public void Unload() => Calls.Add("unload");

        private GameTask Told(string what)
        {
            Calls.Add(what);
            return GameTask.Completed;
        }
    }

    private sealed class Bench
    {
        public readonly GameCore G = new(new MemoryStorage(), 12345);
        public readonly FakeStory Story = new();
        public readonly FakeUi Ui = new();
        public readonly FakeScene Scene = new();
        public readonly Dive Dive;
        public readonly List<(int Tick, string Name, JsonNode? Data)> Events = [];
        public int Tick;

        public Bench(uint seed = 12345)
        {
            G.Rng = new Rng(seed);
            G.SetRef("europa");
            G.SetMode("eva");
            G.Add(new Guide(G));
            Dive = G.Add(new Dive(G, () => GameTask.FromResult(Ice.Value)) { Scene = Scene });
            G.Add(Story);
            G.Add(Ui);
            G.Input.Locked = true;
            G.Warn = (what, e) => Assert.Fail($"{what}: {e}");
            foreach (var s in G.Systems) s.Init();
            G.Tasks.Run();
            G.Events.Tap = (name, data) => Events.Add((Tick, name, StoryBench.Plain(data)));
        }

        /// <param name="before">What happens in this frame before the systems move.</param>
        public void Step(Action? before = null)
        {
            Tick++;
            before?.Invoke();
            G.Step(1 / 30.0);
        }

        /// <summary>Goes down and waits until the capsule can be steered.</summary>
        public GameTask Down()
        {
            var begun = Dive.Begin();
            G.Tasks.Run();
            while (Dive.Phase != DivePhase.Water) Step();
            return begun;
        }
    }

    // ---------- Shapes ----------

    [Fact]
    public void Shapes_MatchWeb()
    {
        var shapes = Data.Value.GetProperty("shapes");
        foreach (var p in shapes.Items("points"))
        {
            double x = p[0].D(), z = p[1].D();
            var what = $"({x:0.0}, {z:0.0})";
            Near(p[2].D(), Ice.Value.HeightAt(x, z), 1e-9, 1, "ice " + what);
            Near(p[3].D(), DiveLayout.CeilingLarge(x, z), 1e-11, 1, "large shape " + what);
            Near(p[4].D(), DiveLayout.FloorY(x, z), 1e-11, 1, "floor " + what);
            var near = DiveLayout.NearRoute(x, z);
            Near(new DVec3(p[5].D(), p[6].D(), 0), new DVec3(near.D, near.S, 0), 1e-11, 1, "way " + what);
            Near(new DVec3(p[7].D(), 0, p[8].D()), new DVec3(near.X, 0, near.Z), 1e-11, 1, "nearest point " + what);
        }
        foreach (var r in shapes.Items("route")) Near(new DVec3(r[1].D(), r[2].D(), r[3].D()), DiveLayout.RouteAt(r[0].D()), 1e-11, 1, "route");
        var i = 0;
        foreach (var e in shapes.Items("spires"))
        {
            var s = DiveLayout.Spires[i++];
            double[] mine = [s.X, s.Z, s.Y, s.H, s.R, s.Variant, s.Turn, DiveLayout.SpireR(s, s.Y + 3), DiveLayout.SpireR(s, s.Y + s.H * 0.9)];
            for (var k = 0; k < mine.Length; k++) Near(e[k].D(), mine[k], 1e-10, 1, $"chimney {i} column {k}");
        }
        Assert.Equal(DiveLayout.Spires.Length, i);
        var wreck = new NereusWreck(Ice.Value);
        Near(shapes.V("nereus"), wreck.Pos, 1e-10, 1, "wreck");
        Near(shapes.V("middle"), wreck.Middle, 1e-10, 1, "middle of the wreck");
        Near(shapes.D("grazeY"), Ice.Value.HeightAt(DiveLayout.Graze.X, DiveLayout.Graze.Z), 1e-9, 1, "grazers");
    }

    // ---------- Whole dives ----------

    [Theory]
    [InlineData("story")]
    [InlineData("rough")]
    public void Dive_MatchesWeb(string name)
    {
        var golden = Data.Value.Items("dives").Single(d => d.S("name") == name);
        var b = new Bench((uint)golden.D("seed"));
        var dive = b.Dive;
        var script = golden.Items("script").ToArray();
        var samples = golden.Items("samples").ToArray();
        var water = -1;
        var next = 0;
        double lookX = 0, lookY = 0;
        var worst = new Dictionary<string, double>();
        b.G.Events.On("dive:water", _ => water = b.Tick);
        if (golden.D("say") > 0) b.G.Events.Emit("say", new SayStart("m5_04", "lot", golden.D("say")));
        b.Events.Clear();
        _ = dive.Begin();
        b.G.Tasks.Run();
        var seen = 0;
        GameTask? end = null;
        while (end?.IsDone != true && b.Tick < 9000)
        {
            b.Step(() =>
            {
                while (water >= 0 && next < script.Length && b.Tick - water - 1 >= Math.Round(script[next].D("t") * 30)) Cue(script[next++]);
                b.G.Input.MouseDX = lookX / 30 / 0.0021;
                b.G.Input.MouseDY = lookY / 30 / 0.0021;
            });
            if (seen < samples.Length && (int)samples[seen].D("tick") == b.Tick) Compare(samples[seen++]);
        }
        Assert.Equal(samples.Length, seen);
        output.WriteLine(string.Join("\n", worst.Select(w => $"{w.Key,-12} {w.Value:0.0e0}")));

        Assert.Equal((int)golden.D("water"), water);
        CompareEvents(golden, b);
        Assert.Equal(golden.Items("notes").Select(n => n.GetString()), b.Ui.Notes);
        Assert.Equal(["load", "show", "warm", "hide"], b.Scene.Calls);

        void Cue(JsonElement q)
        {
            var input = b.G.Input;
            input.Virtual.Clear();
            if (q.TryGetProperty("hold", out var hold)) foreach (var k in hold.EnumerateObject()) input.Virtual[k.Name] = k.Value.D();
            var look = q.TryGetProperty("look", out var l) ? l : default;
            (lookX, lookY) = look.ValueKind == JsonValueKind.Object ? (look.D("x"), look.D("y")) : (0, 0);
            if (q.TryGetProperty("press", out var press)) foreach (var k in press.EnumerateArray()) input.Press(k.GetString()!);
            if (q.TryGetProperty("goal", out var goal)) b.Story.Goal = new Goal { Kind = "dive", R = goal.D("r"), Pos = Place(goal) };
            if (q.TryGetProperty("cine", out var cine)) b.Story.Cine = cine.GetBoolean();
            if (q.TryGetProperty("lookAt", out var at)) b.Story.Look = at.GetString() is { } anchor ? () => dive.Anchor(anchor) : null;
            if (q.TryGetProperty("api", out var api)) foreach (var a in api.EnumerateArray()) dive.Call(a.GetString()!);
            if (q.TryGetProperty("cue", out var cue)) b.G.Events.Emit("cue", new IdEvent(cue.GetString()!));
            if (q.TryGetProperty("end", out _)) end = dive.End();
        }

        Func<DVec3?> Place(JsonElement goal)
        {
            if (goal.TryGetProperty("anchor", out var anchor))
            {
                var which = anchor.GetString()!;
                return () => dive.Anchor(which);
            }
            var p = goal.V("at") + new DVec3(0, DiveLayout.RY, 0);
            return () => p;
        }

        void Check(string what, double expected, double actual, double tolerance)
        {
            var off = Math.Abs(expected - actual);
            worst[what] = Math.Max(worst.GetValueOrDefault(what), off);
            Assert.True(off <= tolerance, $"{name}, tick {b.Tick}, {what}: expected {expected:R}, got {actual:R}");
        }

        void CheckAll(string what, JsonElement expected, double[] actual, double tolerance)
        {
            Assert.Equal(expected.GetArrayLength(), actual.Length);
            for (var i = 0; i < actual.Length; i++) Check(what, expected[i].D(), actual[i], tolerance);
        }

        void Compare(JsonElement s)
        {
            var g = b.G;
            var v = g.View;
            var w = dive.Water;
            Assert.Equal(s.S("phase"), dive.Phase.ToString().ToLowerInvariant());
            Assert.Equal(s.S("singing"), dive.Singers.State.ToString().ToLowerInvariant());
            CheckAll("pos", s.GetProperty("pos"), List(dive.Local), 1e-6);
            CheckAll("vel", s.GetProperty("vel"), List(dive.Vel), 1e-6);
            CheckAll("quat", s.GetProperty("quat"), [dive.Quat.X, dive.Quat.Y, dive.Quat.Z, dive.Quat.W], 1e-7);
            CheckAll("viewPos", s.GetProperty("viewPos"), List(v.Pos - new DVec3(0, DiveLayout.RY, 0)), 1e-6);
            CheckAll("viewQuat", s.GetProperty("viewQuat"), [v.Quat.X, v.Quat.Y, v.Quat.Z, v.Quat.W], 1e-7);
            var n = s.GetProperty("numbers");
            double[] mine =
            [
                dive.Depth, dive.Thrust, dive.CeilingDistance, dive.FloorDistance, dive.LampLevel, dive.AimDistance, g.Lamps[0].Intensity, dive.Glow.Intensity,
                dive.Wreck.Light.Intensity, v.Fov, w.Awake, dive.Singers.Swim.Glow, dive.Singers.Closest,
            ];
            string[] names = ["depth", "thrust", "ceiling", "floor", "lamps", "aim", "intensity", "glow light", "wreck light", "fov", "awake", "glow", "closest"];
            for (var i = 0; i < mine.Length; i++) Check(names[i], n[i].D(), mine[i], 1e-5);
            CheckAll("lamp", s.GetProperty("lamp"), [.. List(g.Lamps[0].Position), .. List(g.Lamps[0].Target)], 1e-6);
            CheckAll("sky", s.GetProperty("sky"), List(g.Light.AmbientSky), 1e-9);
            CheckAll("glow place", s.GetProperty("bio"), List(dive.Glow.Position), 1e-6);
            CheckAll("drift", s.GetProperty("drift"), List(dive.SnowDrift), 1e-6);
            for (var i = 0; i < 5; i++)
            {
                var a = dive.Singers.Swim.Bodies[i];
                CheckAll("singers", s.GetProperty("singers")[i], [.. List(a.Position), .. List(a.Spine[11]), a.SpineRoll[31], a.Veil, a.FinPhase, a.Near ? 1 : 0], 1e-5);
            }
            for (var i = 0; i < 6; i++) CheckAll("halos", s.GetProperty("halos")[i], List(w.BioColor[i]), 1e-7);
            for (var i = 0; i < 3; i++)
            {
                var shell = s.GetProperty("shells")[i];
                CheckAll("shells", shell, [.. List(w.ShellColor[i]), w.ShellRadius[i]], 1e-7);
            }
            Check("bubble sizes", s.GetProperty("bubbles")[0].D(), Sum(dive.Bubbles.Sizes), 1e-4);
            Check("bubbles", s.GetProperty("bubbles")[1].D(), Sum(dive.Bubbles.Positions), 1e-2);
        }
    }

    private static double[] List(in DVec3 v) => [v.X, v.Y, v.Z];
    private static double Sum(float[] values) => values.Sum(v => (double)v);

    private static void CompareEvents(JsonElement golden, Bench b)
    {
        var wanted = golden.Items("events").ToArray();
        var names = wanted.Select(e => e[1].GetString()!).ToHashSet();
        var got = b.Events.Where(e => names.Contains(e.Name) || e.Name.StartsWith("dive:")).ToArray();
        Assert.Equal(wanted.Select(e => $"{e[0].D()} {e[1].GetString()}"), got.Select(e => $"{e.Tick} {e.Name}"));
        for (var i = 0; i < wanted.Length; i++) Same(wanted[i][2], got[i].Data, $"{wanted[i][1]} at {wanted[i][0]}");
    }

    private static void Same(JsonElement expected, JsonNode? actual, string what)
    {
        switch (expected.ValueKind)
        {
            case JsonValueKind.Null: Assert.True(actual is null, what); break;
            case JsonValueKind.Number: Near(expected.D(), actual!.GetValue<double>(), 1e-6, 1, what); break;
            case JsonValueKind.Array:
                for (var i = 0; i < expected.GetArrayLength(); i++) Same(expected[i], actual![i], what);
                break;
            case JsonValueKind.Object:
                foreach (var p in expected.EnumerateObject()) Same(p.Value, actual![p.Name], $"{what}.{p.Name}");
                break;
            case JsonValueKind.String: Assert.Equal(expected.GetString(), actual!.GetValue<string>()); break;
            default: Assert.Equal(expected.GetBoolean(), actual!.GetValue<bool>()); break;
        }
    }

    // ---------- What the scripts do not reach ----------

    [Fact]
    public void Leaving_RestoresPictureAndLamps()
    {
        var b = new Bench();
        var p = b.G.Pipeline;
        (p.ExpMin, p.ExposureBias, p.AdaptRate, p.Vignette) = (0.1, 1.3, 0.9, 0.3);
        b.Down();
        Assert.Equal((0.42, 1.35, 0.5, 1.06, 0.07, 1.0, 0.8), (p.ExpMin, p.ExpMax, p.Vignette, p.Saturation, p.BloomK, p.ExposureBias, p.AdaptRate));
        // The mode is changed from outside, as when a saved game is loaded.
        b.G.SetMode("menu");
        Assert.False(b.Dive.Active);
        Assert.Equal((0.1, 1.3, 0.9, 0.3), (p.ExpMin, p.ExposureBias, p.AdaptRate, p.Vignette));
        Assert.All(b.G.Lamps, l => Assert.Equal((0, DVec3.One), (l.Intensity, l.Color)));
        Assert.Equal("menu", b.G.Mode);
        Assert.Equal("hide", b.Scene.Calls[^1]);
    }

    [Fact]
    public void LeavingEuropa_FreesTheScene_AndItLoadsAgain()
    {
        var b = new Bench();
        b.G.Events.Emit("touchdown", new Touchdown(1, false));
        b.G.Tasks.Run();
        Assert.True(b.Dive.Ready);
        b.G.SetRef("ganymede");
        Assert.False(b.Dive.Ready);
        Assert.Null(b.Dive.Anchor("nereus"));
        b.G.SetRef("europa");
        b.G.Events.Emit("touchdown", new Touchdown(1, false));
        b.G.Tasks.Run();
        Assert.True(b.Dive.Ready);
        Assert.Equal(["load", "unload", "load"], b.Scene.Calls);
    }

    [Fact]
    public void FailedLoading_LeavesThePlayerOnTheIce_AndCanBeRepeated()
    {
        var b = new Bench();
        var fail = true;
        var warnings = new List<string>();
        b.G.Warn = (what, e) => warnings.Add($"{what}: {e?.Message}");
        var dive = new Dive(b.G, () => fail ? throw new IOException("no file") : GameTask.FromResult(Ice.Value));
        var begun = dive.Begin();
        b.G.Tasks.Run();
        Assert.IsType<IOException>(begun.Error);
        Assert.Equal((DivePhase.Off, "eva"), (dive.Phase, b.G.Mode));
        Assert.All(warnings, w => Assert.Contains("no file", w));
        fail = false;
        dive.Begin();
        b.G.Tasks.Run();
        Assert.Equal(DivePhase.Descent, dive.Phase);
    }

    /// <summary>Depth and heading in the interface come from the dive itself (Hud.dive in src/ui/hud.ts).</summary>
    [Fact]
    public void Interface_ShowsDepthAndHeadingOfTheDive()
    {
        var b = new Bench();
        b.Down();
        var hud = new Core.Ui.Readouts(b.G, new Core.Ui.HudSources());
        foreach (var yaw in (double[])[0.5, 2.5])
        {
            b.Dive.Put(new DVec3(20, DiveLayout.RY - 25, -90), yaw);
            for (var i = 0; i < 10; i++)
            {
                b.Step();
                hud.Update();
            }
            Assert.True(hud.Diving);
            Assert.Equal(Math.Round(b.Dive.Depth).ToString(), string.Concat(hud.Depth.Text.Where(char.IsDigit)));
            Assert.Equal(Math.Round(DiveLayout.Ice + 25), b.Dive.Depth, 0);
            // The capsule sways a little around the direction in which it is steered.
            Assert.InRange(double.Parse(hud.DiveHeading.Text[..3]) - yaw / MathX.Deg, -3, 3);
        }
    }

    /// <summary>
    /// The two dives of goldens/views.json, driven like godot/tools/views.mjs and shots.mjs did it: 120 steps of 1/30 s while
    /// the exposure settled come on top of those of the view. The recording started its clock at 100 s, the picture needed 28
    /// steps to become black, and then time stood still for a few steps while the materials were made: the animals pause for
    /// the beat, so where they are depends on all of this.
    /// </summary>
    [Theory]
    [InlineData("dive_grazers", "graze", 1.5, -3.6, 6.5, 40, false)]
    [InlineData("dive_reveal", "nereus", -4.4, -4.4, 7.4, 420, true)]
    public void ReferenceViews_EndWhereTheyWereRecorded(string name, string anchor, double x, double y, double z, int frames, bool reveal)
    {
        var view = Golden.Load("views").GetProperty("views").GetProperty(name);
        var b = new Bench();
        b.G.Time = 100 + 28 / 30.0;
        _ = b.Dive.Begin();
        b.G.Tasks.Run();
        for (var i = 0; i < 6; i++) b.G.Step(1e-9);
        while (b.Dive.Phase != DivePhase.Water) b.Step();
        b.G.Time = view.D("time") - (frames + 120) / 30.0;
        var a = b.Dive.Anchor(anchor)!.Value;
        var from = a + new DVec3(x, y, z);
        var d = a - from;
        b.Dive.Put(from, Math.Atan2(d.X, -d.Z), Math.Atan2(d.Y, MathX.Hypot(d.X, d.Z)));
        if (reveal) b.Dive.Call("reveal");
        for (var i = 0; i < frames + 120; i++) b.G.Step(1 / 30.0);
        var pos = (b.Dive.Pos - view.GetProperty("dive").V("pos")).Length;
        var eye = (b.G.View.Pos - view.GetProperty("camera").V("pos")).Length;
        var singer = (b.Dive.Singers.Lead - view.GetProperty("dive").V("lead")).Length;
        output.WriteLine($"RES {name}: capsule {pos:E2} m, eye {eye:E2} m, first singer {singer:E2} m");
        Assert.InRange(singer, 0, 1e-6);
        Assert.InRange(pos, 0, 1e-6);
        Assert.InRange(eye, 0, 1e-6);
        Assert.Equal(view.GetProperty("camera").D("fov"), b.G.View.Fov, 1e-9);
    }

    /// <summary>put() of the browser version, with the look the reference views need.</summary>
    [Fact]
    public void Put_StandsStillWhereItIsTold()
    {
        var b = new Bench();
        b.Down();
        var at = b.Dive.Anchor("graze")!.Value + new DVec3(1.5, -3.6, 6.5);
        b.Dive.Put(at, 0.4, 0.3);
        Assert.Equal((at, DVec3.Zero), (b.Dive.Pos, b.Dive.Vel));
        Near(new DVec3(Math.Sin(0.4) * Math.Cos(0.3), Math.Sin(0.3), -Math.Cos(0.4) * Math.Cos(0.3)), b.Dive.Forward, 1e-12, 1, "direction");
    }

    [Fact]
    public void Grazers_MoveOnlyWhileTheCapsuleIsNear()
    {
        var b = new Bench();
        b.Down();
        b.G.Settings.Quality = "hoch";
        Assert.Equal(14, b.Dive.Grazers.Flock.Length);
        var gait = b.Dive.Grazers.Flock[0].Gait;
        b.Step();
        Assert.False(b.Dive.GrazersShown);
        Assert.Equal(gait, b.Dive.Grazers.Flock[0].Gait);
        b.Dive.Put(b.Dive.Anchor("graze")!.Value + new DVec3(0.5, -2, 1.5), 0);
        for (var i = 0; i < 30; i++) b.Step();
        Assert.True(b.Dive.GrazersShown);
        Assert.Contains(b.Dive.Grazers.Flock, a => a.Gait != gait);
        Assert.Equal(b.Dive.Water.Beat, b.Dive.Grazers.Beat);
        // The nearest ones are drawn finely, all others coarsely, and none twice.
        Assert.Equal(14, b.Dive.Grazers.Near.Count + b.Dive.Grazers.Far.Count);
        Assert.True(b.Dive.Grazers.Near.Count > 0);
    }

    [Fact]
    public void Frame_AllocatesNothing()
    {
        var b = new Bench();
        b.Down();
        b.G.Input.Virtual["forward"] = 1;
        for (var i = 0; i < 200; i++) b.Step();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 300; i++)
        {
            b.Dive.Update(1 / 60.0);
            b.Dive.Late(1 / 60.0);
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void FrameAtTheGrazers_AllocatesNothing()
    {
        var b = new Bench();
        b.Down();
        b.Dive.Put(b.Dive.Anchor("graze")!.Value + new DVec3(1.5, -3.6, 6.5), 0);
        for (var i = 0; i < 200; i++) b.Step();
        Assert.True(b.Dive.GrazersShown);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 300; i++)
        {
            b.Dive.Update(1 / 60.0);
            b.Dive.Late(1 / 60.0);
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
