using System.Text.Json;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Xunit.Abstractions;
using static Echolot.Tests.Golden;

namespace Echolot.Tests.Crew;

/// <summary>
/// The sensor heads against the real class of the browser version (goldens/crewparts.json.gz), and what the suite "sitz" of
/// tests/crewsim.mjs asks of them, as far as one computer can show it.
/// </summary>
public class HeadsTests(ITestOutputHelper output)
{
    private static readonly Lazy<JsonElement> Data = new(() => Load("crewparts"));
    private static readonly DVec3 Place = new(0.36, 0.48, 0.8);

    /// <summary>How a head on the hull is turned, as Matrix4.lookAt of three.js does it (turn() in src/entities/ship/exterior.ts).</summary>
    [Theory]
    [InlineData(0, 0, 0, 1, 0, 0)]
    [InlineData(180, -10, 0.087155743, 0, 0, 0.996194698)]
    [InlineData(40, -35, -0.102847441, 0.896200781, -0.282571021, -0.326190408)]
    [InlineData(-120, 60, -0.433012702, 0.433012702, 0.25, 0.75)]
    [InlineData(25, -88, 0.718182958, -0.005299239, -0.005134195, 0.695815203)]
    [InlineData(200, 85, 0.010133461, 0.677456647, 0.735410631, 0.011000342)]
    public void HeadOnTheHullTurnsAsInTheWeb(double yaw, double pitch, double x, double y, double z, double w)
    {
        var to = HeadPorts.DirOf(yaw * MathX.Deg, pitch * MathX.Deg);
        var q = HeadPorts.Turn(to);
        // q and -q are the same attitude.
        Assert.Equal(1, Math.Abs(q.X * x + q.Y * y + q.Z * z + q.W * w), 1e-8);
        Assert.True(DVec3.UnitZ.Rotate(q).DistanceTo(to) < 1e-9);
    }

    [Fact]
    public void HullCoversTheSameDirections()
    {
        var clear = Data.Value.GetProperty("clear");
        var rows = clear.Items("rows").Select(r => r.GetString()!).ToArray();
        double[] yaws = [.. clear.Items("yaws").Select(y => y.D())], pitches = [.. clear.Items("pitches").Select(p => p.D())];
        var b = new PartBench();
        for (var row = 0; row < rows.Length; row++)
        {
            b.G.Ship.Gear = row % 2;
            var i = 0;
            foreach (var y in yaws)
            {
                foreach (var p in pitches)
                {
                    var free = b.Heads.Clear((Head)(row / 2), HeadPorts.DirOf(y * MathX.Deg, p * MathX.Deg));
                    Assert.True(rows[row][i++] == (free ? '1' : '0'), $"{(Head)(row / 2)} gear {row % 2} at {y}, {p}");
                }
            }
        }
    }

