using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Tests.Crew;

public class TrackTests
{
    private sealed record Number(int N);

    /// <summary>"Bahn" in tests/crewunit.mjs.</summary>
    [Fact]
    public void Track_FollowsSmoothlyAndStops()
    {
        var random = new Rng(11);
        var track = new Track<Number>();
        static DVec3 At(double t) => new(80 * Math.Sin(t * 0.25), 20 * Math.Cos(t * 0.3), t * 6);
        static DVec3 Vel(double t) => new(20 * Math.Cos(t * 0.25), -6 * Math.Sin(t * 0.3), 6);
        static DVec3 Base(string? body) => body == "moon" ? DVec3.Zero : new DVec3(4e8, 0, 0);
        var line = new List<(double At, Sample<Number> S)>();
        double error = 0, last = 0, step = 0;
        var refs = new List<string?>();
        DVec3? before = null;
        for (var i = 0; i < 1800; i++)
        {
            var t = i / 60.0;
            var body = t < 20 ? "moon" : "earth";
            if (i % 6 == 0 && random.Next() > 0.05)
            {
                line.Add((t + 0.05 + random.Next() * 0.12, new Sample<Number>(t, body, At(t) + Base(body), Vel(t), DQuat.FromAxisAngle(DVec3.UnitY, t * 0.3), new Number(i))));
            }
            foreach (var x in line.Where(x => x.At <= t).OrderBy(x => x.At)) track.Push(x.S, t);
            line.RemoveAll(x => x.At <= t);
            if (!track.At(t, out var shown) || t < 2) continue;
            if (refs.Count == 0 || refs[^1] != shown.Ref)
            {
                refs.Add(shown.Ref);
                before = null;
                last = 0;
            }
            Assert.True(shown.T >= last, "backwards");
            last = shown.T;
            if (Math.Abs(shown.T - 20) > 0.6) error = Math.Max(error, (At(shown.T) + Base(shown.Ref)).DistanceTo(shown.Pos));
            if (before is { } p) step = Math.Max(step, p.DistanceTo(shown.Pos));
            before = shown.Pos;
        }
        Assert.Equal(["moon", "earth"], refs);
        Assert.True(error < 0.35, $"error {error:F2} m");
        Assert.True(step < 1.2, $"step {step:F2} m");
        var end = track.Last!.Value;
        track.At(end.T + 5, out var rest);
        Assert.Equal(0, rest.Vel.Length);
        Assert.True(rest.Pos.DistanceTo(end.Pos) < 25 * 0.25);
    }

    [Fact]
    public void Track_MatchesWeb()
    {
        var track = new Track<Number>();
        var compared = 0;
        foreach (var step in CrewGolden.Part("track").EnumerateArray())
        {
            var t = step.D("t");
            foreach (var s in step.Items("push")) track.Push(new Sample<Number>(s[0].GetDouble(), s[1].GetString(), s[2].V(), s[3].V(), s[4].Q(), new Number(0)), t);
            if (step.GetProperty("clear").GetBoolean()) track.Clear();
            var there = track.At(t, out var shown);
            var o = step.GetProperty("out");
            Assert.Equal(o.ValueKind != JsonValueKind.Null, there);
            if (!there) continue;
            var what = $"t = {t}";
            Assert.Equal(o[1].GetString(), shown.Ref);
            Golden.Near(o[0].GetDouble(), shown.T, 1e-13, what: what);
            Golden.Near(o[2].V(), shown.Pos, 1e-12, what: what);
            Golden.Near(o[3].V(), shown.Vel, 1e-12, what: what);
            Golden.Near(o[4].Q(), shown.Quat, 1e-12, what);
            Golden.Near(o[5].GetDouble(), track.Delay, 1e-13, what: what);
            Golden.Near(o[6].GetDouble(), track.K, 1e-12, what: what);
            Assert.Equal(o[7].Maybe(), track.A?.T);
            Assert.Equal(o[8].Maybe(), track.B?.T);
            Golden.Near(o[9].GetDouble(), track.Age(t), 1e-13, what: what);
            compared++;
        }
        Assert.True(compared > 1700);
    }

