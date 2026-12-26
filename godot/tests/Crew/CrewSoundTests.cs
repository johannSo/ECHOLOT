using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Audio;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Tests.Audio;
using Xunit.Abstractions;

namespace Echolot.Tests.Crew;

/// <summary>
/// The sounds of the crew against the real classes of the browser version (goldens/crewsound.json.gz): signs, votes, shared ignition,
/// kept line, steps of the others in vacuum and in air, ropes, capsules. Together with the real sound direction of the port.
/// </summary>
public sealed class CrewSoundTests(ITestOutputHelper output) : IDisposable
{
    private static readonly Lazy<JsonElement> Data = new(() => Golden.Load("crewsound"));
    private const double Dt = 1 / 30.0;

    /// <summary>The next test on this thread finds the beat as it was.</summary>
    public void Dispose() => Rhythm.Reset();

    private sealed record Asked(string What, string Id, object?[] Values, (string, object)[]? Options = null)
    {
        public override string ToString() => $"{What} {Id} [{string.Join(", ", Values)}] {string.Join(", ", (Options ?? []).Select(o => $"{o.Item1}={o.Item2}"))}";
    }

    /// <summary>The silent engine of godot/tools/goldens/crewsound.ts.</summary>
    private sealed class TapeEngine(GameCore g) : SilentEngine(g)
    {
        public readonly Queue<Asked> Calls = new();
        public readonly Dictionary<string, (Category Bus, Func<int, float[]> Make)> Made = [];
        public readonly Dictionary<string, Lasting> Loops = [];
        public int Frame;
        public bool Speaks;

        public override double Now => Frame * Dt;
        public override bool IsVoicePlaying => Speaks;
        /// <summary>Needs no manifest: the length of a piece is not heard here.</summary>
        public override int TrackBars(string id) => 0;
        public override void Define(string id, Category bus, Func<int, float[]> make) => Made.Add(id, (bus, make));
        protected override void OnPlay(string id, in PlayOptions o) => Calls.Enqueue(new Asked("p", id, [], WebCalls.Of(o)));

        public override ILoop Loop(string id, string? key = null, in LoopOptions o = default)
        {
            key ??= id;
            if (Loops.TryGetValue(key, out var known)) return known;
            if (o != default) Calls.Enqueue(new Asked("b", key, [o.Bus is { } bus ? WebCalls.Name(bus) : null, o.Pan, o.Phase]));
            return Loops[key] = new Lasting(this, id, key);
        }

        internal sealed class Lasting(TapeEngine e, string id, string key) : ILoop
        {
            private LoopSettings? _last;

            /// <summary>Only what is new, and everything from time to time.</summary>
            public void Set(in LoopSettings p)
            {
                if (e.Frame % 15 != 0 && _last is { } last && Same(p, last)) return;
                _last = p;
                e.Calls.Enqueue(new Asked("l", key, [id, p.Gain, p.Rate, p.Lowpass, p.Pan, p.T]));
            }

            /// <summary>The recorder compares ten digits.</summary>
            private static bool Same(in LoopSettings a, in LoopSettings b) =>
                Text(a.Gain) == Text(b.Gain) && Text(a.Rate) == Text(b.Rate) && Text(a.Lowpass) == Text(b.Lowpass) && Text(a.Pan) == Text(b.Pan) && Text(a.T) == Text(b.T);
            private static string? Text(double? x) => x?.ToString("E9");

            public void Stop(double fade = 0.4)
            {
                e.Calls.Enqueue(new Asked("x", key, [fade]));
                e.Loops.Remove(key);
            }
        }
    }

    private sealed class Berth : ILobby
    {
        public bool Started { get; set; } = true;
        public string Code => "";
        public bool Locked => false;
        public bool SameRoom => false;
        public bool Waiting => false;
        public bool Memory => false;
        public Refusal? Refused => null;
        public void Name(string name) { }
        public void Pick(Who? who) { }
        public void Ready(bool on) { }
        public void Lock(bool on) { }
        public void Room(bool on) { }
        public void Kick(int slot) { }
        public void CastOff(CastOff how, string? id = null) { }
        public Journey? Saved() => null;
        public IReadOnlyList<Journey> Journeys() => [];
    }

