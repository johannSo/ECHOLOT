using System.Text.Json;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using static Echolot.Tests.Golden;

namespace Echolot.Tests.Crew;

/// <summary>The capsules of the others under the ice of Europa (CREW.md 6 and 12), by hand and against goldens/crewparts.json.gz.</summary>
public class CapsulesTests
{
    private const double RY = DiveLayout.RY;

    private static readonly Lazy<JsonElement> Data = new(() => Load("crewparts").GetProperty("capsules"));

    private static PartBench Under(int players = 3, int me = 0)
    {
        var b = new PartBench(players, me, -1, "europa", 0, _ => 0, true);
        b.G.Ship.Landed = true;
        b.GoDown();
        return b;
    }

    private static Capsules Capsules(PartBench b) => (Capsules)b.Crew.Capsules;

    [Fact]
    public void SamePlacesOnTheArc()
    {
        Assert.Equal(Data.Value.V("stage"), DiveLayout.Stage);
        foreach (var row in Data.Value.Items("arcs"))
        {
            int n = row.GetProperty("n").GetInt32(), own = row.GetProperty("own").GetInt32();
            var b = new PartBench(n, own, -1, "europa", 0, null, true);
            for (var i = 0; i < n; i++) if (i != own) b.Capsule(i, 0, 0, 0);
            var center = row.V("center");
            b.Crew.Capsules.Arc(center, row.D("radius"));
            Near(row.V("berth"), b.Dive.Berth!.Value, 1e-9, 1, $"{own} of {n}");
            b.Crew.Capsules.Arc(null);
            Assert.Null(b.Dive.Berth);
        }
    }

    [Fact]
    public void LampsDimInFrontOfFriendsAsInTheBrowserVersion()
    {
        var b = Under();
        foreach (var row in Data.Value.Items("ahead"))
        {
            var v = row.EnumerateArray().Select(x => x.D()).ToArray();
            b.Crew[1].Body = new CrewBody { Dive = true, Pos = At(6) };
            b.Crew[2].Body = new CrewBody { Dive = true, Pos = At(9) };
            Near(v[12], b.Crew.Capsules.Ahead(At(0), At(3), 26), 1e-9);

            DVec3 At(int k) => new(v[k], v[k + 1], v[k + 2]);
        }
    }

    [Fact]
    public void OthersFadeInAndOut()
    {
        var b = Under();
        var body = b.Capsule(1, 0, -14, -20);
        body.Fwd = new DVec3(1, 0, 0);
        Assert.Null(b.Crew.Capsules.At(1));
        b.Run(0.5);
        Assert.Equal(body.Pos, b.Crew.Capsules.At(1));
        var c = Capsules(b).Shown(1)!;
        Assert.Equal(0.45, c.K, 2);
        Assert.True(c.On);
        Assert.True(new DVec3(0, 0, -1).Rotate(c.Quat).AngleTo(body.Fwd) < 1e-6);
        Assert.Null(b.Crew.Capsules.At(0));
        Assert.Null(b.Crew.Capsules.At(7));
        // Turns after the body, not at once.
        b.Run(1);
        body.Fwd = new DVec3(0, 0, -1);
        b.Step();
        Assert.InRange(new DVec3(0, 0, -1).Rotate(c.Quat).AngleTo(body.Fwd), 1, 1.5);
        // Coming up or lost: the lights go out first.
        b.Crew[1].Body = null;
        b.Run(0.5);
        Assert.Equal(0.6, c.K, 1);
        Assert.True(b.Crew.Capsules.At(1)!.Value.Y > body.Pos.Y + 0.6);
        b.Run(1);
        Assert.Null(b.Crew.Capsules.At(1));
        Assert.False(c.On);
        // In the shaft nobody is seen.
        b.Capsule(1, 0, 9, 0);
        b.Run(0.3);
        Assert.Null(b.Crew.Capsules.At(1));
    }

