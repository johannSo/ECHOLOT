using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Tests;

/// <summary>
/// Lightning, sparks, tracks and ice against src/render/{bolt,sparks,tracks,icechunks}.ts and the driving of sparks and tracks
/// in src/entities/schuerfer.ts (godot/goldens/weather.json.gz).
/// </summary>
public class WeatherTests
{
    private static readonly JsonElement Data = Golden.Load("weather");

    private sealed class Ground(Func<DVec3, double> height, Func<DVec3, DVec3> normal) : ITerrain
    {
        public double HeightAt(in DVec3 dir) => height(dir);
        public double Altitude(in DVec3 pos) => 0;
        public DVec3 NormalAt(in DVec3 pos, double eps = 1) => normal(pos);
        public int Pending => 0;
        public int Drawn => 1;
        public bool NearReady => true;
        public double? SeaLevel => null;
    }

    private static GameCore OnMoon(ITerrain ground)
    {
        var g = new GameCore(new MemoryStorage(), 12345);
        g.SetRef("moon");
        g.Terrain = ground;
        g.SurfaceId = "moon";
        g.SurfaceReady = true;
        g.Pipeline.RefLum = 2.5;
        g.Pipeline.Height = 900;
        g.View.Fov = 62;
        return g;
    }

    /// <summary>Count, sum and samples of an attribute. The browser version hands floats to the graphics card as well.</summary>
    private static void Compare(JsonElement expected, ReadOnlySpan<float> actual, double tolerance, string what)
    {
        var size = expected.GetProperty("samples")[0].GetArrayLength() - 1;
        Assert.Equal(expected.D("count"), actual.Length / size);
        double sum = 0;
        foreach (var x in actual) sum += Math.Abs((double)x);
        Golden.Near(expected.D("sum"), sum, tolerance * 10, what: $"{what} sum");
        foreach (var row in expected.Items("samples"))
        {
            var i = row[0].GetInt32();
            for (var n = 0; n < size; n++) Golden.Near(row[n + 1].D(), actual[i * size + n], tolerance, what: $"{what} {i}.{n}");
        }
    }

    /// <summary>The same columns of all rows as one array.</summary>
    private static float[] Columns(ReadOnlySpan<float> rows, int stride, int from, int size)
    {
        var result = new float[rows.Length / stride * size];
        for (var i = 0; i < rows.Length / stride; i++) rows.Slice(i * stride + from, size).CopyTo(result.AsSpan(i * size));
        return result;
    }

    [Fact]
    public void BoltVertices_MatchWeb()
    {
        // Two strokes one after the other from the same generator
        var rng = new Rng(12345);
        foreach (var row in Data.Items("bolt"))
        {
            var bolt = new BoltPath(rng, row.V("at"), row.V("up"));
            Compare(row.GetProperty("position"), bolt.Positions, 1e-6, "position");
            Compare(row.GetProperty("aD"), bolt.Directions, 1e-6, "aD");
            Compare(row.GetProperty("aK"), bolt.Sides, 1e-6, "aK");
        }
    }

    [Fact]
    public void SparkInstances_MatchWeb()
    {
        var (numbers, kinds) = Sparks.Instances();
        Compare(Data.GetProperty("sparks").GetProperty("iA"), numbers, 0, "iA");
        Compare(Data.GetProperty("sparks").GetProperty("iK"), kinds, 0, "iK");
    }

    [Fact]
    public void Sparks_MatchWeb()
    {
        var data = Data.GetProperty("sparks");
        var g = OnMoon(new Ground(_ => 0, p => p.Normalized()));
        var camera = g.World.Camera = data.V("camera");
        var up = data.V("up");
        var s = new Sparks(g);
        var i = 0;
        foreach (var row in data.Items("rows"))
        {
            var p = camera + new DVec3(1 + i * 0.01, 2, -5);
            if (i == 20) s.Burst(p);
            if (i == 22) s.Burst(p + DVec3.One * 0.2);
            if (i is 24 or 26) s.Burst(p - DVec3.One * 0.2);
            if (i == 55) s.Broke();
            if (i == 40) s.K = 0.55;
            if (i is > 45 and < 70) s.Glow(0, p, new DVec3(1, 0.15, 0), 0.5 + i * 0.001, 0.4);
            if (i == 60) s.Glow(2, camera + DVec3.One, new DVec3(0.32, 0.86, 1), 1.6, 0.05);
            if (i == 70) s.Clear();
            s.Late(row.D("dt"), up, 1.62, row.GetProperty("on").GetBoolean(), new DVec3(0.16, -0.24, -0.5), p, Math.Min(1, i / 40.0));
            Assert.True(row.GetProperty("visible").GetBoolean() == s.Visible, $"visible in frame {i}");
            if (s.Visible)
            {
                Compare(row, s, $"frame {i}");
                Golden.Near(row.V("tint"), s.Tint);
                Golden.Near(row.D("uT"), s.Time);
                Golden.Near(row.D("uPix"), s.Pixel, 1e-12, 1e-3);
                Golden.Near(row.D("uSpark"), s.SparkLight);
                for (var b = 0; b < 3; b++) Golden.Near(row.GetProperty("uO")[b].V(), s.BurstAt[b], what: $"burst {b}");
                Glows(row, s, $"frame {i}");
            }
            i++;
        }
    }

