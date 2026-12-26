using System.Text.Json;
using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Tests;

/// <summary>Life in the clouds against src/entities/cloudlife.ts (godot/goldens/clouds.json.gz), driven by the same simple flight as in the exporter.</summary>
public class CloudLifeTests
{
    private sealed class Trip
    {
        public readonly CloudTests.Game Game;
        public readonly CloudLife Life;
        public readonly Flight Flight;
        public readonly Scan Scan;
        private readonly DVec3 _sun;

        public Trip(string body, JsonElement start)
        {
            Game = new CloudTests.Game(body).WithTiles();
            var g = Game.G;
            Flight = g.Add(new Flight(g));
            Scan = g.Add(new Scan(g));
            Life = g.Add(new CloudLife(g));
            _ = Life.Init();
            g.Ship.Pos = start.V("p");
            g.Ship.Quat = start.Q("quat");
            _sun = start.V("sunDir");
        }

        /// <summary>step() of the exporter: the game moves nothing but the ship.</summary>
        public void Step(double dt)
        {
            var g = Game.G;
            var s = g.Ship;
            g.Time += dt;
            s.Warnings.Clear();
            Flight.Shake = 0;
            s.Pos = s.Pos.AddScaled(s.Vel, dt);
            s.Alt = g.Altitude(s.Pos);
            s.Speed = s.Vel.Length;
            g.View.Pos = s.Pos;
            g.View.Quat = s.Quat;
            Game.Light(_sun, 0.4);
            Game.Seconds = 20 + g.Time;
            Life.Update(dt);
            g.World.Camera = g.View.Pos;
            Game.Clouds.Late(dt);
            Life.Late(dt);
            g.Tasks.Run();
        }
    }

    private static void CompareShip(JsonElement row, Trip trip, string what)
    {
        var (s, life) = (trip.Game.G.Ship, trip.Life);
        Golden.Near(row.V("ship"), s.Pos, 1e-11, what: what + "ship");
        Golden.Near(row.V("vel"), s.Vel, 1e-6, what: what + "speed");
        Golden.Near(row.V("rate"), s.Rate, 1e-7, what: what + "rate");
        Golden.Near(row.D("shake"), trip.Flight.Shake, 1e-6, what: what + "shake");
        Golden.Near(row.D("gust"), life.Gust, 1e-6, what: what + "gust");
        Golden.Near(row.D("stress"), life.Stress, 1e-9, what: what + "stress");
        Assert.Equal(row.Items("warnings").Select(w => w.GetString()), s.Warnings);
    }

    private static void CompareContext(JsonElement row, CreatureContext c, string what)
    {
        Golden.Near(row.D("time"), c.Time, 1e-12, what: what + "time");
        Golden.Near(row.D("pulse"), c.Pulse, 1e-9, what: what + "pulse");
        Golden.Near(row.D("beatPhase"), c.BeatPhase, 1e-9, what: what + "beat");
        Golden.Near(row.V("playerPos"), c.PlayerPos, 1e-6, what: what + "player");
    }

    [Fact]
    public void Herd_MatchesWeb()
    {
        var data = CloudTests.Data.GetProperty("herd");
        var trip = new Trip("jupiter", data.GetProperty("start"));
        var (g, clouds, herd) = (trip.Game.G, trip.Game.Clouds, trip.Life.Jupiter);
        var s = g.Ship;
        Assert.Same(herd, clouds.Scene("jupiter_wolken"));
        Assert.Null(herd.Anchor("schweber"));
        herd.Call("begin");
        trip.Step(0.05);
        Assert.True(herd.Ready);
        var rows = data.Items("rows").ToDictionary(r => r.GetProperty("i").GetInt32());
        DVec3 heading = default;
        var touched = false;
        for (var i = 0; i < 1500; i++)
        {
            if (i < 900 && herd.Anchor("schweber") is { } animal) heading = (animal - s.Pos).Normalized();
            if (i % 10 == 0 && i < 900) s.Vel = heading * (i < 500 ? 290 : 60);
            if (i == 600) herd.Call("sync");
            if (i == 900) herd.Call("end");
            if (i == 1000)
            {
                var up = s.Pos.Normalized();
                s.Pos = s.Pos.AddScaled(new DVec3(up.Z, 0, -up.X), 3.2e4);
                s.Pos = s.Pos.WithLength(g.EllipsoidRadius(s.Pos) + 1.2e4);
            }
            if (i == 1200) s.Pos = s.Pos.WithLength(g.EllipsoidRadius(s.Pos) - 1.75e4);
            if (i is 1200 or 1400) s.Vel = DVec3.Zero;
            if (i == 1400) s.Pos = s.Pos.WithLength(g.EllipsoidRadius(s.Pos) + 7e5);
            trip.Step(0.05);
            if (!rows.Remove(i, out var row)) continue;
            var what = $"herd {i}: ";
            CompareShip(row, trip, what);
            Assert.Equal(row.GetProperty("placed").GetBoolean(), herd.Placed);
            if (!herd.Placed) continue;
            touched |= herd.Push[0].Length > 1;
            CompareHerd(row, trip, what);
        }
        Assert.Empty(rows);
        Assert.True(touched, "the ship pushed the lead animal");
        Assert.False(herd.Ready);
        Assert.Equal(0, clouds.Field.ClearingR);
    }

