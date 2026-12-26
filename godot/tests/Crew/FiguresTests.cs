using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using static Echolot.Tests.Golden;

namespace Echolot.Tests.Crew;

/// <summary>
/// The figures of the others against the real classes of the browser version (goldens/crewfigures.json.gz): walking, running, jumping,
/// turning, climbing, kneeling, lying, scanner, load, steps, lamps, and sitting in the cabin.
/// </summary>
public class FiguresTests
{
    private static readonly Lazy<JsonElement> Data = new(() => Load("crewfigures"));
    /// <summary>Radians or metres: the clips of the browser version are single precision.</summary>
    private const double Close = 2e-4;

    private sealed class Stage
    {
        public readonly GameCore G = new(new MemoryStorage(), 7);
        public readonly FakeCrew Crew;
        public readonly Figures Figures;
        public readonly PartBench.FakeStory Story = new();
        public readonly List<string> Steps = [];
        public readonly List<DVec3> StepAt = [];
        public readonly CrewBody Body = new();
        public Member Friend => Crew[2];

        public Stage(string body, double lat, double lon, bool flat)
        {
            G.SetRef(body);
            G.Terrain = new EvaTests.Ground(body, lat, lon, flat);
            G.SurfaceId = body;
            G.SetMode("eva");
            Crew = new FakeCrew(G, players: 3, me: 1, pilot: 0);
            G.Add(Story);
            G.Add(new Eva(G) { Active = true });
            Figures = (Figures)Crew.Figures;
            G.Pipeline.RefLum = 3;
            Figures.Load(EvaTests.Model.Value, scanner: true);
            G.Events.On<CrewStep>("crew:step", s =>
            {
                Steps.Add($"{Frame} {s.Slot} {s.Step.Kind} {s.Step.Foot} {s.Step.Surface}".ToLowerInvariant());
                StepAt.Add(s.Step.Pos);
            });
        }

        public int Frame { get; set; }
    }

    /// <summary>Largest differences by name.</summary>
    private sealed class Worst
    {
        private readonly SortedDictionary<string, (double Value, int Frame)> _all = [];

        public void Add(string name, int frame, double difference)
        {
            if (double.IsNaN(difference)) difference = double.PositiveInfinity;
            if (!_all.TryGetValue(name, out var w) || difference > w.Value) _all[name] = (difference, frame);
        }

        public void Below(double limit) =>
            Assert.True(_all.Values.All(w => w.Value <= limit), string.Join("\n", _all.Select(w => $"{w.Key}: {w.Value.Value:E1} at frame {w.Value.Frame}")));
    }

    public static TheoryData<int> Tracks => [0, 1, 2, 3, 4];

    [Theory]
    [MemberData(nameof(Tracks))]
    public void Figures_MatchWeb(int index)
    {
        var track = Data.Value.GetProperty("tracks")[index];
        var bones = Bones();
        var s = new Stage(track.S("body"), track.D("lat"), track.D("lon"), track.GetProperty("flat").GetBoolean());
        s.G.Light.SunDir = track.V("sun");
        s.G.Light.SunRaw = new DVec3(4, 4, 4);
        var now = new Dictionary<string, JsonElement>();
        var worst = new Worst();
        var dt = Data.Value.D("dt");
        foreach (var frame in track.Items("frames"))
        {
            foreach (var p in frame.GetProperty("in").EnumerateObject()) now[p.Name] = p.Value;
            Give(s, now, dt);
            s.Figures.Update(dt);
            var o = s.Figures.All[(int)Who.Kim]!;
            if (s.Frame == 0)
            {
                o.Pose.Calm(1, 2, 0.25);
                o.Pose.Reset();
                o.Pose.Step(s.Body, s.Crew.Figure(2), dt, false, false, null, 0);
            }
            s.Figures.Late(dt);
            if (frame.TryGetProperty("out", out var expected)) Compare(worst, s, o, expected, bones);
            s.Frame++;
        }
        worst.Below(Close);

        var steps = track.Items("steps").ToList();
        Assert.Equal(steps.Select(e => $"{e[0]} {e[1]} {e[2]} {e[3]} {e[5]}".ToLowerInvariant()), s.Steps);
        for (var i = 0; i < steps.Count; i++) Assert.InRange((new DVec3(steps[i][6].D(), steps[i][7].D(), steps[i][8].D()) - s.StepAt[i]).Length, 0, Close);
        Assert.True(index == 4 || steps.Count > 3);
    }

    private static int[] Bones() => [.. Data.Value.Items("bones").Select(b => EvaTests.Model.Value.Node(b.GetString()!))];

