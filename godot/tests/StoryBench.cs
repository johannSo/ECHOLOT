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
    private sealed class RoundWorlds(IStorage storage) : GameCore(storage, 12345)
    {
        public override double EllipsoidRadius(in DVec3 p) => World.Ref.R;
    }

    public readonly record struct Entry(int Tick, string Name, JsonNode? Data);

    public GameCore G { get; }
    public StorySystem Story { get; }
    public FakeUi Ui { get; }
    public FakeDive Dive { get; }
    public int Tick { get; private set; }
    /// <summary>Every event except "step", the calls to the display and the save game at every "save".</summary>
    public List<Entry> Events { get; } = [];
    public List<Entry> UiCalls => Ui.Calls;
    public List<Entry> Saves { get; } = [];
    public List<string> Warnings { get; } = [];

    /// <param name="storage">Holds the save game; null = empty.</param>
    /// <param name="world">Where antenna and machine stand; null = neither exists.</param>
    public StoryBench(IStorage? storage = null, FakeWorld? world = null)
    {
        G = new RoundWorlds(storage ?? new MemoryStorage());
        G.Warn = (text, e) => Warnings.Add($"{text}: {e}");
        G.Host = new Ground(G);
        Ui = new FakeUi(this);
        G.Add(new Cruise(G) { Now = () => G.Time * 1000 });
        G.Add(new Guide(G));
        G.Add(new Flight(G));
        var sun = G.Add(new LampSun(G, null));
        G.Add(new Eva(G));
        Dive = G.Add(new FakeDive(G));
        G.Add(new LampSun(G, sun));
        G.Add(new Interact(G));
        G.Add(new Scan(G));
        G.Add(new Receiver(G));
        if (world is not null)
        {
            G.Add(new FakeMachines(G, world));
            G.Add(new FakePosts(G, world));
        }
        else G.Add(new Machines(G));
        G.Add(new IceFight(G));
        G.Add(new Jolts(G));
        G.Add(new Logbook(G));
        G.Add(Ui);
        Story = G.Add(new StorySystem(G));
        _ = G.Init();
        G.Tasks.Run();
        G.SetMode("flight");
        G.Events.Tap = Record;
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
        Events.Add(new Entry(Tick, name, Plain(payload)));
        if (name == "save" && payload is SaveEvent s) Saves.Add(new Entry(Tick, $"{s.Step}/{s.Stage}", JsonNode.Parse(G.Storage.Get(SaveGame.Key)!)));
    }

    public void Step(double dt = Dt)
    {
        G.Step(dt);
        Tick++;
    }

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
    private sealed class Ground(GameCore g) : IFrameHost
    {
        public void CameraFixed(double real)
        {
            var b = g.World.Ref;
            if (b.Landable && g.World.Camera.Length < b.R * 9)
            {
                if (g.SurfaceId == b.Id) return;
                g.Terrain = new Waves(b.R);
                g.SurfaceId = b.Id;
                g.SurfaceReady = true;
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
        public DVec3 Pos => _pos;
        public DVec3 Vel => _vel;
        public DVec3? Anchor(string name) => _anchors[name];

        public object? Call(string api, params object?[] args)
        {
            Calls.Add(api);
            return null;
        }

        public GameTask Begin()
        {
            _left = 20;
            return _descent = new GameTask();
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
            var forward = i.Axis("back", "forward");
            if (g.Get<Guide>("guide") is { Auto: true } guide)
            {
                _quat = MathX.LookQuat(guide.Pos - _pos, DVec3.UnitY);
                forward = MathX.Clamp(guide.Dist / 22, 0.35, 1) - i.Held("back");
            }
            var look = i.Look();
            _quat = (DQuat.FromAxisAngle(DVec3.UnitY, -look.X) * _quat * DQuat.FromAxisAngle(DVec3.UnitX, -look.Y)).Normalized();
            var way = new DVec3(i.Axis("left", "right"), 0, -forward).Rotate(_quat);
            way.Y += i.Axis("down", "up");
            _vel = _vel.Lerp(way * 3.2, 1 - Math.Exp(-dt));
            _pos += _vel * dt;
            if (_pos.Y > -1.5) _pos.Y = -1.5;
            g.View.Pos = _pos;
            g.View.Quat = _quat;
        }
    }

    /// <summary>
    /// What the searches for a place in posts.ts and machines.ts find on this ground. Both are ported in phase C; until
    /// then their results come from the reference run.
    /// </summary>
    public sealed record FakeWorld(DVec3 Spot, DVec3 Machine, JsonObject MachineRecord);

    /// <summary>The part of src/game/posts.ts that can be seen when the antenna is set up on open, level ground.</summary>
    private sealed class FakePosts(GameCore g, FakeWorld world) : IPosts
    {
        private const double Foot = 0.4, Reach = 3, ShipDistance = 14;
        private Session? _session;
        private double _acc;

        private sealed class Session(PostOrder order) : IPlacing
        {
            public readonly PostOrder Order = order;
            public readonly SoundSource Source = new() { Pos = order.Best, Voices = order.Sound.Voices, Omni = true, Tone = order.Sound.Tone };
            public DVec3 Goal, Last;
            public double Heading, Acc = 1;
            public bool Fresh = true, Live;
            public Action Off = () => { };

            public string Id => Order.Id;
            public string Kind => Order.Kind;
            public bool Done { get; set; }
            public double Level { get; set; }
            public string? Word { get; set; } = "Zu leise";
            public bool Close => false;
            public DVec3 Pos { get; set; }

            public void Cancel()
            {
                if (!Done) Off();
            }
        }

        public string Name => "posts";
        public IPlacing? Placing => _session;
        public int Count => Records.Count;
        public int Total => 11;
        private JsonObject Flags => g.Get<StorySystem>("story")!.Flags;

        private JsonObject Records
        {
            get
            {
                if (Flags["posts"] is not JsonObject records) Flags["posts"] = records = [];
                return records;
            }
        }

        public GameTask Init()
        {
            g.Get<IInteract>("interact")!.Add(new Interactable("post_place", () => _session is { Word: null } s ? s.Pos.AddScaled(g.Get<IEva>("eva")!.Pos.Normalized(), 1) : null,
                7, () => "Antenne aufstellen", Put)
            {
                Anywhere = true, Hold = 1.2, Enabled = () => _session?.Live == true && g.Get<IEva>("eva")?.Locked == false,
            });
            return GameTask.Completed;
        }

        public bool Has(string id) => Records.ContainsKey(id);

        public DVec3? At(string id)
        {
            if (Records[id] is not JsonObject r || r["lat"] is null || g.Ground is not { } ground || (string)r["body"]! != g.World.Ref.Id) return null;
            var dir = MathX.LatLonToDir((double)r["lat"]!, (double)r["lon"]!);
            return dir * (g.World.Ref.R + ground.HeightAt(dir));
        }

        public void Grant(string id) => Records[id] = new JsonObject { ["body"] = id, ["k"] = "antenne" };
        public DVec3? Spot(in DVec3 center, int seed, double near, double far) => world.Spot;
        public IPlacing? Offer(string body) => null;

        public IPlacing Place(PostOrder order)
        {
            var s = _session = new Session(order) { Pos = g.Get<IEva>("eva")!.Pos };
            s.Off = () => End(s);
            g.Events.Emit("post", new PostEvent(order.Id, "start", order.Best()));
            return s;
        }

        private void End(Session s)
        {
            if (_session != s) return;
            if (g.Get<Receiver>("receiver") is { } r && r.Source == s.Source) r.Source = null;
            _session = null;
        }

        private void Put()
        {
            var s = _session!;
            var (lat, lon) = MathX.DirToLatLon(s.Goal);
            Records[s.Id] = new JsonObject { ["body"] = s.Order.Body, ["lat"] = lat, ["lon"] = lon, ["h"] = s.Heading, ["k"] = s.Kind };
            s.Done = true;
            End(s);
            g.Events.Emit("post", new PostEvent(s.Id, "placed", s.Goal));
            g.Get<StorySystem>("story")!.Autosave();
            _ = g.Get<IEva>("eva")!.PlayClip("interact");
        }

        public void Update(double dt)
        {
            // The real one looks after its posts twice a second, which creates their part of the save game.
            if (dt > 0 && (_acc += dt) > 0.5)
            {
                _acc = 0;
                _ = Records;
            }
            if (_session is not { } s) return;
            var eva = g.Get<IEva>("eva")!;
            var receiver = g.Get<Receiver>("receiver")!;
            s.Live = g.Mode == "eva" && eva.Active && g.Ground is not null && g.World.Ref.Id == s.Order.Body;
            if (!s.Live)
            {
                if (receiver.Source == s.Source) receiver.Source = null;
                return;
            }
            receiver.Source = s.Source;
            // The preview follows the view on the ground, a few metres ahead.
            var up = eva.Pos.Normalized();
            var dir = new DVec3(0, 0, -1).Rotate(g.View.Quat);
            var pitch = Math.Asin(MathX.Clamp(dir.Dot(up), -1, 1));
            var fwd = dir.AddScaled(up, -dir.Dot(up)).Normalized();
            var ahead = MathX.Clamp(pitch < -0.05 ? 1.69 / Math.Tan(-pitch) : 9, 2, Reach);
            s.Acc += dt;
            var p = eva.Pos.AddScaled(fwd, ahead);
            if (s.Acc > 0.4 || (s.Acc > 0.08 && Flat(p, s.Last) > 0.06) || s.Fresh)
            {
                s.Acc = 0;
                s.Last = p;
                var (east, north) = MathX.EastNorth(up);
                s.Heading = Math.Atan2(fwd.Dot(east), fwd.Dot(north));
                s.Goal = OnGround(p);
                s.Word = Flat(s.Goal, g.Ship.Pos) < ShipDistance ? "Zu nah am Schiff" : FromWay(world.Spot, eva.Pos, p, up) <= s.Order.Accept ? null : "Zu leise";
            }
            s.Pos = s.Fresh ? s.Goal : s.Pos.Lerp(s.Goal, 1 - Math.Exp(-16 * dt));
            s.Fresh = false;
            s.Level = 0.07 + 0.93 * Math.Exp(-Math.Pow(FromWay(world.Spot, eva.Pos, s.Goal, up) / 11, 1.15));
            s.Source.Strength = s.Level;
        }

        /// <summary>Foot of the post: mean height of the three-legged circle, a little lower on a hump.</summary>
        private DVec3 OnGround(in DVec3 at)
        {
            var ground = g.Ground!;
            var r = g.World.Ref.R;
            var up = at.Normalized();
            var (east, north) = MathX.EastNorth(up);
            double middle = ground.HeightAt(at), mean = 0;
            for (var i = 0; i < 6; i++)
            {
                var a = i * Math.PI / 3;
                mean += ground.HeightAt((up * (r + middle)).AddScaled(east, Math.Cos(a) * Foot).AddScaled(north, Math.Sin(a) * Foot)) / 6;
            }
            return up * (r + mean * 0.7 + Math.Min(middle, mean) * 0.3);
        }

        private static double Flat(in DVec3 a, in DVec3 b)
        {
            var d = a - b;
            var v = d.Dot(b) / Math.Max(1, b.Length);
            return Math.Sqrt(Math.Max(0, d.LengthSq - v * v));
        }

        /// <summary>Horizontal distance of b from the line between player and preview.</summary>
        private static double FromWay(in DVec3 b, in DVec3 player, in DVec3 preview, in DVec3 up)
        {
            var s = preview - player;
            var d = b - player;
            s = s.AddScaled(up, -s.Dot(up));
            d = d.AddScaled(up, -d.Dot(up));
            return d.AddScaled(s, -MathX.Clamp(d.Dot(s) / (s.LengthSq == 0 ? 1 : s.LengthSq), 0, 1)).Length;
        }
    }

    /// <summary>
    /// The part of src/game/machines.ts that can be seen when somebody only walks past the prospector on the Moon: it wakes,
    /// waits until LOT has finished, and then strikes and listens in turn. Being hit and shutting it down come in phase C.
    /// </summary>
    private sealed class FakeMachines(GameCore g, FakeWorld world) : IMachines
    {
        private static readonly double[] Blows = [0.3, 0.6, 0.95];
        private Machine? _machine;

        private sealed class Machine : IMachine
        {
            public required MachineOrder Order;
            public string Phase = "schlaf";
            public double T, Ring = -1;
            public int Blow;
            public bool Passed = true, Missed;

            public string Id => Order.Id;
            public DVec3 Pos { get; set; }
            public DVec3 Horn => Pos.AddScaled(Pos.Normalized(), 1.345);
            public DVec3 Nrm => Pos.Normalized();
            public DVec3 Fwd => DVec3.UnitZ;
            public bool Off => false;
            public bool Awake { get; set; }
            public bool Open => Phase == "horcht";
            public bool Rolling => Ring >= 0 && !Passed;
            public bool Placed { get; set; }
            public bool Battery { get; set; } = true;
            public string Hint => Phase == "fahrt"
                ? Loc.L("Bis auf 8 m heran und warten, bis der Trichter aufgeht", "Get within 8 m and wait for the horn to open")
                : "not in the reference run";

            public void Enter(string phase, double t = 0)
            {
                Phase = phase;
                T = t;
                Blow = 0;
                if (phase == "schlag") Missed = false;
            }
        }

        public string Name => "machines";
        public double Heat => 0;
        public IMachine? Active { get; private set; }
        public bool Dodge => false;

        public IMachine Spawn(MachineOrder order)
        {
            _machine ??= new Machine { Order = order };
            _machine.Order = order;
            return _machine;
        }

        public IMachine? Get(string id) => _machine?.Id == id ? _machine : null;
        public void Remove(string id) => _machine = null;

        public void Wake(string id)
        {
            var m = _machine!;
            if (m.Awake) return;
            m.Awake = true;
            m.Enter("fahrt", -0.6);
            Emit(m, "wake");
        }

        private void Emit(Machine m, string kind, int? n = null) => g.Events.Emit("machine", new MachineEvent(m.Id, kind, n, m.Pos));

        public void Update(double dt)
        {
            if (dt <= 0 || _machine is not { } m) return;
            Active = null;
            var eva = g.Get<IEva>("eva")!;
            if (g.World.Ref.Id != m.Order.Body || g.Ground is null)
            {
                m.Placed = false;
                return;
            }
            if (!m.Placed)
            {
                if (m.Order.At?.Invoke() is null) return;
                m.Pos = world.Machine;
                m.Placed = true;
                var flags = g.Get<StorySystem>("story")!.Flags;
                if (flags["machines"] is not JsonObject records) flags["machines"] = records = [];
                records[m.Id] = world.MachineRecord.DeepClone();
            }
            var foot = g.Mode == "eva" && eva.Active;
            var story = g.Get<IStoryGoal>("story")!;
            var d = foot ? eva.Pos.DistanceTo(m.Pos) : 1e9;
            var live = foot && !eva.Locked && !story.Cine && !story.Recovering && d < 130;
            if (!m.Awake && live && d < m.Order.Near) Wake(m.Id);
            if (!m.Awake) return;
            if (!live)
            {
                if (m.Phase != "fahrt" || m.T > 0) m.Enter("fahrt");
                m.Ring = -1;
                return;
            }
            Advance(m, dt);
            Roll(m, dt, d);
            Active = m;
        }

        private void Advance(Machine m, double dt)
        {
            if (!(m.Phase == "fahrt" && m.T < 0 && m.Order.Wait?.Invoke() == true)) m.T += dt;
            if (m.Phase == "fahrt" && m.T >= 2.5)
            {
                m.Enter("anker", m.T - 2.5);
                Emit(m, "anchor");
            }
            else if (m.Phase == "anker" && m.T >= 1)
            {
                m.Enter("schlag", m.T - 1);
            }
            if (m.Phase == "schlag")
            {
                while (m.Blow < Blows.Length && m.T >= Blows[m.Blow])
                {
                    Emit(m, "blow", ++m.Blow);
                    if (m.Blow < Blows.Length) continue;
                    m.Ring = Math.Max(0, m.T - Blows[^1]);
                    m.Passed = false;
                    Emit(m, "ring");
                }
                if (m.T < 1) return;
                m.Enter("horcht", m.T - 1);
                Emit(m, "listen");
            }
            else if (m.Phase == "horcht" && m.T >= (m.Missed ? 4.4 : 2))
            {
                m.Enter("fahrt");
                Emit(m, "close");
            }
        }

        private static void Roll(Machine m, double dt, double d)
        {
            if (m.Ring < 0) return;
            m.Ring += dt;
            var r = m.Ring * 9;
            if (!m.Passed && r >= Math.Min(d, 10))
            {
                Assert.True(d > 10, "The ring has reached the player: this needs the real machine (phase C)");
                m.Passed = m.Missed = true;
            }
            if (r > 10) m.Ring = -1;
        }
    }
}