    [Fact]
    public void Figures_AreShownAsInTheWeb()
    {
        var track = new Track<Figure>();
        var member = new Member { Slot = 1 };
        var body = new CrewBody();
        foreach (var e in CrewGolden.Part("figures").EnumerateArray())
        {
            if (e.GetProperty("pushes") is { ValueKind: JsonValueKind.Array } pushes)
            {
                track = new Track<Figure>();
                member = new Member { Slot = 1 };
                body = new CrewBody();
                foreach (var p in pushes.EnumerateArray()) track.Push(NetBody.SampleOf(Wire.DecodeFigure(p[1].GetString())!), p[0].GetDouble());
            }
            var what = $"track {e.GetProperty("track")} at {e.D("now")}";
            Assert.Equal(e.GetProperty("got").GetBoolean(), NetBody.Show(track, e.D("now"), member, body, "mars") is not null);
            var m = e.GetProperty("member");
            Golden.Near(m.GetProperty("aim").D("yaw"), member.AimYaw, what: what);
            Golden.Near(m.GetProperty("aim").D("pitch"), member.AimPitch, what: what);
            Golden.Near(m.D("o2"), member.O2, what: what);
            Golden.Near(m.D("level"), member.Level, what: what);
            Assert.Equal((m.D("noise"), m.D("beam"), m.D("fill"), m.D("carry")), (member.Noise, member.Beam, member.Fill, member.Carry));
            Assert.Equal(m.S("station"), member.Station.ToString().ToLowerInvariant());
            Assert.Equal((m.GetProperty("menu").GetBoolean(), m.GetProperty("hidden").GetBoolean(), m.GetProperty("away").GetBoolean()), (member.Menu, member.Hidden, member.Away));
            var b = e.GetProperty("body");
            Assert.Equal(b.ValueKind == JsonValueKind.Null, member.Body is null);
            if (member.Body is null) continue;
            Golden.Near(b.V("pos"), body.Pos, what: what);
            Golden.Near(b.V("vel"), body.Vel, what: what);
            Golden.Near(b.V("up"), body.Up, what: what);
            Golden.Near(b.V("fwd"), body.Fwd, what: what);
            Golden.Near(b.V("face"), body.Face, what: what);
            Golden.Near(b.D("pitch"), body.Pitch, what: what);
            Golden.Near(b.D("footH"), body.FootH, what: what);
            Golden.Near(b.D("clipT"), body.ClipT, what: what);
            Assert.Equal((b.S("state"), b.S("clip")), (body.State.ToString().ToLowerInvariant(), body.Clip));
            bool On(string name) => b.GetProperty(name).GetBoolean();
            Assert.Equal((On("grounded"), On("lamp"), On("visor"), On("receiver"), On("dive")), (body.Grounded, body.Lamp, body.Visor, body.Receiver, body.Dive));
            var g = b.GetProperty("gait");
            Golden.Near(g.D("phase"), body.Gait.Phase, what: what);
            Golden.Near(g.D("right"), body.Gait.Right, what: what);
            Golden.Near(g.D("lope"), body.Gait.Lope, what: what);
            Golden.Near(g.D("move"), body.Gait.Move, what: what);
            Golden.Near(g.D("speed"), body.Gait.Speed, what: what);
            Golden.Near(g.D("stride"), body.Gait.Stride, what: what);
        }
    }

    [Fact]
    public void Ships_AreShownAsInTheWeb()
    {
        var track = new Track<ShipPacket>();
        var g = new GameCore(new MemoryStorage(), 1);
        foreach (var e in CrewGolden.Part("ships").EnumerateArray())
        {
            if (e.GetProperty("pushes") is { ValueKind: JsonValueKind.Array } pushes)
            {
                track = new Track<ShipPacket>();
                g = new GameCore(new MemoryStorage(), 1);
                g.World.SetRef("moon");
                g.SetMode(e.S("mode"));
                foreach (var p in pushes.EnumerateArray()) track.Push(NetBody.SampleOf(Wire.DecodeShip(p[1].GetString())!), p[0].GetDouble());
            }
            var what = $"track {e.GetProperty("track")} at {e.D("now")}";
            if (e.TryGetProperty("take", out _)) NetBody.TakeShip(g, track, e.D("now"));
            else Assert.Equal(e.GetProperty("got").GetBoolean(), NetBody.ShowShip(g, track, e.D("now")));
            var (s, q) = (g.Ship, e.GetProperty("ship"));
            Assert.Equal(q.S("ref"), g.World.Ref.Id);
            Golden.Near(q.V("pos"), s.Pos, what: what);
            Golden.Near(q.V("vel"), s.Vel, what: what);
            Golden.Near(q.Q("quat"), s.Quat, what: what);
            Golden.Near(q.V("rate"), s.Rate, what: what);
            Golden.Near(q.V("rcs"), s.Rcs, what: what);
            Golden.Near(q.V("rcsRot"), s.RcsRot, what: what);
            foreach (var (name, value) in new[] { ("fuel", s.Fuel), ("throttle", s.Throttle), ("gear", s.Gear), ("gearTarget", s.GearTarget), ("thrMain", s.ThrMain), ("thrLift", s.ThrLift) })
            {
                Golden.Near(q.D(name), value, what: $"{what}: {name}");
            }
            Golden.Near(q.D("alt"), s.Alt, 1e-12, 1e6, what);
            Assert.Equal((q.GetProperty("landed").GetBoolean(), q.GetProperty("lights").GetBoolean(), q.GetProperty("decoupled").GetBoolean()), (s.Landed, s.Lights, s.Decoupled));
        }
    }
}