    private static void Give(Stage s, Dictionary<string, JsonElement> now, double dt)
    {
        var (g, b, m) = (s.G, s.Body, s.Friend);
        (b.Pos, b.Vel, b.Up, b.Fwd, b.Face) = (now["pos"].V(), now["vel"].V(), now["up"].V(), now["fwd"].V(), now["face"].V());
        b.Pitch = now["pitch"].D();
        b.Grounded = now["grounded"].GetBoolean();
        b.State = Enum.Parse<EvaState>(now["state"].GetString()!, true);
        b.Clip = now["clip"].GetString();
        b.ClipT = now["clipT"].D();
        (b.Lamp, b.Visor) = (now["lamp"].GetBoolean(), now["visor"].GetBoolean());
        var gait = now["gait"];
        b.Gait = new CrewGait { Phase = gait[0].D(), Right = gait[1].D(), Lope = gait[2].D(), Move = gait[3].D(), Speed = gait[4].D(), Stride = gait[5].D() };
        s.Crew.Shown[2] = new Figure { Backward = now["backward"].GetBoolean(), Scanning = now["scanning"].GetBoolean() };
        (m.Gap, m.Carry, m.Beam, m.Fill, m.O2) = (now["gap"].D(), now["carry"].GetInt32(), now["beam"].GetInt32(), 0.4, 0.8);
        m.Station = now["down"].GetBoolean() ? Station.Down : Station.None;
        m.Body = now["body"].GetBoolean() ? b : null;
        s.Story.Cine = now["cine"].GetBoolean();
        s.Figures.Horn = now["horn"].V();
        g.View.Pos = now["view"].V();
        g.View.Quat = now["quat"].Q();
        g.World.Camera = g.View.Pos;
        g.Time = s.Frame * dt;
        if (now["play"].GetString() is { } clip) s.Figures.Play(2, clip);
    }

    private static void Compare(Worst worst, Stage s, Friend o, JsonElement e, int[] bones)
    {
        var f = o.Pose;
        var camera = s.G.World.Camera;
        void Check(string name, double difference) => worst.Add(name, s.Frame, difference);
        void Is(string name, double expected, double mine) => Check(name, Math.Abs(expected - mine));

        Check("visible", e.GetProperty("visible").GetBoolean() == o.Visible ? 0 : 1);
        Is("show", e.D("show"), o.Show);
        Is("clear", e.D("clear"), o.Clear);
        Is("lie", e.D("lie"), f.Lie);
        Check("pos", (e.V("pos") - f.Pos).Length);
        Check("quat", Turned(e.Q("quat"), f.Quat));
        var model = e.GetProperty("model");
        Check("model", (model.V() - f.ModelPos).Length + Turned(new DQuat(model[3].D(), model[4].D(), model[5].D(), model[6].D()), f.ModelQuat));
        var all = e.GetProperty("bones");
        for (var i = 0; i < bones.Length; i++)
            Check(f.Model.Names[bones[i]], Turned(new DQuat(all[i * 4].D(), all[i * 4 + 1].D(), all[i * 4 + 2].D(), all[i * 4 + 3].D()), f.NodeQuat[bones[i]]));
        Is("plant", e.GetProperty("plant")[0].D(), f.Plant(Foot.L));
        Is("plant", e.GetProperty("plant")[1].D(), f.Plant(Foot.R));
        Is("gold", (1 - e.D("gold")) * 1.75, f.GoldAngle);
        Check("scanner", e.GetProperty("scanner").GetBoolean() == f.ScannerVisible ? 0 : 1);
        if (!o.Visible) return;
        Check("lights", Math.Abs(e.GetProperty("lights")[0].D() - f.LineLight) + Math.Abs(e.GetProperty("lights")[1].D() - f.FaceLight) + Math.Abs(e.GetProperty("lights")[2].D() - o.Seen));
        Check("muzzle", (e.V("muzzle") - (f.Muzzle - camera)).Length);
        var lens = e.GetProperty("lens");
        Check("lamps", (new DVec3(lens[0].D(), lens[1].D(), lens[2].D()) - (f.LampL - camera)).Length + (new DVec3(lens[3].D(), lens[4].D(), lens[5].D()) - (f.LampR - camera)).Length);

        var cargo = e.GetProperty("cargo");
        Check("cargo there", cargo.ValueKind == JsonValueKind.Null == (f.Cargo is null) ? 0 : 1);
        if (cargo.ValueKind != JsonValueKind.Null)
        {
            Check("cargo", (new DVec3(cargo[1].D(), cargo[2].D(), cargo[3].D()) - f.CargoPos).Length);
            Check("cargo", Turned(new DQuat(cargo[4].D(), cargo[5].D(), cargo[6].D(), cargo[7].D()), f.CargoQuat));
            Check("cargo seen", cargo[0].GetInt32() == 1 == f.CargoVisible ? 0 : 1);
        }
        var spots = e.GetProperty("spots");
        Check("shadow there", spots.ValueKind != JsonValueKind.Null == f.SpotsVisible ? 0 : 1);
        for (var i = 0; i < 3 && f.SpotsVisible && spots.ValueKind != JsonValueKind.Null; i++)
            Check("shadow", (new DVec3(spots[i * 4].D(), spots[i * 4 + 1].D(), spots[i * 4 + 2].D()) - f.Spots[i].Pos).Length + Math.Abs(spots[i * 4 + 3].D() - f.Spots[i].Strength));
        Lamps(e.GetProperty("cones"), s.Figures.Lamps.Cones, "cones");
        Lamps(e.GetProperty("glows"), s.Figures.Lamps.Glows, "glows");
        var ray = e.GetProperty("ray");
        Check("ray", ray.ValueKind == JsonValueKind.Null ? o.Ray is null ? 0 : 1 : ray[1].GetInt32() == 1 == o.Ray!.Visible ? 0 : 1);

        void Lamps(JsonElement expected, FriendLamp[] mine, string name)
        {
            for (var i = 0; i < mine.Length; i++)
            {
                Is(name + " light", expected[i][3].D(), mine[i].Light);
                if (mine[i].Light > 0) Check(name, (expected[i].V() - mine[i].Pos).Length);
            }
        }
    }