    [Fact]
    public void LampsOfTheOthers()
    {
        var b = Under();
        // 20 m of free water ahead of it, and nobody in its way.
        var body = b.Capsule(1, 8, -14, -14);
        body.Fwd = new DVec3(0, 0, -1);
        b.Run(4);
        var c = Capsules(b).Shown(1)!;
        Assert.Equal(1, c.Auto, 2);
        Assert.Equal(520, c.Beam, 0);
        Assert.Equal(9.02, c.Lens, 1);
        Assert.Equal(2.2, c.Halo, 1);
        Assert.InRange(c.Mark, 0.8, 1.61);
        Assert.Equal(b.Crew[1].Color, c.Color);
        Near(c.P - b.Dive.Water.Camera, c.Pos);
        // It looks at me: dimmed, or I would be blinded.
        b.Capsule(1, b.Dive.Local.X, b.Dive.Local.Y, b.Dive.Local.Z - 6).Fwd = new DVec3(0, 0, 1);
        b.Run(3);
        Assert.InRange(c.Auto, 0.1, 0.35);
        b.Crew[1].Body!.Lamp = false;
        b.Run(4);
        Assert.True(c.Beam < 1);
        // In quiet pictures only the one who is meant shines.
        b.Capsule(1, 8, -14, -14);
        b.Capsule(2, -8, -14, -14);
        b.Run(4);
        b.Story.Cine = true;
        b.Step();
        Assert.Equal(0.3 * 520, c.Beam, 0);
        b.Crew.Capsules.Lift(1, 3);
        b.Run(1);
        Assert.Equal(520, c.Beam, 0);
        Assert.Equal(0.3 * 520, Capsules(b).Shown(2)!.Beam, 0);
        b.Run(3);
        Assert.Equal(0.3 * 520, c.Beam, 0);
        // Farther than 70 m the light does not reach, farther than 130 m nothing is seen.
        b.Capsule(1, 8, -14, -100);
        b.Run(0.2);
        Assert.True(c.On);
        Assert.Equal(0, c.Beam);
        b.Capsule(1, 8, -14, -160);
        b.Run(0.2);
        Assert.False(c.On);
    }

    [Fact]
    public void TheirHeadlightsShineOnIceAndWreck()
    {
        var b = Under();
        b.Capsule(1, 8, -14, -14).Fwd = new DVec3(1, 0, 0);
        b.Run(4);
        var c = Capsules(b).Shown(1)!;
        var lamps = Capsules(b).Lamps;
        Assert.True(lamps.On);
        Assert.Equal(c.Beam, lamps.Cones[0].Light);
        // Straight ahead is east now: the lamps stand 1.12 m in front of the middle and 0.98 m to its sides.
        Near(new DVec3(1, 0, 0), lamps.Cones[0].Dir, 1e-6);
        Near(c.Pos + new DVec3(1.12, -0.42, 0), lamps.Cones[0].Pos, 1e-6);
        Near(c.Pos + new DVec3(1.12, -0.42, -0.98), lamps.Glows[0].Pos, 1e-6);
        Near(c.Pos + new DVec3(1.12, -0.42, 0.98), lamps.Glows[1].Pos, 1e-6);
        Assert.Equal(c.Halo, lamps.Glows[1].Light);
        Assert.Equal(0, lamps.Cones[1].Light);
        Assert.Equal(DiveWater.Extinction, lamps.Absorb);
        Assert.Equal((0.752, 1), lamps.Spread);
        // Two of them, each with a light of its own.
        b.Capsule(2, -8, -14, -14);
        b.Run(2);
        Assert.True(lamps.Cones[1].Light > 0 && lamps.Glows[3].Light > 0);
        // Far away, or back on the ice: off.
        b.Capsule(1, 8, -14, -100);
        b.Crew[2].Body = null;
        b.Run(2);
        Assert.False(lamps.On);
    }