    private static void Compare(JsonElement row, Sparks s, string what)
    {
        Golden.Near(row.V("uA"), s.From, 1e-9, what: $"uA {what}");
        Golden.Near(row.V("uE"), s.To, 1e-9, 10, what: $"uE {what}");
        var beam = row.GetProperty("uBeam");
        Golden.Near(beam[0].D(), s.BeamLight, 1e-9, what: $"beam {what}");
        Golden.Near(beam[1].D(), s.BeamClock, 1e-9, what: $"clock {what}");
        Golden.Near(beam[2].D(), s.Charge, 1e-9, what: $"charge {what}");
        Assert.Equal(beam[3].D() > 0, s.Jammed);
        for (var b = 0; b < 3; b++) Golden.Near(row.GetProperty("uT0")[b].D(), s.Born(b), 1e-9, what: $"born {b} {what}");
    }

    private static void Glows(JsonElement row, Sparks s, string what)
    {
        for (var i = 0; i < 3; i++)
        {
            var colour = row.GetProperty("uC")[i];
            Golden.Near(colour[3].D(), s.GlowLight[i], 1e-9, what: $"glow {i} {what}");
            Golden.Near(colour.V(), s.GlowColour[i], 1e-9, what: $"glow {i} {what}");
            Golden.Near(row.GetProperty("uP")[i].V(), s.GlowAt[i], 1e-8, 10, what: $"glow {i} {what}");
            Golden.Near(row.GetProperty("uS")[i].D(), s.GlowSize[i], 1e-9, what: $"glow {i} {what}");
        }
    }

    [Fact]
    public void Tracks_MatchWeb()
    {
        static double Wave(DVec3 d)
        {
            var n = d.Normalized();
            return 3 * Math.Sin(n.X * 4e5) + 2 * Math.Cos(n.Y * 3e5 + n.Z * 1e5);
        }
        var data = Data.GetProperty("tracks");
        var g = OnMoon(new Ground(Wave, p => p.Normalized().AddScaled(new DVec3(0.1, 0.2, 0.05), Wave(p) * 0.1).Normalized()));
        var tracks = new Tracks(g);
        DVec3 p = data.V("start"), dir = data.V("dir");
        double way = 0;
        var rows = data.Items("rows").ToArray();

        void Roll(int count)
        {
            for (var i = 0; i < count; i++)
            {
                way += 0.16;
                p = p.AddScaled(dir, 0.16);
                tracks.Add(p, dir, way, 0.9);
            }
        }
        void Snap(int k)
        {
            var row = rows[k];
            var what = row.S("what");
            g.World.Camera = p + DVec3.One * 20;
            tracks.Late();
            Assert.Equal(row.D("n"), tracks.Count);
            Assert.Equal(row.GetProperty("visible").GetBoolean(), tracks.Visible);
            Golden.Near(row.V("at"), tracks.Anchor, 1e-12, what: what);
            var buffers = row.GetProperty("buffers");
            var data = tracks.Rows.Data;
            // The heights are sines of a million: their last bits differ.
            Compare(buffers.GetProperty("iP"), Columns(data, 11, 0, 3), 1e-6, $"{what} iP");
            Compare(buffers.GetProperty("iD"), Columns(data, 11, 3, 3), 1e-6, $"{what} iD");
            Compare(buffers.GetProperty("iN"), Columns(data, 11, 6, 3), 1e-6, $"{what} iN");
            Compare(buffers.GetProperty("iS"), Columns(data, 11, 9, 2), 1e-6, $"{what} iS");
        }

        Roll(5);
        Snap(0);
        Roll(400);
        Snap(1);
        p = p.AddScaled(dir, 400);
        Roll(3);
        Snap(2);
        g.SurfaceReady = false;
        Snap(3);
    }