    /// <summary>Four at the table, own slot 0, with the real sound direction and the real sounds of the crew.</summary>
    private sealed class Stage : IDisposable
    {
        public readonly GameCore G = new(new MemoryStorage(), 99);
        public readonly FakeCrew Crew;
        public readonly Berth Berth = new();
        public readonly ScriptedEar Ear;
        public readonly TapeEngine Engine;
        public readonly Sound Sound;
        public readonly CrewSound Signs;

        /// <param name="other">Instead of the engine that writes everything down; then the readings are those of the game.</param>
        public Stage(Func<GameCore, SilentEngine>? other = null)
        {
            G.Warn = (what, e) => Assert.Fail($"{what}: {e}");
            Engine = new TapeEngine(G);
            Ear = new ScriptedEar(G);
            Sound = G.Add(new Sound(G, other?.Invoke(G) ?? Engine, new Rng(12345), other is null ? Ear : null));
            Crew = new FakeCrew(G, 4, 0) { Berth = Berth };
            Crew.Voice = Signs = new CrewSound(G);
            _ = Signs.Init();
            G.Tasks.Run();
            typeof(GameCore).GetProperty(nameof(GameCore.Mode))!.SetValue(G, "flight");
        }

        public void Dispose() => Sound.Dispose();

        public void Set(string key, JsonElement v)
        {
            switch (key)
            {
                case "running": Engine.IsRunning = v.GetBoolean(); break;
                case "speaks": Engine.Speaks = v.GetBoolean(); break;
                case "quiet": Crew.Quiet = v.GetBoolean(); break;
                case "atQuiet": Crew.At = Crew.At with { Quiet = v.GetBoolean() }; break;
                case "launch": Crew.SetLaunch(v.Maybe()); break;
                case "fast": Crew.Fast = v.GetBoolean(); break;
                case "started": Berth.Started = v.GetBoolean(); break;
                case "ignite" or "ignite2": Hold(key, [.. v.EnumerateArray().Select(x => x.GetInt32())]); break;
                case "skip": Vote(Signal.Skip, v); break;
                case "cruise": Vote(Signal.Cruise, v); break;
                case "m0" or "m1" or "m2" or "m3": Meet(key[1] - '0', v); break;
                default: Ear.Set(key, v); break;
            }
        }

        public void Hold(string key, params int[] slots)
        {
            Crew.Drop(key);
            foreach (var slot in slots) Crew.Claims(key, slot);
        }

        private void Vote(Signal signal, JsonElement all)
        {
            for (var slot = 0; slot < 4; slot++) Crew.Say(slot, signal, null);
            foreach (var x in all.EnumerateArray()) Crew.Say(x[0].GetInt32(), signal, x[1].Numbers());
        }

        private void Meet(int slot, JsonElement v)
        {
            if (v[0].GetInt32() == 0)
            {
                Crew.Remove(slot);
                return;
            }
            var m = Crew[slot];
            m.Who = CrewTables.WhoOf(v[2].GetString())!.Value;
            (m.Lost, m.Gap, m.Ready) = (v[3].GetBoolean(), v[4].GetDouble(), v[5].GetBoolean());
            var b = v[6];
            m.Body = b.ValueKind == JsonValueKind.Null ? null : new CrewBody
            {
                Pos = b[0].V(), Vel = b[1].V(), Up = b[2].V(), State = Enum.Parse<EvaState>(b[3].GetString()!, true),
                Gait = new CrewGait
                {
                    Phase = b[4].GetDouble(), Right = b[5].GetDouble(), Move = b[6].GetDouble(), Speed = b[7].GetDouble(), Lope = b[8].GetDouble(),
                },
                Dive = b[9].GetBoolean(),
            };
        }

