using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Xunit.Abstractions;

namespace Echolot.Tests;

/// <summary>Camera, lamps and legs of the ship against goldens/shipview.json.gz (tools/shipweb.mjs).</summary>
public sealed class ShipViewTests(ITestOutputHelper output)
{
    private static readonly Lazy<JsonElement> Web = new(() => Golden.Load("shipview"));

    private static DVec3 V(JsonElement e) => new(e[0].GetDouble(), e[1].GetDouble(), e[2].GetDouble());
    private static DQuat Q(JsonElement e) => new(e[0].GetDouble(), e[1].GetDouble(), e[2].GetDouble(), e[3].GetDouble());
    private static double D(JsonElement e, string name) => e.GetProperty(name).GetDouble();

    /// <summary>Angle between two orientations; small ones are exact, unlike with the arc cosine.</summary>
    private static double Turn(in DQuat a, in DQuat b)
    {
        var d = a.Inverse() * b;
        return 2 * Math.Asin(Math.Min(1, MathX.Hypot(d.X, d.Y, d.Z)));
    }

    private static GameCore NewGame() => new(new MemoryStorage(), 1) { Warn = (text, e) => throw new InvalidOperationException(text, e) };

    /// <summary>Ground below the feet as the recording found it: every query returns the value of the nearest foot.</summary>
    private sealed class RecordedGround(DVec3[] feet, double[] gaps, DVec3[] normals) : ITerrain
    {
        private int Nearest(in DVec3 p)
        {
            var best = 0;
            for (var i = 1; i < 4; i++) if (feet[i].DistanceToSq(p) < feet[best].DistanceToSq(p)) best = i;
            return best;
        }
        public double HeightAt(in DVec3 dir) => 0;
        public double Altitude(in DVec3 pos) => gaps[Nearest(pos)];
        public DVec3 NormalAt(in DVec3 pos, double eps = 1) => normals[Nearest(pos)];
        public int Pending => 0;
        public int Drawn => 1;
        public bool NearReady => true;
        public double? SeaLevel => null;
    }

    [Fact]
    public void ChaseCam_MatchesWeb()
    {
        var g = NewGame();
        var flight = new Flight(g);
        var camera = new ChaseCam(g);
        var s = g.Ship;
        double worstPos = 0, worstTurn = 0;
        var frames = 0;
        g.SetMode("flight");
        foreach (var f in Web.Value.GetProperty("chase").EnumerateArray())
        {
            g.Step(0);   // counts the frame
            s.Pos = V(f.GetProperty("pos"));
            s.Quat = Q(f.GetProperty("quat"));
            s.Rate = V(f.GetProperty("rate"));
            s.ThrMain = D(f, "thrMain");
            s.Alt = D(f, "alt");
            s.Landed = f.GetProperty("landed").GetBoolean();
            Private(flight, nameof(Flight.Accel), V(f.GetProperty("accel")));
            Private(flight, nameof(Flight.ShakeOff), V(f.GetProperty("shakeOff")));
            var chase = f.GetProperty("chase");
            (flight.Chase.Yaw, flight.Chase.Pitch, flight.Chase.Dist) = (D(chase, "yaw"), D(chase, "pitch"), D(chase, "dist"));
            camera.Update(1 / 30.0, flight, D(f, "sink"));
            var view = f.GetProperty("view");
            frames++;
            worstPos = Math.Max(worstPos, g.View.Pos.DistanceTo(V(view.GetProperty("pos"))));
            worstTurn = Math.Max(worstTurn, Turn(g.View.Quat, Q(view.GetProperty("quat"))));
            Assert.Equal(D(view, "fov"), g.View.Fov, 9);
            Assert.Equal(D(view, "near"), g.View.Near);
        }
        Assert.Equal(120, frames);
        output.WriteLine($"position {worstPos:E1} m, direction {worstTurn:E1} rad");
        Assert.True(worstPos < 1e-6, $"{worstPos} m");
        Assert.True(worstTurn < 1e-9, $"{worstTurn} rad");
    }

    private static void Private(Flight flight, string name, DVec3 value) => typeof(Flight).GetProperty(name)!.SetValue(flight, value);