    /// <summary>A prospector sleeps, drives, strikes, listens under the beam and dies: 400 frames.</summary>
    [Fact]
    public void MachineSparks_MatchWeb()
    {
        var data = Data.GetProperty("machine");
        var g = OnMoon(new Ground(_ => 0, p => p.Normalized()));
        g.SetMode("eva");
        g.World.Camera = data.V("camera");
        g.View.Pos = data.V("camera");
        var fx = new MachineSparks(g);
        var x = new Prospector(new MachineOrder("m", "moon", 3)) { Placed = true, Nrm = data.V("nrm"), Fwd = data.V("fwd") };
        var list = new[] { x };
        var i = 0;
        foreach (var row in data.Items("rows"))
        {
            x.Phase = row.S("phase") switch
            {
                "schlaf" => MachinePhase.Sleep, "fahrt" => MachinePhase.Drive, "anker" => MachinePhase.Anchor, "schlag" => MachinePhase.Hammer, "horcht" => MachinePhase.Listen, _ => MachinePhase.Off,
            };
            (x.T, x.Pos, x.HornYaw, x.Lit, x.Fill) = (row.D("t"), row.V("pos"), row.D("yaw"), row.GetProperty("lit").GetBoolean(), row.D("fill"));
            (x.WayLeft, x.WayRight) = (row.GetProperty("way")[0].D(), row.GetProperty("way")[1].D());
            (x.Hits, x.Mute, x.Open) = ((int)row.D("hits"), row.GetProperty("mute").GetBoolean(), x.Phase == MachinePhase.Listen);
            x.Off = row.D("dead") >= 0;
            if (x.Off) x.Dead = row.D("dead");
            x.Pose();
            if (i == 163) g.Events.Emit("scan:jam");
            g.View.Quat = row.GetProperty("view").Q();
            bool seen = row.GetProperty("seen").GetBoolean(), on = seen && row.GetProperty("active").GetBoolean();
            fx.Step(row.D("dt"), list, seen ? x : null, data.V("up"), 1.62, true, on, on && row.GetProperty("current").GetBoolean());
            Assert.Equal(row.D("tracks"), fx.Tracks.Count);
            if (row.TryGetProperty("next", out var bursts))
            {
                var s = fx.Sparks;
                Assert.Equal(bursts.D(), s.Bursts);
                Assert.Equal(row.GetProperty("visible").GetBoolean(), s.Visible);
                Glows(row, s, $"frame {i}");
                if (s.Visible) Compare(row, s, $"frame {i}");
            }
            i++;
        }
        Golden.Near(data.V("anchor"), fx.Tracks.Anchor);
        (int From, int Size)[] columns = [(0, 3), (3, 3), (6, 3), (9, 2)];
        for (var k = 0; k < 4; k++) Compare(data.GetProperty("tracks")[k], Columns(fx.Tracks.Rows.Data, 11, columns[k].From, columns[k].Size), 1e-6, $"tracks {k}");
    }

    /// <summary>
    /// The beam goes on glowing after it was switched off, and glows red when it breaks down. Until then it leaves the mouth of
    /// the scanner, as in the browser version, and not a place beside the camera.
    /// </summary>
    [Fact]
    public void Beam_StaysAtTheScannerWhileItFades()
    {
        var g = OnMoon(new Ground(_ => 0, p => p.Normalized()));
        g.SetMode("eva");
        g.World.Camera = g.View.Pos = new DVec3(g.World.Ref.R + 1.7, 0, 0);
        var fx = new MachineSparks(g);
        for (var i = 0; i < 20; i++) fx.Step(0.02, [], null, DVec3.UnitX, 1.62, true, true, false);
        Assert.True(fx.AtScanner && fx.Sparks.BeamLight > 0);
        g.Events.Emit("scan:jam");
        for (var i = 0; i < 15; i++) fx.Step(0.02, [], null, DVec3.UnitX, 1.62, true, false, false);
        Assert.True(fx.Sparks.Jammed && fx.Sparks.BeamLight > 0);
        Assert.True(fx.AtScanner);
        fx.Step(0.02, [], null, DVec3.UnitX, 1.62, false, false, false);
        Assert.False(fx.AtScanner);
    }

