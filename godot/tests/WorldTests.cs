using System.Text.Json;
using Echolot.Core.Maths;
using Echolot.Core.World;
using static Echolot.Tests.Golden;

namespace Echolot.Tests;

public class WorldTests
{
    private static readonly JsonElement Data = Load("ephemeris");

    private static WorldModel At(double jd, string reference = "earth")
    {
        var world = new WorldModel { Jd = jd };
        world.SetRef(reference);
        world.Update(0);
        return world;
    }

    [Fact]
    public void BodyTable_MatchesWeb()
    {
        var expected = Data.Items("bodies").ToArray();
        Assert.Equal(expected.Length, Bodies.All.Count);
        for (var i = 0; i < expected.Length; i++)
        {
            var (e, b) = (expected[i], Bodies.All[i]);
            Assert.Equal(e.S("id"), b.Id);
            Assert.Equal(e.D("R"), b.R);
            Assert.Equal(e.D("mu"), b.Mu);
            Assert.Equal(e.D("g"), b.G);
            Assert.Equal(e.D("flat"), b.Flat);
            Assert.Equal(e.D("geoAlbedo"), b.GeoAlbedo);
            Assert.Equal(e.GetProperty("landable").GetBoolean(), b.Landable);
            Assert.Equal(e.TryGetProperty("atmo", out var atmo), b.Atmo is not null);
            if (b.Atmo is { } a)
            {
                Assert.Equal(atmo.D("top"), a.Top);
                Assert.Equal(atmo.D("hR"), a.HR);
                Assert.Equal(atmo.D("hM"), a.HM);
                Assert.Equal(atmo.GetProperty("mieAbs")[2].D(), a.MieAbs[2]);
            }
        }
    }

    [Fact]
    public void Ephemeris_MatchesWeb()
    {
        var checkedBodies = 0;
        foreach (var date in Data.Items("dates"))
        {
            foreach (var r in date.Items("refs"))
            {
                var world = At(date.D("jd"), r.S("ref"));
                if (r.S("ref") == "sun")
                {
                    world.Camera = Data.V("cameraForSunRef");
                    world.Update(0);
                }
                Near(r.V("sunDir"), world.SunDir, 1e-9);
                Near(r.D("sunDist"), world.SunDist, 1e-9);
                Near(r.D("sunE"), world.SunE(), 1e-9);
                Near(r.D("sunEAt"), world.SunE(r.V("at")), 1e-9);
                Near(r.D("lightDelayToEarth"), world.LightDelayToEarth(r.V("at")), 1e-9);
                Near(r.Q("inertToRef"), world.InertialToRef, 1e-9);
                foreach (var b in r.GetProperty("bodies").EnumerateObject())
                {
                    Near(b.Value.V("pos"), world.BodyPos(b.Name), 1e-9, what: b.Name);
                    Near(b.Value.Q("quat"), world.BodyQuat(b.Name), 1e-9, b.Name);
                    checkedBodies++;
                }
            }
            var plain = At(date.D("jd"));
            foreach (var b in date.GetProperty("inertial").EnumerateObject())
            {
                Near(b.Value.V("pos"), plain.InertialPos(b.Name), 1e-9, what: b.Name);
                Near(b.Value.Q("quat"), plain.InertialQuat(b.Name), 1e-9, b.Name);
                Near(b.Value.V("pos"), plain.InertialPosAt(b.Name, date.D("jd")), 1e-9, what: b.Name);
            }
            Assert.True(Math.Abs(date.D("unixMs") - (plain.Date - DateTime.UnixEpoch).TotalMilliseconds) <= 1.5);
        }
        Assert.True(checkedBodies >= 32 * 5);
        foreach (var r in Data.Items("raDecToInertial")) Near(r.V("dir"), WorldModel.RaDecToInertial(r.D("ra"), r.D("dec")));
    }

    [Fact]
    public void Stepping_MatchesWeb()
    {
        var world = new WorldModel();
        var stepping = Data.GetProperty("stepping");
        var step = 0;
        foreach (var r in stepping.Items("steps"))
        {
            for (; step < r.GetProperty("step").GetInt32(); step++) world.Update(stepping.D("dt"));
            Assert.Equal(r.D("jd"), world.Jd);
            Near(r.V("moon"), world.InertialPos("moon"), 1e-9);
        }
    }

    [Fact]
    public void Convert_MatchesWeb()
    {
        foreach (var date in Data.Items("dates"))
        {
            foreach (var r in date.Items("convert"))
            {
                var world = At(date.D("jd"), r.S("from"));
                var (input, output) = (r.GetProperty("in"), r.GetProperty("out"));
                var (pos, quat) = (input.V("pos"), input.Q("quat"));
                var (_, turn) = world.Converted(pos, r.S("to"));
                world.Convert(ref pos, ref quat, r.S("to"));
                // Positions pass through distances of up to 1e12 m, where a double resolves about 1e-4 m.
                Near(output.V("pos"), pos, 1e-9, 1e6);
                Near(output.Q("quat"), quat, 1e-9);
                var turned = input.Items("vecs").Select(v => v.V().Rotate(turn)).ToArray();
                var expected = output.Items("vecs").Select(v => v.V()).ToArray();
                for (var i = 0; i < expected.Length; i++) Near(expected[i], turned[i], 1e-9);
            }
        }
    }

    [Fact]
    public void Convert_RoundTrip()
    {
        var world = new WorldModel();
        var start = new DVec3(6.8e6, 1.2e6, -3.1e6);
        var orientation = DQuat.FromEuler(0.3, -1.1, 0.7);
        var (pos, quat) = (start, orientation);
        world.Convert(ref pos, ref quat, "moon");
        world.SetRef("moon");
        world.Convert(ref pos, ref quat, "earth");
        Assert.True((pos - start).Length <= 1e-3, $"{(pos - start).Length} m");
        Near(orientation, quat, 1e-12);
    }

    [Fact]
    public void Update_DoesNotAllocate()
    {
        var world = new WorldModel();
        world.Update(0.01);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++) world.Update(0.01);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Tables_AreComplete()
    {
        Assert.Equal(7, Places.All.Count);
        Assert.Equal("moon", Places.Get("daedalus").Body);
        Assert.Equal(-1, Places.Get("verona").SunSide);
        Assert.All(Places.All, p => Assert.NotNull(Bodies.Find(p.Body)));
        Assert.All(Bodies.All.Where(b => b.Landable), b => Assert.NotNull(Looks.Get(b.Style).Rocks));
        Assert.Null(Looks.Get("moon").Aerial);
        Assert.Equal(1.16, Looks.Get("mars").Aerial!.Hue[0]);
    }
}