    private static void CompareHerd(JsonElement row, Trip trip, string what)
    {
        var (clouds, herd) = (trip.Game.Clouds, trip.Life.Jupiter);
        var animals = herd.Animal!;
        Golden.Near(row.V("pos"), herd.Origin, 1e-11, what: what + "place");
        Golden.Near(row.Q("quat"), herd.Quat, 1e-7, what + "orientation");
        Golden.Near(row.D("distance"), herd.Distance, 1e-6, what: what + "distance");
        Golden.Near(row.D("synced"), herd.Synced, 1e-9, what: what + "synced");
        Golden.Near(row.D("overlayZ"), clouds.OverlayZ, 1e-6, what: what + "overlay");
        var clearing = row.Items("clearing").Select(x => x.D()).ToArray();
        Golden.Near(clearing[0], clouds.Field.ClearingR, 1e-9, what: what + "clearing");
        Golden.Near(new DVec3(clearing[1], clearing[2], clearing[3]), clouds.Field.ClearingPos, 1e-11, what: what + "middle of the clearing");
        var k = 0;
        foreach (var one in row.Items("herd"))
        {
            var f = animals.Herd[new[] { 0, 1, 6, 15 }[k++]];
            Golden.Near(one.V(), f.Position, 1e-6, what: what + "animal");
            Golden.Near(one[3].D(), f.Delay, 1e-9, what: what + "delay");
        }
        Golden.Near(row.V("push"), herd.Push[0], 1e-5, what: what + "push");
        var names = new[] { "schweber", "schweber_ziel", "schweber_2", "schweber_klein", "nichts" };
        var anchors = row.Items("anchors").ToArray();
        for (var i = 0; i < names.Length; i++)
        {
            var actual = herd.Anchor(names[i]);
            Assert.Equal(anchors[i].ValueKind == JsonValueKind.Null, actual is null);
            if (actual is { } at) Golden.Near(anchors[i].V(), at, 1e-11, what: what + names[i]);
        }
        CompareContext(row.GetProperty("ctx"), herd.Context, what);
        Assert.Equal(row.GetProperty("ctx").S("mood"), herd.Context.Mood == CreatureMood.Answer ? "answer" : "calm");
        Golden.Near(row.GetProperty("u").D("uBeat"), animals.Beat, 1e-9, what: what + "uBeat");
        Assert.Equal(row.GetProperty("u").D("uVoice"), animals.Voice);
        Assert.Equal(row.Items("counts").Select(x => x.GetInt32()), new[] { animals.FineRows.Count, animals.CoarseRows.Count });
    }