    /// <summary>What the picture copies are the changed rows. A new beginning at row 0 has to be among them.</summary>
    [Fact]
    public void Tracks_NewBeginningIsMarkedAsChanged()
    {
        var g = OnMoon(new Ground(_ => 0, p => p.Normalized()));
        var tracks = new Tracks(g);
        var p = new DVec3(g.World.Ref.R, 0, 0);
        for (var i = 0; i < 100; i++) tracks.Add(p, DVec3.UnitZ, i, 1);
        tracks.Rows.Uploaded();
        // Two machines in one frame: the first still belongs to the old place, the second is more than 300 m away from it.
        tracks.Add(p, DVec3.UnitZ, 100, 1);
        for (var i = 0; i < 2; i++) tracks.Add(p + new DVec3(0, 0, 400), DVec3.UnitZ, i, 1);
        var ring = tracks.Rows;
        var changed = Enumerable.Range(0, ring.Changed).Select(k => (ring.ChangedFrom + k) % ring.Capacity).ToHashSet();
        Assert.Equal(2, tracks.Count);
        for (var i = 0; i < tracks.Count; i++) Assert.Contains(i, changed);
    }

    /// <summary>Lamp, beam, glow and ring of dust in every frame, tracks of a machine that drives.</summary>
    [Fact]
    public void MachineSparks_AllocateNothing()
    {
        var g = OnMoon(new Ground(_ => 0, p => p.Normalized()));
        g.SetMode("eva");
        var up = MathX.LatLonToDir(12, 34);
        g.World.Camera = g.View.Pos = up * (g.World.Ref.R + 1.7);
        var x = new Prospector(new MachineOrder("m", "moon", 3)) { Placed = true, Nrm = up, Fwd = new DVec3(up.Z, 0, -up.X).Normalized(), Phase = MachinePhase.Drive, T = 1 };
        x.Pos = up * g.World.Ref.R;
        x.Pose();
        var fx = new MachineSparks(g);
        var list = new[] { x };
        var least = long.MaxValue;
        for (var i = 0; i < 300; i++)
        {
            x.WayLeft += 0.1;
            x.WayRight += 0.1;
            if (i % 50 == 0) x.Hits++;
            var before = GC.GetAllocatedBytesForCurrentThread();
            fx.Step(0.02, list, x, up, 1.62, true, true, true);
            if (i > 100) least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.True(fx.Tracks.Count > 100 && fx.Sparks.Visible);
        Assert.Equal(0, least);
    }

    [Fact]
    public void IceMeshes_MatchWeb()
    {
        var meshes = Data.GetProperty("ice").GetProperty("meshes");
        Compare(meshes.GetProperty("body"), IceMeshes.Ball(IceMeshes.PieceDetail), 1e-7, "piece");
        Compare(meshes.GetProperty("bits"), IceMeshes.Ball(IceMeshes.SplinterDetail), 1e-7, "splinter");
        Compare(meshes.GetProperty("ray"), IceMeshes.Ray(), 1e-7, "ray");
    }

    /// <summary>Bursting pieces: splinters, mist, sparkle, beam and the rows of all instances.</summary>
    [Fact]
    public void IceDebris_MatchesWeb()
    {
        var data = Data.GetProperty("ice");
        var g = new GameCore(new MemoryStorage(), 12345);
        g.Ship.Pos = data.V("ship");
        g.Ship.Quat = data.GetProperty("quat").Q();
        g.Light.SunDir = new DVec3(0.3, 0.6, 0.5).Normalized();
        var pieces = Enumerable.Range(0, 10).Select(i => new IceChunk
        {
            Live = i != 2, Big = i % 3 == 0, Offset = new DVec3(20 - i * 5, i * 3 - 8, -150 + i * 20), Vel = new DVec3(-1, 0.5, 30), R = 1.5 + i * 0.3,
            Quat = new DQuat(i, 1, 2, 3).Normalized(), Seed = i * 7.3, Crack = i * 0.1, Glow = i == 4 ? 1 : 0,
        }).ToArray();
        var ice = new IceDebris(g);
        float[] bodies = new float[IceMeshes.PieceCount * IceMeshes.RowSize], bits = new float[IceDebris.ShardCount * IceMeshes.RowSize];
        var frame = 0;
        foreach (var row in data.Items("rows"))
        {
            var dt = row.D("dt");
            if (frame == 10)
            {
                ice.Burst(pieces[3], false);
                pieces[3].Live = false;
            }
            if (frame == 30)
            {
                ice.Burst(pieces[7], true);
                pieces[7].Live = false;
            }
            if (frame == 45) ice.Burst(pieces[5], true);
            foreach (var c in pieces) c.Offset = c.Offset.AddScaled(c.Vel, dt);
            ice.Update(dt, pieces);
            ice.Late(frame < 40 ? pieces[4] : null, dt);
            int living = IceMeshes.WritePieces(pieces, bodies), flying = IceMeshes.WriteShards(ice.Shards, bits);
            if (row.TryGetProperty("t", out var t))
            {
                var what = $"frame {frame}";
                Golden.Near(t.D(), ice.Time, what: what);
                Assert.Equal(row.GetProperty("busy").GetBoolean(), ice.Busy);
                Assert.Equal(row.GetProperty("ray").GetBoolean(), ice.Ray > 0.02);
                if (ice.Ray > 0.02) Golden.Near(row.D("uK"), ice.RayLight, 1e-9, what: what);
                var ship = g.Ship.Pos - data.V("camera");
                if (ice.Ray > 0.02) Golden.Near(row.V("uA"), ice.RayFrom + ship, 1e-7, what: what);
                if (ice.Ray > 0.02) Golden.Near(row.V("uB"), ice.RayTo + ship, 1e-7, what: what);
                Assert.Equal(row.D("body"), living);
                Assert.Equal(row.D("bits"), flying);
                for (var k = 0; k < 3; k++)
                {
                    Compare(row.GetProperty("bodies")[k], Columns(bodies, IceMeshes.RowSize, k * 4, 4), 1e-6, $"{what} pieces {k}");
                    var expected = row.GetProperty("splinters")[k];
                    var actual = Columns(bits.AsSpan(0, flying * IceMeshes.RowSize), IceMeshes.RowSize, k * 4, 4);
                    Assert.Equal(expected.GetArrayLength(), actual.Length);
                    for (var n = 0; n < actual.Length; n++) Golden.Near(expected[n].D(), actual[n], 1e-5, what: $"{what} splinters {k} {n}");
                }
                var mist = row.GetProperty("mist");
                Compare(mist[0], ice.ParticleStart, 1e-6, $"{what} iP");
                Compare(mist[1], ice.ParticleMotion, 1e-6, $"{what} iV");
                Compare(mist[2], ice.ParticleLook, 1e-6, $"{what} iC");
            }
            frame++;
        }
    }

    /// <summary>State of the gust front over time, and the drops: what the pictures and Titan's sea read.</summary>
    [Fact]
    public void SquallState_MatchesWeb()
    {
        var data = Data.GetProperty("squall");
        var g = new GameCore(new MemoryStorage(), 1);
        g.Light.Up = data.V("up");
        g.Light.SunDir = data.V("sun");
        g.Light.AmbientSky = new DVec3(0.05, 0.04, 0.02);
        g.Light.Sun = new DVec3(0.02, 0.015, 0.006);
        DVec3 mid = data.V("mid"), wind = data.V("dir");
        var s = new Squall(g);
        var frame = 0;
        foreach (var row in data.Items("rows"))
        {
            var what = $"frame {frame}";
            if (frame == 30) s.Reset();
            g.World.Camera = row.V("camera");
            (s.Front, s.K, s.Wind, s.Rain, s.Spray) = (row.D("front"), row.D("k"), row.D("wind"), row.D("rain"), row.D("spray"));
            s.Update(mid, wind, data.D("sea"), row.D("dt"));
            Golden.Near(row.D("dark"), s.Dark, 1e-9, what: what + " dark");
            Assert.Equal(row.GetProperty("on").GetBoolean(), s.Enabled);
            Golden.Near(row.V("drift"), s.Drift, 1e-9, what: what + " drift");
            Golden.Near(row.V("vel"), s.DropSpeed, 1e-6, what: what + " speed");
            Golden.Near(row.V("w"), s.W, 1e-9, what: what + " along");
            Golden.Near(row.V("x"), s.X, 1e-9, what: what + " across");
            Near([s.Ahead, s.Height, s.Strength, s.Length], row.GetProperty("a"), what + " uSqA");
            Golden.Near(row.V("c"), s.Color, 1e-9, what: what + " colour");
            Near([s.T.Seconds, s.T.Across, s.T.Spray, s.T.Way], row.GetProperty("t"), what + " uSqT");
            Near([s.Sun.Along, s.Sun.Across], row.GetProperty("s"), what + " uSqS");
            frame++;
        }
        Assert.Equal(40, frame);
        Compare(data.GetProperty("drops"), SquallDrops.Numbers(), 1e-7, "drops");
    }

    private static void Near(double[] actual, System.Text.Json.JsonElement expected, string what)
    {
        Assert.Equal(expected.GetArrayLength(), actual.Length);
        for (var i = 0; i < actual.Length; i++) Golden.Near(expected[i].D(), actual[i], 1e-8, what: $"{what} {i}");
    }
}