    [Fact]
    public void CapsulesPushEachOtherApart()
    {
        var b = Under();
        b.Run(3);
        var p = b.Dive.Local;
        b.Capsule(1, p.X + 1, p.Y, p.Z);
        b.Run(4);
        Assert.True(b.Dive.Local.X < p.X - 0.8, $"{b.Dive.Local.X - p.X}");
        // Exactly in the same place: apart by number.
        p = b.Dive.Local;
        b.Capsule(1, p.X, p.Y, p.Z);
        b.Run(1);
        Assert.True(b.Dive.Local.X > p.X + 0.1);
    }

    [Fact]
    public void SonarOfTheOthersIsSeen()
    {
        var b = Under();
        b.Capsule(1, 5, -14, -20);
        b.Step();
        b.Crew.Hear(1, EventKind.Sonar);
        b.Crew.Hear(0, EventKind.Sonar);
        b.Crew.Hear(2, EventKind.Sonar);
        b.Run(1);
        var water = b.Dive.Water;
        Assert.Equal(49, water.ShellRadius[0], 1);
        var q = 1 - 49 / 190.0;
        Near(new DVec3(0.2, 0.85, 1.05) * (0.7 * q * q), water.ShellColor[0], 1e-2);
        Near(new DVec3(5, -14, -20) - water.Camera, water.ShellPos[0]);
        Assert.Equal(DVec3.Zero, water.ShellColor[1]);
        // Two at most: the oldest goes.
        b.Crew.Hear(1, EventKind.Sonar);
        b.Crew.Hear(1, EventKind.Sonar);
        b.Step();
        Assert.True(water.ShellRadius[0] < 5);
        b.Run(4.1);
        Assert.Equal(DVec3.Zero, water.ShellColor[0]);
    }

    [Fact]
    public void EverybodyDriftsToTheirBerth()
    {
        var b = Under(3, 2);
        b.Capsule(0, 118, -5, -900);
        b.Capsule(1, 117, -5, -902);
        Assert.True(b.Crew.Capsules.Settled);
        var middle = b.Dive.Wreck.Middle + new DVec3(0, RY, 0);
        b.Dive.Put(DiveLayout.Stage + new DVec3(-4, RY - 2, 5), 0);
        b.Crew.Capsules.Arc(middle);
        Assert.False(b.Crew.Capsules.Settled);
        var berth = b.Dive.Berth!.Value;
        b.Run(20);
        Assert.True(b.Crew.Capsules.Settled, $"{b.Dive.Local.DistanceTo(berth)} m");
        // Whoever goes moves the arc within a second.
        b.Crew[0].Body = null;
        b.Run(1.1);
        Assert.True(b.Dive.Berth!.Value.DistanceTo(berth) > 1);
        b.Crew.Capsules.Arc(null);
        Assert.Null(b.Dive.Berth);
    }

    [Fact]
    public void KeyIBringsTheCapsuleToTheGroup()
    {
        var b = Under();
        var body = b.Capsule(1, 30, -14, -95);
        body.Fwd = new DVec3(0, 0, -1);
        b.Step();
        b.Press("group");
        b.Run(0.1);
        Assert.InRange(b.Dive.Pos.DistanceTo(body.Pos), 3, 6.5);
        b.Run(1);
        Assert.False(b.Dive.Locked);
    }

    [Fact]
    public void NothingIsAllocatedPerFrame()
    {
        var b = Under();
        b.Capsule(1, 5, -14, -20).Vel = new DVec3(0, 0, -3);
        b.Capsule(2, -5, -14, -20);
        b.Run(1);
        b.Crew.Hear(1, EventKind.Sonar);
        var capsules = Capsules(b);
        capsules.Update(PartBench.Dt);
        capsules.Late(PartBench.Dt);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 90; i++)
        {
            capsules.Update(PartBench.Dt);
            capsules.Late(PartBench.Dt);
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