    /// <summary>The script of godot/tools/goldens/crewparts.ts, frame by frame.</summary>
    [Fact]
    public void SameViewAsTheBrowserVersion()
    {
        var b = new PartBench(4, 1);
        var (g, heads, crew) = (b.G, b.Heads, b.Crew);
        var (s, w) = (g.Ship, g.World);
        crew[1].Station = Station.None;
        crew[2].Station = Station.Belly;
        crew[3].Station = Station.Stern;
        crew.Sent.Clear();
        var golden = Data.Value.GetProperty("heads");
        var rows = golden.Items("rows").GetEnumerator();
        List<double[]> said = [];
        double worstPos = 0, worstQuat = 0;
        for (var i = 0; i < 700; i++)
        {
            double x = 0, y = 0;
            g.Input.Virtual.Clear();
            if (i == 40) g.Input.Press("seat3");
            if (i == 90) g.Input.Press("seat2");
            if (i == 100) g.Input.Press("rollLeft");
            // Two presses in one frame are one.
            if (i == 130) g.Input.Press("rollRight");
            if (i == 300) g.Input.Press("seat4");
            if (i is 340 or 350) g.Input.Press("view");
            if (i == 520) g.Input.Press("seat3");
            if (i is > 10 and < 38) (x, y) = (0.03, -0.02);
            if (i is > 50 and < 85) (x, y) = (-0.05, 0.03);
            if (i is > 150 and < 200) g.Input.Virtual["forward"] = 1;
            if (i is > 200 and < 230) g.Input.Virtual["back"] = 1;
            if (i is > 305 and < 335) (x, y) = (0.06, 0.01);
            if (i > 640) (x, y) = (-0.02, -0.05);
            if (i == 240) heads.Target(() => w.BodyPos("sun"), "Sonne");
            if (i == 290) heads.Target(null);
            heads.Chase = i is >= 240 and < 270 ? w.BodyPos("sun") : i is >= 560 and < 600 ? w.BodyPos("earth") : null;
            var alt = i < 230 ? 9e5 : i < 400 ? 9e6 : 3000;
            if (i == 400) g.SetRef("mars");
            g.SetMode(i is >= 450 and < 620 ? "cruise" : "flight");
            s.Alt = alt;
            s.Pos = (Place * (w.Ref.R + alt)).RotateAxisAngle(DVec3.UnitY, i * 1e-4);
            var roll = i is > 100 and < 480 ? (Math.Min(i, 260) - 100) * 0.01 : 0;
            s.Quat = (DQuat.FromAxisAngle(DVec3.UnitX, 0.3 + i * 0.004) * DQuat.FromAxisAngle(DVec3.UnitZ, roll)).Normalized();
            s.Gear = i >= 400 ? 1 : 0;
            s.Mast = i is >= 90 and < 150 ? 0.6 : 0;
            b.Flight.ShakeOff = new DVec3(Math.Sin(i) * 0.02, Math.Cos(i * 1.7) * 0.02, 0);
            (crew[2].AimYaw, crew[2].AimPitch) = (0.4 + i * 0.002, -0.5);
            (crew[3].AimYaw, crew[3].AimPitch) = (Math.PI - i * 0.001, 0.2);
            g.Input.MouseDX = x / 0.0021;
            g.Input.MouseDY = y / 0.0021;
            g.Input.Wheel = i == 210 ? 1 : 0;
            crew.Clock += PartBench.Dt;
            if (g.Mode != "cruise") w.Update(PartBench.Dt);
            heads.Update(PartBench.Dt);
            foreach (var (kind, v) in crew.Sent) if (kind == EventKind.Sight) said.Add([i, .. v]);
            crew.Sent.Clear();
            g.Input.EndFrame();
            if (i % 5 != 0) continue;
            Assert.True(rows.MoveNext());
            var r = rows.Current;
            var at = $"frame {i}";
            Assert.Equal(r.S("station"), CrewTables.HeadOf(crew.My.Station)?.Id() ?? "none");
            Assert.Equal(r.GetProperty("on").GetBoolean(), heads.On);
            Near(r.D("zoom"), heads.Zoom, 1e-9, what: at);
            Near(r.D("shutter"), heads.Shutter, 1e-9, what: at);
            Assert.Equal(r.GetProperty("blocked").GetBoolean(), heads.Blocked);
            var aim = r.GetProperty("aim");
            Assert.True(Math.Abs(MathX.WrapPi(aim[0].D() - crew.My.AimYaw)) < 1e-7 && Math.Abs(aim[1].D() - crew.My.AimPitch) < 1e-7, $"{at}: aim {aim} and {crew.My.AimYaw}, {crew.My.AimPitch}");
            var view = r.GetProperty("view");
            Assert.Equal(view.ValueKind == JsonValueKind.Null, !heads.On);
            if (heads.On) Same(view, 0, g.View.Pos, g.View.Quat);
            var (belly, stern) = (heads.Pose(2)!.Value, heads.Pose(3)!.Value);
            Same(r.GetProperty("others"), 0, belly.Pos, belly.Quat);
            Same(r.GetProperty("others"), 7, stern.Pos, stern.Quat);
            var sun = w.BodyPos("sun");
            Assert.Equal(r.GetProperty("seer").GetString(), heads.Seer(sun)?.Id());
            Assert.Equal(r.Items("sees").Select(e => e.GetBoolean()), [heads.Sees(sun, Head.Mast), heads.Sees(sun, Head.Belly), heads.Sees(sun, Head.Stern)]);
        }
        output.WriteLine($"largest difference: {worstPos:G3} m, {worstQuat:G3} rad");
        Assert.True(worstPos < 1e-6 && worstQuat < 1e-6, $"{worstPos} m, {worstQuat} rad");
        Assert.Equal(golden.Items("said").Select(e => string.Join(' ', e.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.Number))), said.Select(v => string.Join(' ', v)));