    private static double Turned(in DQuat a, in DQuat b)
    {
        var sign = a.X * b.X + a.Y * b.Y + a.Z * b.Z + a.W * b.W < 0 ? -1 : 1;
        double x = a.X - sign * b.X, y = a.Y - sign * b.Y, z = a.Z - sign * b.Z, w = a.W - sign * b.W;
        return Math.Sqrt(x * x + y * y + z * z + w * w);
    }

    [Fact]
    public void Figure_SitsAsInWeb()
    {
        var sit = Data.Value.GetProperty("sit");
        var g = new GameCore(new MemoryStorage(), 7);
        var f = new FigurePose(g, EvaTests.Model.Value);
        Assert.InRange((sit.V("eyes") - f.SeatedEyes()).Length, 0, Close);
        f.Calm(1, 2, 0.25);
        var hold = (sit.GetProperty("hold")[0].V(), sit.GetProperty("hold")[1].V());
        var bones = Bones();
        var worst = new Worst();
        var n = 0;
        foreach (var row in sit.Items("rows"))
        {
            f.Sit(row.D("yaw"), row.D("pitch"), row.V("felt"), Data.Value.D("dt"), row.GetProperty("hold").GetBoolean() ? hold : null);
            var all = row.GetProperty("bones");
            for (var i = 0; i < bones.Length && all.ValueKind != JsonValueKind.Null; i++)
                worst.Add(f.Model.Names[bones[i]], n, Turned(new DQuat(all[i * 4].D(), all[i * 4 + 1].D(), all[i * 4 + 2].D(), all[i * 4 + 3].D()), f.NodeQuat[bones[i]]));
            n++;
        }
        worst.Below(Close);
    }

    [Fact]
    public void Figures_WithoutModel_DoNothing()
    {
        var g = new GameCore(new MemoryStorage(), 7);
        var crew = new FakeCrew(g);
        crew[0].Body = new CrewBody { Pos = g.View.Pos };
        var figures = (Figures)crew.Figures;
        figures.Play(0, "interact");
        figures.Update(0.1);
        figures.Late(0.1);
        Assert.Null(figures.At(0));
        Assert.All(figures.All, Assert.Null);
        Assert.Equal(1, figures.Clear(0));
    }

    [Fact]
    public void Figures_AllocateNothing()
    {
        var s = new Stage("moon", -5, 40, true);
        var up = MathX.LatLonToDir(-5, 40);
        for (var slot = 0; slot < 3; slot += 2)
        {
            var body = new CrewBody { Pos = up * s.G.World.Ref.R, Up = up, Face = MathX.EastNorth(up).North, Fwd = MathX.EastNorth(up).North, Lamp = true };
            body.Gait.Speed = body.Gait.Move = 1;
            s.Crew[slot].Body = body;
        }
        s.G.View.Pos = s.G.World.Camera = up * (s.G.World.Ref.R + 5);
        void Frame(int i)
        {
            s.Crew[0].Body!.Gait.Phase = s.Crew[2].Body!.Gait.Phase = i * 0.004;
            s.Figures.Update(0.016);
            s.Figures.Late(0.016);
        }
        for (var i = 0; i < 60; i++) Frame(i);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 60; i < 110; i++) Frame(i);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 100);
    }
}