        public void Emit(string name, JsonElement p) => G.Events.Emit(name, name switch
        {
            "crew" => new CrewEvent(p.S("kind"), p.GetProperty("slot").GetInt32()),
            "story" => new StoryStep(p.S("step"), p.S("stage"), p.S("title")),
            "step" => new StepEvent
            {
                Kind = Enum.Parse<StepKind>(p.S("kind"), true), Foot = Enum.Parse<Foot>(p.S("foot")),
                Surface = Enum.Parse<Surface>(p.S("surface"), true), Power = p.D("power"),
            },
            "storm" => new StormEvent(p.S("kind"), null),
            "dive:ping" => new DivePingEvent(p.D("d")),
            "paused" => p.GetBoolean(),
            _ => throw new InvalidOperationException($"no payload for {name}"),
        });
    }

    public static TheoryData<string> Scenes => ["signs", "votes", "engines", "moon", "mars", "titan", "dive"];

    [Theory]
    [MemberData(nameof(Scenes))]
    public void Sound_MatchesWeb(string scene)
    {
        using var s = new Stage();
        var tape = Data.Value.GetProperty("scenes").GetProperty(scene);
        var calls = s.Engine.Calls;
        int at = 0, equal = 0, sent = 0;
        calls.Clear();
        foreach (var e in tape.EnumerateArray())
        {
            var what = e[0].GetString()!;
            if (what is "t" or "s" or "c" or "i" or "e" or "h" or "u" && calls.TryPeek(out var extra)) Assert.Fail($"{scene} [{at}]: not in the browser version: {extra}{Around()}");
            switch (what)
            {
                case "t":
                    s.Engine.Frame = e[1].GetInt32();
                    s.Crew.Clock = s.Engine.Now;
                    break;
                case "s":
                    foreach (var p in e[1].EnumerateObject()) s.Set(p.Name, p.Value);
                    break;
                case "c":
                    s.Signs.Crew(e[1].GetString()!, e[2].ValueKind == JsonValueKind.Null ? null : e[2].V(), e[3].ValueKind == JsonValueKind.Null ? null : e[3].GetInt32());
                    break;
                case "i": s.Signs.Ignition(e[1].GetInt32()); break;
                case "e": s.Emit(e[1].GetString()!, e[2]); break;
                case "h": s.Crew.Hear(e[1].GetInt32(), Enum.Parse<EventKind>(e[2].GetString()!, true)); break;
                case "u": s.Signs.Update(e[1].GetDouble()); break;
                case "sent":
                    Assert.Equal(e[1].GetString(), s.Crew.Sent[sent++].Kind.ToString().ToLowerInvariant());
                    break;
                default:
                    Assert.True(calls.TryDequeue(out var got), $"{scene} [{at}]: nobody asks for {e}{Around()}");
                    Assert.True(Same(e, got), $"{scene} [{at}]\nweb  {e}\nport {got}{Around()}");
                    equal++;
                    break;
            }
            at++;
        }
        Assert.Empty(calls);
        Assert.Equal(sent, s.Crew.Sent.Count);
        output.WriteLine($"{scene}: {equal} calls equal");
        Assert.True(equal > 20);

        string Around() => string.Concat(Enumerable.Range(Math.Max(0, at - 6), Math.Min(at, 6) + 1).Select(i => $"\n  [{i}] {tape[i]}"));
    }

    private static bool Same(JsonElement want, Asked got)
    {
        if (want[0].GetString() != got.What || want[1].GetString() != got.Id) return false;
        return got.What switch
        {
            "p" => WebCalls.Difference(want[2], got.Options!) is null,
            "l" => want[2].GetString() == (string)got.Values[0]! && Enumerable.Range(0, 5).All(i => Number(want[3][i], got.Values[i + 1])),
            "b" => want[2].S("bus") == (string?)got.Values[0] &&
                want[2].GetProperty("pan").GetBoolean() == (bool)got.Values[1]! && Number(want[2].GetProperty("phase"), got.Values[2]),
            "x" => Number(want[2], got.Values[0] is 0.4 ? null : got.Values[0]),
            _ => false,
        };
    }

