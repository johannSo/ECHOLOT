using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World;

namespace Echolot.Tests;

/// <summary>
/// Rebuild of tests/storysim.ts as godot/tools/goldens/story.ts uses it: the real game systems on gentle waves instead of
/// terrain, a display that records everything, 30 frames per second.
/// </summary>
internal sealed class StoryBench
{
    public const double Dt = 1 / 30.0;

    /// <summary>The bench of the browser version measures heights from the mean radius, also on flattened worlds.</summary>
    private sealed class RoundWorlds(IStorage storage, uint seed) : GameCore(storage, seed)
    {
        public override double EllipsoidRadius(in DVec3 p) => World.Ref.R;
    }

    public readonly record struct Entry(int Tick, string Name, JsonNode? Data);

    public GameCore G { get; }
    public StorySystem Story { get; }
    public FakeUi Ui { get; }
    public FakeDive Dive { get; }
    /// <summary>What the parameter "sound" has made.</summary>
    public ISound? Sound { get; }
    public int Tick { get; private set; }
    /// <summary>False: the ground below does not get finished.</summary>
    public bool GroundReady { get; set; } = true;
    /// <summary>So many seconds this computer needs for the ground of a new place.</summary>
    public double GroundSeconds { get; set; }
    /// <summary>Every event except "step", the calls to the display and the save game at every "save".</summary>
    public List<Entry> Events { get; } = [];
    public List<Entry> UiCalls => Ui.Calls;
    public List<Entry> Saves { get; } = [];
    public List<string> Warnings { get; } = [];

    /// <param name="storage">Holds the save game; null = empty.</param>
    /// <param name="without">Names of systems to leave out.</param>
    /// <param name="sound">Makes the sound; it runs in front of "interact" but hears every event last (godot/tools/goldens/score.ts).</param>
    /// <param name="record">Keeps every event; without it a long game of a crew needs far less memory.</param>
    /// <param name="deep">The dive counts from the centre of Europa, as the game does.</param>
    public StoryBench(
        IStorage? storage = null, IReadOnlyList<string>? without = null, Func<GameCore, ISound>? sound = null, uint seed = 12345, bool record = true, bool deep = false)
    {
        G = new RoundWorlds(storage ?? new MemoryStorage(), seed);
        G.Warn = (text, e) => Warnings.Add($"{text}: {e}");
        G.Host = new Ground(this);
        Ui = new FakeUi(this);
        G.Add(new Cruise(G) { Now = () => G.Time * 1000 });
        G.Add(new Guide(G));
        G.Add(new Flight(G));
        var sun = G.Add(new LampSun(G, null));
        G.Add(new Eva(G));
        Dive = G.Add(new FakeDive(G) { Deep = deep });
        G.Add(new LampSun(G, sun));
        var slot = sound is null ? null : G.Add(new SoundSlot());
        G.Add(new Interact(G));
        G.Add(new Scan(G));
        G.Add(new Receiver(G));
        Add(new Machines(G));
        Add(new Posts(G));
        Add(new IceFight(G));
        Add(new Jolts(G));
        Add(new Storm(G));
        G.Add(new Logbook(G));
        G.Add(Ui);
        Story = G.Add(new StorySystem(G));
        if (slot is not null) Sound = slot.Sound = sound!(G);
        _ = G.Init();
        G.Tasks.Run();
        G.SetMode("flight");
        if (record) G.Events.Tap = Record;

        void Add(IGameSystem system)
        {
            if (without?.Contains(system.Name) != true) G.Add(system);
        }
    }

    private sealed class SoundSlot : ISound
    {
        public ISound Sound = null!;
        public string Name => "sound";
        public void Update(double dt) => Sound.Update(dt);
        public void PreloadVoice(IReadOnlyList<string> ids) => Sound.PreloadVoice(ids);
        public GameTask<double> Voice(string id) => Sound.Voice(id);
        public void StopVoice() => Sound.StopVoice();
        public void Pulse(int voices, double level) => Sound.Pulse(voices, level);
        public void Knocks(in DVec3 pos) => Sound.Knocks(pos);
    }

    /// <summary>
    /// Without a renderer the bench of the browser version keeps the light of src/render/shared.ts at its first value: the
    /// lamp of the suit sees the sun along Y, whatever the time of day. Only the suit may see it so.
    /// </summary>
    private sealed class LampSun(GameCore g, LampSun? before) : IGameSystem
    {
        private DVec3 _true;
        public string Name => "lampSun";

        public void Update(double dt)
        {
            _true = g.World.SunDir;
            g.World.SunDir = before?._true ?? DVec3.UnitY;
        }
    }

    private void Record(string name, object? payload)
    {
        if (name == "step") return;
        if (payload is ObjectiveChange shown) Shown = shown;
        Events.Add(new Entry(Tick, name, Plain(payload)));
        if (name == "save" && payload is SaveEvent s) Saves.Add(new Entry(Tick, $"{s.Step}/{s.Stage}", JsonNode.Parse(G.Storage.Get(SaveGame.Key)!)));
    }