        void Same(JsonElement e, int k, in DVec3 pos, in DQuat quat)
        {
            worstPos = Math.Max(worstPos, (pos - s.Pos).DistanceTo(new DVec3(e[k].D(), e[k + 1].D(), e[k + 2].D())));
            var q = new DQuat(e[k + 3].D(), e[k + 4].D(), e[k + 5].D(), e[k + 6].D());
            var d = Math.Abs(q.Dot(quat));
            worstQuat = Math.Max(worstQuat, 2 * Math.Sqrt(Math.Max(0, 2 - 2 * d)) / 2);
        }
    }

    [Fact]
    public void EverybodyTakesASeatByThemselves()
    {
        for (var me = 1; me < 4; me++)
        {
            var b = new PartBench(4, me);
            for (var i = 1; i < 4; i++) if (i != me) b.Crew[i].Station = CrewTables.StationOf((Head)(i - 1));
            b.Step();
            Assert.Equal((Head)(me - 1), b.Heads.Head);
            Assert.True(b.Heads.On);
            Assert.Equal("chase", b.Flight.Cam);
        }
        var pilot = new PartBench(4, 0);
        pilot.Step();
        Assert.Null(pilot.Heads.Head);
        Assert.False(pilot.Heads.On);
    }

    [Fact]
    public void WithTwoPlayersKeyTwoSwitchesMastAndBelly()
    {
        var b = new PartBench(2, 1);
        b.Step();
        b.Press("seat3");
        Assert.Equal(Station.Belly, b.Crew.My.Station);
        b.Press("seat2");
        Assert.Equal(Station.Mast, b.Crew.My.Station);
        b.Press("seat2");
        Assert.Equal(Station.Belly, b.Crew.My.Station);
        var three = new PartBench(3, 1);
        three.Step();
        three.Press("seat2");
        Assert.Equal(Station.Mast, three.Crew.My.Station);
    }

    [Fact]
    public void OnTheGroundEverybodyStaysWhereTheyAre()
    {
        var b = new PartBench(2, 1);
        b.G.Ship.Landed = true;
        b.Step();
        Assert.Null(b.Heads.Head);
        b.Press("seat2");
        Assert.Equal(Head.Mast, b.Heads.Head);
    }

    [Fact]
    public void KeyViewSwitchesBetweenHeadAndCabin()
    {
        var b = new PartBench(2, 1);
        b.Step();
        List<object?> cameras = [];
        b.G.Events.On("camera", cameras.Add);
        b.Press("view");
        Assert.True(b.Heads.Cabin);
        Assert.False(b.Heads.On);
        Assert.Equal(Head.Mast, b.Heads.Head);
        Assert.Equal("cockpit", b.Flight.Cam);
        Assert.Null(b.Heads.Pose(1));
        b.Press("view");
        Assert.True(b.Heads.On);
        Assert.Equal(["cockpit", "chase"], cameras);
    }

    /// <summary>The picture stands in space while the head still has room, then the ship takes it along.</summary>
    [Fact]
    public void ViewIsFixedInSpaceAndGlidesAtItsLimits()
    {
        var b = new PartBench(2, 1);
        b.Run(1);
        var from = Forward(b);
        var start = b.G.Ship.Quat;
        double moved = 0, lowest = 0;
        for (var i = 0; i < 90; i++)
        {
            b.G.Ship.Quat = start * DQuat.FromAxisAngle(DVec3.UnitX, i * 0.01);
            b.Step();
            var pitch = b.Crew.My.AimPitch / MathX.Deg;
            if (pitch > -24.9) moved = Math.Max(moved, Forward(b).AngleTo(from) / MathX.Deg);
            lowest = Math.Min(lowest, pitch);
        }
        Assert.True(moved < 0.6, $"{moved}°");
        Assert.True(lowest is > -25.6 and < -24.5, $"{lowest}°");
    }

    [Fact]
    public void ChaseTurnsTheHeadToThePlace()
    {
        var b = new PartBench(3, 1);
        b.Step();
        var up = b.G.Ship.Pos.Normalized();
        b.Heads.Chase = b.Heads.Place(Head.Mast) + HeadPorts.DirOf(1.4, 0.6).Rotate(b.G.Ship.Quat) * 5e4;
        b.Run(3);
        Assert.True(Forward(b).AngleTo((b.Heads.Chase.Value - b.G.View.Pos).Normalized()) < 0.01);
        b.Heads.Chase = null;
        var kept = Forward(b);
        b.Run(1);
        Assert.True(Forward(b).AngleTo(kept) < 1e-6);
        Assert.True(new DVec3(0, 1, 0).Rotate(b.G.View.Quat).Dot(up) > 0.7);
    }

    /// <summary>What stands almost in the middle stays there, but nothing pulls the view from afar.</summary>
    [Fact]
    public void HeadKeepsUpWithAWishedTarget()
    {
        var b = new PartBench(3, 1);
        b.Run(0.5);
        double angle = 0.05;
        DVec3? Target() => b.G.View.Pos + HeadPorts.DirOf(angle, 0.1).Rotate(b.G.Ship.Quat) * 1e9;
        b.Heads.Target(Target);
        b.Step();
        var off = Forward(b).AngleTo((Target()!.Value - b.G.View.Pos).Normalized());
        for (var i = 0; i < 60; i++)
        {
            angle += 0.01;
            b.Step();
        }
        Assert.Equal(off, Forward(b).AngleTo((Target()!.Value - b.G.View.Pos).Normalized()), 3);
        angle += 1;
        var kept = Forward(b);
        b.Run(0.5);
        Assert.True(Forward(b).AngleTo(kept) < 1e-6);
    }

    [Fact]
    public void AimOfTheHullComesFromTheFirstAtEachHead()
    {
        var b = new PartBench(4, 1);
        b.Step();
        b.Crew[2].Station = b.Crew[3].Station = Station.Stern;
        (b.Crew[2].AimYaw, b.Crew[3].AimYaw) = (3, 2);
        b.Step();
        Assert.Equal(HeadPorts.DirOf(3, 0), b.Heads.Aim(Head.Stern));
        Assert.Null(b.Heads.Aim(Head.Belly));
        Assert.Equal(Head.Mast, b.Heads.Eye);
        b.Crew[2].Lost = true;
        b.Step();
        Assert.Equal(HeadPorts.DirOf(2, 0), b.Heads.Aim(Head.Stern));
    }

    // ---------- Power ----------

    [Fact]
    public void PowerGoesToTheBeamThenToTheCoolingThenToTheControls()
    {
        var b = new PartBench(3, 1);
        b.G.Ship.Landed = false;
        Hold(b, 1);
        Assert.Equal([0, 2], Last(b));
        Assert.Equal(1.25, b.Heads.Boost("speed", 0));
        Assert.Equal(1, b.Heads.Boost("speed"));
        Assert.True(b.Ui.Read("das Schiff darf schneller"));
        // Not again before ten seconds have passed.
        Hold(b, 2);
        Assert.Single(b.Crew.Sent, e => e.Kind == EventKind.Power);
        b.Run(9);
        Assert.Equal(1, b.Heads.Boost("speed", 0));
        b.Crew.Shown[2] = new Figure { Scanning = true };
        Hold(b, 1);
        Assert.Equal([2, 0], Last(b));
        Assert.Equal(1.6, b.Heads.Boost("beam", 2));
        Assert.Equal(1, b.Heads.Boost("beam"));
        b.Run(11);
        b.Crew.Shown.Clear();
        b.Before = () => b.G.Ship.HullHeat = 0.8;
        Hold(b, 1);
        Assert.Equal([0, 1], Last(b));
        Assert.Equal(3, b.Heads.Boost("cool"));
    }

    [Fact]
    public void ReceivedPowerIsCheckedAndDoesNotAddUp()
    {
        var b = new PartBench(3, 0);
        b.Crew[1].Station = Station.Mast;
        b.Crew[2].Station = Station.Belly;
        b.Step();
        double[][] wrong = [[1, 0], [9, 0], [0, 7], [2, 2], [double.NaN, 0], [0, double.NaN], [0, 1.5], [0], []];
        foreach (var v in wrong) b.Crew.Hear(1, EventKind.Power, v);
        b.Crew.Hear(0, EventKind.Power, 1, 0);
        b.Crew.Hear(7, EventKind.Power, 1, 0);
        foreach (var what in (string[])["beam", "cool", "speed"]) for (var s = 0; s < 3; s++) Assert.Equal(1, b.Heads.Boost(what, s));
        for (var i = 0; i < 6; i++) b.Crew.Hear(1, EventKind.Power, 0, 2);
        Assert.Equal(1.25, b.Heads.Boost("speed"));
        Assert.True(b.Ui.Read("Bea gibt dir Kraft"));
        b.Run(6.2);
        Assert.Equal(1, b.Heads.Boost("speed"));
        // From two at once it lasts longer, at most twice as long.
        b.Run(5);
        b.Crew.Hear(1, EventKind.Power, 0, 2);
        b.Crew.Hear(2, EventKind.Power, 0, 2);
        Assert.Equal(1.25, b.Heads.Boost("speed"));
        b.Run(11);
        Assert.Equal(1.25, b.Heads.Boost("speed"));
        b.Run(1.5);
        Assert.Equal(1, b.Heads.Boost("speed"));
    }

    [Fact]
    public void PilotIsFasterWithPower()
    {
        double Reached(bool power)
        {
            var b = new PartBench(2, 0, alt: 9e4);
            b.Crew[1].Station = Station.Mast;
            b.Keys["forward"] = 1;
            for (var i = 0; i < 40; i++)
            {
                if (power && i % 10 == 5) b.Crew.Hear(1, EventKind.Power, 0, 2);
                b.Run(1);
            }
            return b.G.Ship.Speed / b.Flight.Vlim(false);
        }

        var (plain, more) = (Reached(false), Reached(true));
        output.WriteLine($"{plain:F3} and {more:F3} of the limit");
        Assert.True(more / plain > 1.1, $"{plain} and {more}");
    }

    // ---------- Wishes ----------

    [Fact]
    public void WishesOfTheOthersAreShownAndCheckedForSense()
    {
        var b = new PartBench(3, 0);
        b.Crew[1].Station = Station.Mast;
        b.Step();
        var earth = Bodies.All.ToList().FindIndex(x => x.Id == "earth") + 1;
        double[][] wrong = [[1.5, 0, 0, 1], [-1, 0, 0, 1], [99, 0, 0, 1], [0, 3, 0, 0], [0, double.NaN, 0, 1], [earth], []];
        foreach (var v in wrong) b.Crew.Hear(1, EventKind.Sight, v);
        Assert.Empty(b.Heads.Sights());
        b.Crew.Hear(1, EventKind.Sight, earth, 0, 0, 1);
        var one = Assert.Single(b.Heads.Sights());
        Assert.Equal((1, Loc("Erde")), (one.Slot, one.Label));
        Assert.Equal(b.G.World.BodyPos("earth"), one.Pos);
        b.Crew.Hear(1, EventKind.Sight, 0, 0, 0.6, 0.8);
        one = Assert.Single(b.Heads.Sights());
        Near(new DVec3(0, 0.6, 0.8), one.Pos!.Value.Rotate(b.G.World.InertialQuat("moon")) / 1e12, 1e-9);
        b.Crew[1].Station = Station.None;
        Assert.Empty(b.Heads.Sights());
        b.Crew[1].Station = Station.Belly;
        b.Run(12.5);
        Assert.Empty(b.Heads.Sights());

        static string Loc(string de) => de;
    }

    [Fact]
    public void ViewsAndLidDoNotAllocate()
    {
        var b = new PartBench(4, 1);
        b.Heads.Target(() => b.G.World.BodyPos("earth"));
        b.Run(2);
        b.Heads.Update(PartBench.Dt);
        b.Heads.Sights();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            b.Heads.Update(1e-6);
            b.Heads.Late(1e-6);
            b.Heads.Sights();
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static DVec3 Forward(PartBench b) => new DVec3(0, 0, -1).Rotate(b.G.View.Quat);

    private static double[] Last(PartBench b) => b.Crew.Sent.FindLast(e => e.Kind == EventKind.Power).V;

    private static void Hold(PartBench b, double seconds)
    {
        b.Keys["up"] = 1;
        b.Run(seconds);
        b.Keys.Clear();
        b.Step();
    }
}