    [Fact]
    public void Suspension_MatchesWeb()
    {
        var web = Web.Value.GetProperty("suspension");
        var g = NewGame();
        g.SetRef(web.GetProperty("body").GetString()!);
        g.SetMode("flight");
        var s = g.Ship;
        (s.Pos, s.Quat, s.Landed, s.Gear) = (V(web.GetProperty("pos")), Q(web.GetProperty("quat")), true, 1);
        var feet = s.Feet.Select(f => f.Rotate(s.Quat) + s.Pos).ToArray();
        g.Terrain = new RecordedGround(feet, [.. web.GetProperty("gaps").EnumerateArray().Select(e => e.GetDouble())], [.. web.GetProperty("normals").EnumerateArray().Select(V)]);
        g.SurfaceId = g.World.Ref.Id;
        var stance = new Suspension(g);
        stance.Hit(D(web, "touchdown"));
        double worst = 0, tilt = 0;
        foreach (var f in web.GetProperty("frames").EnumerateArray())
        {
            stance.Update(1 / 30.0, 1);
            worst = Math.Max(worst, Math.Abs(stance.Sink - D(f, "sink")));
            for (var i = 0; i < 4; i++)
            {
                worst = Math.Max(worst, Math.Abs(stance.Press[i] - f.GetProperty("comp")[i].GetDouble()));
                tilt = Math.Max(tilt, Turn(stance.Tilt[i], Q(f.GetProperty("tilt")[i])));
            }
        }
        output.WriteLine($"legs {worst:E1} m, plates {tilt:E1} rad");
        Assert.True(worst < 1e-6, $"{worst} m");
        Assert.True(tilt < 1e-6, $"{tilt} rad");
    }

    [Fact]
    public void Lamps_MatchWeb()
    {
        foreach (var web in Web.Value.GetProperty("lamps").EnumerateArray())
        {
            var name = web.GetProperty("name").GetString()!;
            var state = web.GetProperty("state");
            var g = NewGame();
            g.SetRef(state.GetProperty("body").GetString()!);
            g.SetMode(state.GetProperty("mode").GetString()!);
            var from = state.GetProperty("ship");
            var s = g.Ship;
            (s.Pos, s.Quat, s.Alt, s.RadarAlt) = (V(from.GetProperty("pos")), Q(from.GetProperty("quat")), D(from, "alt"), D(from, "radarAlt"));
            (s.Lights, s.Landed) = (from.GetProperty("lights").GetBoolean(), from.GetProperty("landed").GetBoolean());
            var uniforms = state.GetProperty("uniforms");
            g.Light.Sun = V(uniforms.GetProperty("uSunColor"));
            g.Light.SunRaw = V(uniforms.GetProperty("uSunRaw"));
            g.Pipeline.RefLum = D(state.GetProperty("pipeline"), "refLum");
            g.World.Camera = V(state.GetProperty("camera").GetProperty("pos"));
            var ship = s.Pos.AddScaled(DVec3.UnitY.Rotate(s.Quat), -D(web, "sink"));
            var lamps = new ShipLamps(g);
            var helmet = g.Mode == "eva" && state.GetProperty("eva").GetProperty("lamp").GetBoolean();
            var inside = g.Mode is "flight" && web.GetProperty("inside").GetBoolean();
            for (var i = 0; i < 240; i++)
            {
                // On foot eva writes first; with the helmet lamp on it leaves two lamps at the head.
                foreach (var lamp in g.Lamps) lamp.Intensity = g.Mode == "eva" ? helmet ? 1 : 0 : lamp.Intensity;
                lamps.Update(1 / 30.0, ship, D(web, "power"), inside);
            }
            Assert.Equal(D(web, "mast"), lamps.Mast, 3);
            Assert.Equal(D(web, "flood"), lamps.Flood, 6);
            var recorded = state.GetProperty("lamps");
            for (var i = 0; i < 2; i++)
            {
                var want = recorded[i];
                var mine = g.Lamps[i];
                var far = helmet && (ship - g.World.Camera).Length > 90;
                if (far || (helmet && i == 0)) continue;   // helmet lamps are eva's, tested there
                var intensity = D(want, "intensity");
                Assert.True(Math.Abs(mine.Intensity - intensity) <= 1e-3 * Math.Max(1, intensity), $"{name}, lamp {i}: {mine.Intensity} instead of {intensity}");
                if (intensity == 0) continue;
                Assert.Equal(D(want, "angle"), mine.Angle);
                Assert.Equal(D(want, "penumbra"), mine.Penumbra);
                Assert.True(mine.Position.DistanceTo(V(want.GetProperty("position"))) < 2e-3, $"{name}, lamp {i} is {mine.Position.DistanceTo(V(want.GetProperty("position")))} m away");
                Assert.True(mine.Target.DistanceTo(V(want.GetProperty("target"))) < 2e-2, $"{name}, lamp {i} looks elsewhere");
            }
            output.WriteLine($"{name}: ok");
        }
    }

    [Fact]
    public void ShipParts_AllocateNothing()
    {
        var g = NewGame();
        g.SetMode("flight");
        var flight = new Flight(g);
        var (camera, stance, lamps) = (new ChaseCam(g), new Suspension(g), new ShipLamps(g));
        var telemetry = new ShipTelemetry(g, new ShipSystems(g));
        void Frame()
        {
            camera.Update(1 / 60.0, flight, 0);
            stance.Update(1 / 60.0, 1);
            lamps.Update(1 / 60.0, g.Ship.Pos, 1, false);
            telemetry.Update(1 / 60.0, 1);
            SurroundingLight.Irradiance(g.Light, DVec3.UnitY);
        }
        for (var i = 0; i < 200; i++) Frame();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 600; i++) Frame();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