    public void Step(double dt = Dt)
    {
        G.Step(dt);
        Tick++;
    }

    /// <summary>What stands on the screen as the objective.</summary>
    public ObjectiveChange Shown { get; private set; } = new(null, null);

    public Eva Eva => G.Get<Eva>("eva")!;
    public Flight Flight => G.Get<Flight>("flight")!;
    public Scan Scan => G.Get<Scan>("scan")!;

    /// <summary>Steps until the condition holds; false after so many seconds.</summary>
    public bool RunUntil(Func<bool> condition, double seconds = 600)
    {
        for (var end = Tick + seconds / Dt; Tick < end;)
        {
            Step();
            if (condition()) return true;
        }
        return false;
    }

    /// <summary>Lets the bot play; fails the test if it gets stuck.</summary>
    public BotResult Play(BotOptions options)
    {
        Ui.Answer = options.Choice;
        var result = new Bot(G, Story).Run(options with { Limit = 240 });
        RunUntil(() => result.IsDone, 9000);
        Assert.True(result.IsDone, "The bot has not finished");
        Assert.True(result.Value.Result == "ok", $"{result.Value.Result}\n{string.Join("\n", result.Value.Log.TakeLast(20))}\n{string.Join("\n", Warnings)}");
        Assert.Empty(result.Value.Errors);
        return result.Value;
    }