    [Fact]
    public void Threads_MatchWeb()
    {
        var data = CloudTests.Data.GetProperty("threads");
        var trip = new Trip("venus", data.GetProperty("start"));
        var (g, clouds, life) = (trip.Game.G, trip.Game.Clouds, trip.Life);
        var s = g.Ship;
        var target = data.V("target");
        Golden.Near(target, clouds.Streaks.Nearest(s.Pos)!.Value, 1e-12, what: "target");
        var point = trip.Scan.Find("schwebfaden")!;
        var expected = data.GetProperty("point");
        Assert.Equal((expected.S("label"), expected.S("log"), expected.D("radius"), expected.D("range")), (point.Label(), point.Log, point.Radius, point.Range()));
        Assert.True(point.Life);
        // The first step switches the clouds on, the second one loads.
        trip.Step(0.05);
        trip.Step(0.05);
        Assert.NotNull(life.Threads);
        var rows = data.Items("rows").ToDictionary(r => r.GetProperty("i").GetInt32());
        for (var i = 0; i < 900; i++)
        {
            if (i % 20 == 0) s.Vel = (target - s.Pos).Normalized() * (i < 500 ? 260 : i < 700 ? 25 : 900);
            if (i == 300) trip.Flight.Cam = "chase";
            if (i == 450) trip.Flight.Cam = "cockpit";
            if (i == 700) s.Pos = s.Pos.WithLength(Bodies.Get("venus").R + 4.8e4);
            if (i == 800) s.Pos = s.Pos.WithLength(Bodies.Get("venus").R + 1.4e5);
            trip.Step(0.05);
            if (!rows.Remove(i, out var row)) continue;
            var what = $"threads {i}: ";
            CompareShip(row, trip, what);
            Golden.Near(row.D("threads"), life.ThreadsHere, 1e-7, what: what + "threads");
            Golden.Near(row.D("streak"), clouds.StreakHere, 1e-7, what: what + "streak");
            Assert.Equal(row.D("overlayZ"), clouds.OverlayZ);
            Assert.Equal(row.GetProperty("enabled").GetBoolean(), point.Enabled!());
            Assert.Equal(row.GetProperty("scan").ValueKind == JsonValueKind.Null, point.Pos() is null);
            if (point.Pos() is { } at) Golden.Near(row.V("scan"), at, 1e-11, what: what + "target of the beam");
            CompareThreads(row, life, what);
        }
        Assert.Empty(rows);
        Assert.Null(life.Threads);
    }

    private static void CompareThreads(JsonElement row, CloudLife life, string what)
    {
        if (row.GetProperty("visible").ValueKind == JsonValueKind.Null)
        {
            Assert.Null(life.Threads);
            return;
        }
        var threads = life.Threads!;
        Assert.Equal(row.GetProperty("visible").GetBoolean(), life.ThreadsVisible);
        if (!life.ThreadsVisible) return;
        var expected = row.V("flow");
        // The flow wraps around at 182 m; rounding may put it on the other side.
        var flow = life.Flow - expected;
        Golden.Near(DVec3.Zero, new DVec3(Around(flow.X), Around(flow.Y), Around(flow.Z)), 1e-6, what: what + "flow");
        var place = row.Items("object").Select(x => x.D()).ToArray();
        Golden.Near(new DQuat(place[3], place[4], place[5], place[6]), life.ThreadsTurn, 1e-9, what + "orientation");
        Golden.Near(-life.Flow.Rotate(life.ThreadsTurn), life.ThreadsAt, 1e-12, what: what + "place");
        Golden.Near(row.D("amount"), threads.Amount, 1e-7, what: what + "amount");
        Assert.Equal(row.D("near"), threads.Near);
        Assert.Equal(row.GetProperty("droplets").GetBoolean(), threads.DropletsVisible);
        Golden.Near(row.V("extinction"), life.Haze.Extinction, 1e-12, what: what + "extinction");
        Golden.Near(row.V("inscatter"), life.Haze.Inscatter, 1e-7, what: what + "light of the haze");
        Golden.Near(row.V("drift"), threads.Drift, 1e-9, what: what + "drift");
        var player = threads.Player - row.V("player");
        Golden.Near(DVec3.Zero, new DVec3(Around(player.X), Around(player.Y), Around(player.Z)), 1e-6, what: what + "player");
    }

    private static double Around(double x) => x - 182 * MathX.Round(x / 182);

    [Fact]
    public void Failure_WaitsAndTriesAgain()
    {
        double now = 0;
        var pause = new RetryPause(() => now);
        Assert.True(pause.Due);
        foreach (var seconds in new[] { 3, 6, 12, 24, 30, 30 })
        {
            pause.Fail();
            now += seconds - 0.01;
            Assert.False(pause.Due);
            now += 0.02;
            Assert.True(pause.Due);
        }
        pause.Ok();
        pause.Fail();
        now += 3.01;
        Assert.True(pause.Due);
    }
}
