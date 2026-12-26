using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using static Echolot.Tests.Golden;

namespace Echolot.Tests;

/// <summary>The dust under the hammer of a prospector against src/render/ring.ts (bodies.json, "dust").</summary>
public class DustRingTests
{
    private static readonly JsonElement Data = Load("bodies").GetProperty("dust");

    /// <summary>The waves of ground of the exporter.</summary>
    private sealed class Waves : ITerrain
    {
        public double HeightAt(in DVec3 dir)
        {
            var n = dir.Normalized();
            return 3 * Math.Sin(n.X * 4e5) + 2 * Math.Cos(n.Y * 3e5 + n.Z * 1e5);
        }

        public double Altitude(in DVec3 pos) => pos.Length - Bodies.Get("moon").R - HeightAt(pos);
        public DVec3 NormalAt(in DVec3 pos, double eps = 1) => pos.Normalized();
        public int Pending => 0;
        public int Drawn => 1;
        public bool NearReady => true;
        public double? SeaLevel => null;
    }

    private static GameCore Game(string body)
    {
        var g = new GameCore(new MemoryStorage(), 1);
        g.World.SetRef(body);
        g.SurfaceId = body;
        g.Terrain = new Waves();
        return g;
    }

    [Fact]
    public void Run_MatchesWeb()
    {
        var g = Game("moon");
        var ring = new DustRing(g, Data.D("speed")) { SunLit = _ => 0.75 };
        var at = Data.V("at");
        var i = 0;
        var drawn = 0;
        foreach (var e in Data.Items("rows"))
        {
            switch (i)
            {
                case 0: ring.Prepare(at); break;
                case 16: ring.Blow(at, 1); break;
                case 24: ring.Blow(at, 2); break;
                case 33: ring.Blow(at, 3); break;
                case 34: ring.Launch(at); break;
                case 100: ring.Blow(at, 4); break;
            }
            ring.Late(e.D("dt"), Data.D("grav"));
            Assert.Equal(e.GetProperty("fill").GetInt32(), ring.Sampled);
            Assert.Equal(e.GetProperty("wall").GetBoolean(), ring.WallVisible);
            Assert.Equal(e.GetProperty("grains").GetBoolean(), ring.GrainsVisible);
            if (i == 3) Heights(Data.GetProperty("sampled").GetProperty("heights"), ring);
            i++;
            if (!ring.GrainsVisible) continue;
            drawn++;
            Near(e.D("uR"), ring.Front, 1e-9, what: "uR");
            Near(e.D("uFall"), ring.Fall, 1e-9, what: "uFall");
            Near(e.D("uK"), ring.Density, 1e-9, what: "uK");
            Near(e.D("uT"), ring.Time, 1e-9, what: "uT");
            Near(e.D("uLit"), ring.Lit, what: "uLit");
            Near(e.D("uGrav"), ring.Gravity, what: "uGrav");
            Assert.Equal(e.D("uAir") > 0.5, ring.Air);
            Near(e.V("uCol"), ring.Color, what: "uCol");
            for (var k = 0; k < 5; k++) Near(e.GetProperty("uB")[k].D(), ring.Blows[k], 1e-9, what: "uB");
        }
        Assert.InRange(drawn, 100, 189);
        Heights(Data.GetProperty("heights"), ring);
        Near(Data.Q("turn"), ring.Turn, 1e-9, "turn");
        Near(at, ring.At, what: "place");
    }

    private static void Heights(JsonElement expected, DustRing ring)
    {
        Assert.Equal(expected.GetArrayLength(), ring.Heights.Length);
        for (var k = 0; k < ring.Heights.Length; k++) Assert.Equal(expected[k].D(), ring.Heights[k], 1e-4);
    }

    [Fact]
    public void Colours_FollowTheGround()
    {
        foreach (var e in Data.Items("colours"))
        {
            var g = Game(e.S("id"));
            var ring = new DustRing(g, 9);
            ring.Launch(MathX.LatLonToDir(1, 2) * g.World.Ref.R);
            ring.Late(0.02, 1);
            Near(e.V("uCol"), ring.Color, what: e.S("id"));
            Assert.Equal(e.D("uAir") > 0.5, ring.Air);
        }
    }

    [Fact]
    public void Meshes_MatchWeb()
    {
        var wall = DustRingMesh.Wall();
        var e = Data.GetProperty("wall");
        Assert.Equal(e.GetProperty("indices").GetInt32(), wall.Indices.Length);
        foreach (var (name, values, size) in ((string, float[], int)[])[("position", wall.Points, 3), ("aS", wall.Shells, 4)])
        {
            var a = e.GetProperty("attributes").GetProperty(name);
            Assert.Equal(a.GetProperty("count").GetInt32() * size, values.Length);
            Near(a.D("sum"), values.Sum(x => (double)Math.Abs(x)), 1e-6, what: name);
            foreach (var row in a.Items("samples"))
                for (var c = 0; c < size; c++) Near(row[c + 1].D(), values[row[0].GetInt32() * size + c], 1e-6, what: $"{name} {row[0]}");
        }
        var hash = 0x811c9dc5u;
        foreach (var b in System.Runtime.InteropServices.MemoryMarshal.AsBytes(wall.Indices.AsSpan())) hash = unchecked((hash ^ b) * 0x01000193);
        Assert.Equal(e.GetProperty("indexHash").GetUInt32(), hash);

        var grains = DustRingMesh.Grains();
        var q = Data.GetProperty("grains");
        Assert.Equal(q.GetProperty("count").GetInt32() * 4, grains.Random.Length);
        Near(q.D("sum"), grains.Random.Sum(x => (double)x), 1e-6, what: "grains");
        for (var i = 0; i < 40; i++)
        {
            Assert.Equal((float)q.GetProperty("first")[i].D(), grains.Random[i]);
            Assert.Equal((float)q.GetProperty("last")[i].D(), grains.Random[^(40 - i)]);
        }
        foreach (var kind in q.Items("kinds")) Assert.Equal(kind[1].D(), grains.Kinds[kind[0].GetInt32()]);
    }

    [Fact]
    public void Late_AllocatesNothing()
    {
        var g = Game("moon");
        var ring = new DustRing(g, 9) { SunLit = _ => 1 };
        var at = Data.V("at");
        ring.Launch(at);
        ring.Late(0.016, 1.62);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++) ring.Late(0.016, 1.62);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