    /// <summary>Payload in the form of the reference data; fields without a value are left out.</summary>
    public static JsonNode? Plain(object? value)
    {
        switch (value)
        {
            case null: return null;
            case string s: return JsonValue.Create(s);
            case bool b: return JsonValue.Create(b);
            case int or double: return JsonValue.Create(Convert.ToDouble(value));
            case Delegate: return JsonValue.Create("fn");
            case DVec3 v: return new JsonArray(v.X, v.Y, v.Z);
            case IEnumerable list: return new JsonArray([.. list.Cast<object?>().Select(Plain)]);
        }
        var o = new JsonObject();
        foreach (var p in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.GetValue(value) is not { } field || (field is false && p.Name is "Close" or "Alone")) continue;
            o[JsonNamingPolicy.CamelCase.ConvertName(p.Name)] = Plain(field);
        }
        return o;
    }

    // ---------- Stand-ins ----------

    /// <summary>Waves as in the "terrain" entry of the reference data; it appears where the renderer would load it.</summary>
    private sealed class Ground(StoryBench bench) : IFrameHost
    {
        private readonly GameCore g = bench.G;
        private double _since;

        private bool Ready => bench.GroundReady && g.Time >= _since + bench.GroundSeconds;

        public void CameraFixed(double real)
        {
            var b = g.World.Ref;
            if (b.Landable && g.World.Camera.Length < b.R * 9)
            {
                if (g.SurfaceId == b.Id)
                {
                    g.SurfaceReady = Ready;
                    return;
                }
                _since = g.Time;
                g.Terrain = new Waves(b.R);
                g.SurfaceId = b.Id;
                g.SurfaceReady = Ready;
                g.Events.Emit("surface", b.Id);
                g.Events.Emit("surfaceReady", b.Id);
            }
            else if (g.SurfaceId != b.Id)
            {
                g.Terrain = null;
                g.SurfaceId = null;
                g.SurfaceReady = false;
            }
        }

        public void FrameDone(double real) { }
    }

    private sealed class Waves(double r) : ITerrain
    {
        public int Pending => 0;
        public int Drawn => 99;
        public bool NearReady => true;
        public double? SeaLevel => null;

        public double HeightAt(in DVec3 dir)
        {
            var d = dir.Normalized();
            return 40 * Math.Sin(d.X * r / 9000) * Math.Cos(d.Z * r / 7000) + 1.2 * Math.Sin(d.X * r / 60);
        }

        public double Altitude(in DVec3 pos) => pos.Length - r - HeightAt(pos);
        public DVec3 NormalAt(in DVec3 pos, double eps) => pos.Normalized();
    }

    public sealed class FakeUi(StoryBench bench) : IUi
    {
        public readonly List<Entry> Calls = [];
        public readonly Dictionary<string, MarkerDef> Markers = [];
        public readonly Dictionary<string, string> Prompts = [];
        public readonly Dictionary<string, PromptOpts?> PromptOptions = [];
        public readonly List<(string Who, string Text, double Seconds)> Subtitles = [];

        private void Add(string name, params object?[] args) => Calls.Add(new Entry(bench.Tick, name, Plain(args)));

        IEnumerable<MarkerDef> IUi.Markers => Markers.Values;
        public string Name => "ui";
        public bool MenuOpen { get; set; }
        public void Subtitle(string who, string text, double seconds) => Subtitles.Add((who, text, seconds));
        public void Objective(string? text, string? hint) => Add("objective", text, hint);
        public void Notify(string text, string kind) => Add("notify", text, kind);
        public void Letterbox(bool on) => Add("letterbox", on);
        public void Hud(bool visible) => Add("hud", visible);
        public void OpenMap() => Add("openMap");
        public void OpenLog(string? id) => Add("openLog", id);

        public void Prompt(string id, string? text, PromptOpts? opts)
        {
            if (text is null) Prompts.Remove(id);
            else Prompts[id] = text;
            PromptOptions[id] = text is null ? null : opts;
        }

        public void Marker(string id, MarkerDef? marker)
        {
            if (marker is null) Markers.Remove(id);
            else Markers[id] = marker;
        }

        public GameTask Title(string big, string? small, double seconds)
        {
            Add("title", big, small, seconds);
            return GameTask.Completed;
        }

        /// <summary>What is chosen at the end, at once as in the browser bench.</summary>
        public string Answer { get; set; } = "answer";

        public GameTask<string> Choice(string question, IReadOnlyList<ChoiceOption> options)
        {
            Add("choice", question, options);
            return GameTask.FromResult(Answer);
        }

        public GameTask Fade(double to, double seconds, DVec3? color)
        {
            Add("fade", to, seconds);
            bench.G.Pipeline.Fade = to;
            return GameTask.Completed;
        }

        public GameTask Credits()
        {
            Add("credits");
            return GameTask.Completed;
        }
    }

    /// <summary>
    /// The world below the ice as in tests/storysim.ts: axes of its own, y = 0 is the lower side of the ice. With the
    /// autopilot that godot/tools/goldens/story.ts adds (about.diveAutopilot).
    /// </summary>
    public sealed class FakeDive(GameCore g) : IDive
    {
        private readonly Dictionary<string, DVec3> _anchors = new()
        {
            ["graze"] = new(120, -2, -160), ["singer"] = new(260, -40, -330), ["nereus"] = new(420, -120, -760),
        };
        private GameTask? _descent;
        private double _left;
        private DVec3 _pos, _vel;
        private DQuat _quat = DQuat.Identity;

        public List<string> Calls { get; } = [];
        public string Name => "dive";
        public bool Active { get; private set; }
        /// <summary>
        /// As in a crew (deep in tests/crewsim.ts): places count from the centre of Europa, otherwise nobody would notice a packet that fails
        /// at them; the capsule is as fast as in the game, and the descent belongs to the dive.
        /// </summary>
        public bool Deep { get; init; }
        private DVec3 Shift => new(0, Deep ? DiveLayout.RY : 0, 0);
        public DVec3 Pos => _pos + Shift;
        public DVec3 Vel => _vel;
        public DQuat Quat => _quat;
        /// <summary>Only in a crew: the headlights, as in the game, and the descent.</summary>
        public bool Lamp { get; set; }
        public bool Descends => Deep && _left > 0;
        public DVec3? Anchor(string name) => _anchors.TryGetValue(name, out var p) ? p + Shift : null;

        public object? Call(string api, params object?[] args)
        {
            Calls.Add(api);
            return null;
        }

        public GameTask Begin()
        {
            _left = 20;
            _descent = new GameTask();
            if (Deep)
            {
                Active = Lamp = true;
                _pos = new DVec3(0, 22, 0);
                _vel = DVec3.Zero;
                g.SetMode("dive");
            }
            return _descent;
        }

        public GameTask End()
        {
            Active = false;
            g.SetMode("eva");
            return GameTask.Completed;
        }

        public void Update(double dt)
        {
            if (_left > 0 && (_left -= dt) <= 0)
            {
                Active = true;
                _pos = new DVec3(0, -6, 0);
                _vel = DVec3.Zero;
                _quat = DQuat.Identity;
                g.SetMode("dive");
                _descent!.Resolve();
            }
            if (g.Mode != "dive") return;
            var i = g.Input;
            if (Deep && i.Pressed("lights")) Lamp = !Lamp;
            var forward = i.Axis("back", "forward");
            if (g.Get<Guide>("guide") is { Auto: true } guide)
            {
                _quat = MathX.LookQuat(guide.Pos - Pos, DVec3.UnitY);
                forward = MathX.Clamp(guide.Dist / 22, 0.35, 1) - i.Held("back");
            }
            var look = i.Look();
            _quat = (DQuat.FromAxisAngle(DVec3.UnitY, -look.X) * _quat * DQuat.FromAxisAngle(DVec3.UnitX, -look.Y)).Normalized();
            var way = new DVec3(i.Axis("left", "right"), 0, -forward).Rotate(_quat);
            way.Y += i.Axis("down", "up");
            _vel = _vel.Lerp(way * 3.2, 1 - Math.Exp(-dt));
            var step = _vel * dt;
            _pos += step;
            if (_pos.Y > -1.5) _pos.Y = -1.5;
            if (Deep) Hasten(step);
            g.View.Pos = Pos;
            g.View.Quat = _quat;
        }

        /// <summary>Far from the goal the screws run up: 4.6 to 14 m/s.</summary>
        private void Hasten(in DVec3 step)
        {
            var l = step.Length;
            if (l < 1e-4 || l > 3) return;
            var fast = g.Get<Guide>("guide") is { Has: true } guide ? guide.Dist * 0.15 * guide.Toward(step / l) : 0;
            _pos += step * (MathX.Clamp(fast, 4.6, 14) / 3.2 - 1);
        }
    }
}