    private static bool Number(JsonElement want, object? got) =>
        got is double d ? want.ValueKind == JsonValueKind.Number && WebCalls.Same(want.GetDouble(), d) : want.ValueKind == JsonValueKind.Null;

    /// <summary>The calculated sounds, sample by sample.</summary>
    [Fact]
    public void Waves_MatchWeb()
    {
        using var s = new Stage();
        s.Signs.Crew("mark");
        var waves = Data.Value.GetProperty("waves").EnumerateObject().ToList();
        Assert.Equal(waves.Select(w => w.Name).Order(StringComparer.Ordinal), s.Engine.Made.Keys.Order(StringComparer.Ordinal));
        int whole = Data.Value.GetProperty("whole").GetInt32(), thin = Data.Value.GetProperty("thin").GetInt32();
        double worst = 0;
        foreach (var wave in waves)
        {
            var (bus, make) = s.Engine.Made[wave.Name];
            Assert.Equal(wave.Value.S("bus"), WebCalls.Name(bus));
            var x = make(Data.Value.GetProperty("rate").GetInt32());
            Assert.Equal(wave.Value.GetProperty("frames").GetInt32(), x.Length);
            Assert.Equal(wave.Value.D("energy"), x.Sum(v => (double)v * v), 1e-4);
            worst = Math.Max(worst, AudioGolden.Compare(wave.Value.GetProperty("head").Floats(), x, 1, 1e-6, wave.Name));
            worst = Math.Max(worst, AudioGolden.Compare(wave.Value.GetProperty("rest").Floats(), x.AsSpan(whole), thin, 1e-6, wave.Name));
        }
        output.WriteLine($"{waves.Count} sounds, largest difference {worst:E1}");
    }

    /// <summary>The real engine plays a calculated sound like a file.</summary>
    [Fact]
    public void Engine_PlaysTheSigns()
    {
        var g = new GameCore(new MemoryStorage(), 1) { Warn = (what, e) => Assert.Fail($"{what}: {e}") };
        // The manifest is empty: whatever the direction itself wants to hear is missing.
        using var engine = new AudioEngine(new FakeFiles(), new AudioManifest(), new Rng(1), (_, _) => { }) { Clock = ClockSource.Offline };
        using var sound = g.Add(new Sound(g, engine, new Rng(1)));
        g.Tasks.Run();
        var crew = new FakeCrew(g, 2, 0) { Berth = new Berth() };
        var signs = new CrewSound(g);
        crew.Voice = signs;
        _ = signs.Init();
        g.SetMode("flight");
        signs.Crew("mark");
        g.Tasks.Run();
        var x = new float[9600];
        engine.Mixer!.Render(x);
        Assert.InRange(x.Max(Math.Abs), 0.005, 0.5);
    }

    /// <summary>The two places in the sound direction that ask for a crew: alone, everything is as loud as before.</summary>
    [Fact]
    public void Alone_TheMastCreaksAtFullVolumeAndStepsAreHeard()
    {
        double Creak(bool alone)
        {
            using var s = new Stage();
            if (alone) s.G.Crew = null;
            s.G.Events.Emit("storm", new StormEvent("creak", null));
            var gain = s.Engine.Calls.Single(c => c.Id == "mast_creak").Options!.Single(o => o.Item1 == "gain").Item2;
            s.Engine.Calls.Clear();
            s.G.Events.Emit("step", new StepEvent { Kind = StepKind.Walk, Power = 0.5 });
            Assert.Contains(s.Engine.Calls, c => c.Id == "step_regolith");
            return (double)gain;
        }
        // At 6 m, for no place is known.
        Assert.Equal(1 / (1 + Math.Pow(6 / 16.0, 1.5)), Creak(true), 1e-12);
        Assert.Equal(0.3 * Creak(true), Creak(false), 1e-12);
    }

    /// <summary>The same ground as the own boots, but not the metal they stand on.</summary>
    [Fact]
    public void Floor_IsNotTheMetalBelowMe()
    {
        var g = new GameCore(new MemoryStorage(), 1);
        var ear = new GameEar(g);
        Assert.Equal(Surface.Regolith, ear.Floor);
        var eva = g.Add(new Eva(g));
        (eva.FloorSurface, eva.Surface) = (Surface.Rock, Surface.Ice);
        Assert.Equal(Surface.Rock, ear.Floor);
        eva.FloorSurface = Surface.Metal;
        Assert.Equal(Surface.Ice, ear.Floor);
    }

    /// <summary>The story must run the same with any sound, and with a crew too: steps leave the generator of the game alone.</summary>
    [Fact]
    public void Steps_LeaveTheRandomNumbersOfTheGameAlone()
    {
        using var s = Walking("moon");
        for (var i = 0; i < 300; i++) Walk(s, i);
        Assert.Contains(s.Engine.Calls, c => c.Id == "step_regolith");
        Assert.Equal(new Rng(99).Next(), s.G.Rng.Next());
    }

    private static Stage Walking(string body, bool dive = false, Func<GameCore, SilentEngine>? engine = null)
    {
        var s = new Stage(engine);
        s.G.World.SetRef(body);
        s.G.View.Pos = DVec3.Zero;
        typeof(GameCore).GetProperty(nameof(GameCore.Mode))!.SetValue(s.G, dive ? "dive" : "eva");
        for (var slot = 0; slot < 4; slot++) s.Crew[slot].Body = new CrewBody { Dive = dive, Pos = new DVec3(slot, 0, 2) };
        return s;
    }

    private static void Walk(Stage s, int i)
    {
        s.Engine.Frame = i;
        for (var slot = 1; slot < 4; slot++)
        {
            var b = s.Crew[slot].Body!;
            b.Gait.Move = 1;
            b.Gait.Speed = 1.2;
            b.Gait.Phase = i * 0.021 % 1;
            b.Vel = new DVec3(1 + Math.Sin(i * 0.1), 0, 0);
        }
        s.Signs.Update(Dt);
        ((IGameSystem)s.Signs).Late(Dt);
    }

    /// <summary>
    /// Steps, capsules, votes, held ignition and a line that is kept: no new object in any frame. The engine here makes none either.
    /// </summary>
    [Fact]
    public void Frame_AllocatesNothing()
    {
        Measure("steps", "titan", false);
        Measure("capsules", "europa", true);

        void Measure(string what, string body, bool dive)
        {
            QuietEngine quiet = null!;
            using var s = Walking(body, dive, g => quiet = new QuietEngine(g));
            s.G.Ship.Pressure = 1.4e5;
            s.Crew.Say(2, Signal.Skip, 1);
            s.Crew.Say(1, Signal.Cruise, 4);
            s.Signs.Crew("line_noise");
            for (var i = 0; i < 200; i++) Frame(i);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 200; i < 1200; i++) Frame(i);
            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            output.WriteLine($"{what}: {bytes} bytes in 1000 frames, {quiet.Played} sounds and {quiet.Set} settings of loops");
            Assert.Equal(0, bytes);
            Assert.True(quiet.Set > 1000);
            if (!dive) Assert.True(quiet.Played > 50);

            void Frame(int i)
            {
                s.G.Time = i * Dt;
                if (i % 100 == 0) s.Signs.Ignition(3);
                for (var slot = 1; slot < 4; slot++) s.Crew[slot].Body!.Gait = new CrewGait { Move = 1, Speed = 1.2, Right = 0.5, Phase = i * 0.021 % 1 };
                s.Signs.Update(Dt);
                ((IGameSystem)s.Signs).Late(Dt);
            }
        }
    }

    /// <summary>Counts and makes nothing new.</summary>
    private sealed class QuietEngine(GameCore g) : SilentEngine(g), IShot, ILoop
    {
        public int Played, Set;

        public override IShot Play(string id, in PlayOptions o = default)
        {
            Played++;
            return this;
        }

        public override ILoop Loop(string id, string? key = null, in LoopOptions o = default) => this;
        void ILoop.Set(in LoopSettings p) => Set++;
        void ILoop.Stop(double fade) { }
        void IShot.Stop(double fade) { }
    }
}
