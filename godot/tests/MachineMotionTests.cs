using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Tests;

/// <summary>How a prospector moves its parts, against goldens/machinefx.json.gz (tools/goldens/machinefx.ts).</summary>
public sealed class MachineMotionTests
{
    private static readonly Lazy<JsonElement> Web = new(() => Golden.Load("machinefx"));

    /// <summary>The bumps of the recording.</summary>
    private sealed class Bumps : ITerrain
    {
        public double HeightAt(in DVec3 p) => 0.05 * Math.Sin(p.X / p.Length * 2.2e6) + 0.04 * Math.Cos(p.Z / p.Length * 2.9e6);
        public double Altitude(in DVec3 pos) => 0;
        public DVec3 NormalAt(in DVec3 pos, double eps = 1) => pos.Normalized();
        public int Pending => 0;
        public int Drawn => 1;
        public bool NearReady => true;
        public double? SeaLevel => null;
    }

    [Theory]
    [InlineData("moving")]
    [InlineData("found")]
    public void MachineMotion_MatchesWeb(string run)
    {
        var data = Web.Value.GetProperty(run);
        var g = new GameCore(new MemoryStorage(), 1);
        g.SetRef("moon");
        g.SetMode("eva");
        g.Terrain = new Bumps();
        g.SurfaceId = "moon";
        g.View.Pos = g.World.Camera = data.V("view");
        var fx = new MachineSparks(g);
        var x = new Prospector(new MachineOrder("m", "moon", 3, true)) { Placed = true, Nrm = data.V("nrm"), Fwd = data.V("fwd") };
        var blows = MachineRules.Blows;
        var list = new[] { x };
        var calls = new List<(int Frame, string Kind, int N)>();
        int i = 0, compared = 0;
        foreach (var row in data.Items("rows"))
        {
            var before = x.Phase;
            x.Phase = row.S("phase") switch
            {
                "schlaf" => MachinePhase.Sleep, "fahrt" => MachinePhase.Drive, "anker" => MachinePhase.Anchor, "schlag" => MachinePhase.Hammer, "horcht" => MachinePhase.Listen, _ => MachinePhase.Off,
            };
            if (x.Phase != before) x.Blow = 0;
            (x.T, x.Pos, x.HornYaw, x.Lit, x.Fill) = (row.D("t"), row.V("pos"), row.D("yaw"), row.GetProperty("lit").GetBoolean(), row.D("fill"));
            (x.WayLeft, x.WayRight, x.V, x.Turn) = (row.GetProperty("way")[0].D(), row.GetProperty("way")[1].D(), row.D("v"), row.D("turn"));
            (x.Hits, x.Awake, x.Open) = ((int)row.D("hits"), row.GetProperty("awake").GetBoolean(), x.Phase == MachinePhase.Listen);
            x.Off = row.D("dead") >= 0;
            if (x.Off) x.Dead = row.D("dead");
            Assert.Equal(row.D("listen"), x.ListenTime);
            while (x.Phase == MachinePhase.Hammer && x.Blow < blows.Length && x.T >= blows[x.Blow])
            {
                fx.Blow(x, ++x.Blow);
                calls.Add((i, "blow", x.Blow));
                if (x.Blow == blows.Length) calls.Add((i, "ring", 0));
            }
            x.Pose();
            var fourth = fx.Dust.Blows[4];
            fx.Step(row.D("dt"), list, x, DVec3.UnitY, 1.62, false, false, false);
            if (fx.Dust.Blows[4] > fourth) calls.Add((i, "blow", 4));
            if (row.TryGetProperty("body", out var body))
            {
                compared++;
                Same(row, body, fx.Motion(x)!, $"{run}, frame {i}");
            }
            i++;
        }
        Assert.True(compared >= 5);
        Assert.Equal(data.Items("calls").Select(c => ((int)c[0].D(), c[1].GetString()!, (int)c[2].D())), calls);
        if (data.Items("calls").LastOrDefault() is { ValueKind: JsonValueKind.Array } last)
            Golden.Near(new DVec3(last[3].D(), last[4].D(), last[5].D()), fx.Dust.At, 1e-12, 1, "place of the dust");
    }

    [Fact]
    public void Cable_LiesAsInTheWeb()
    {
        foreach (var cable in Web.Value.Items("cables"))
        {
            var ground = new Bumps();
            var from = cable.V("pos");
            var way = CableLay.Way(from, cable.Q("quat"), cable.V("post"), ground, Bodies.Get("moon").R);
            var web = cable.Items("way").ToArray();
            Assert.Equal(web.Length, way.Length);
            for (var i = 0; i < way.Length; i++) Golden.Near(web[i].V(), way[i], 2e-8, 1, $"point {i}");

            var (points, normals, indices) = CableLay.Tube(way);
            Assert.Equal((way.Length - 1) * CableLay.Sides * 6, indices.Length);
            DVec3 At(float[] list, int i) => new(list[i * 3], list[i * 3 + 1], list[i * 3 + 2]);
            for (var i = 0; i < points.Length / 3; i++) Assert.Equal(CableLay.Radius, At(points, i).DistanceTo(way[i / CableLay.Sides]), 5);
            // Every face looks outwards: Godot's front faces run clockwise.
            for (var i = 0; i < indices.Length; i += 3)
            {
                var (a, b, c) = (At(points, indices[i]), At(points, indices[i + 1]), At(points, indices[i + 2]));
                Assert.True((b - a).Cross(c - a).Dot(At(normals, indices[i])) < 0, $"face {i / 3}");
            }
        }
    }

    /// <summary>Position and turn of a node as the browser version set them, against the model at rest moved by ours.</summary>
    private static void Same(JsonElement row, JsonElement body, MachineMotion m, string where)
    {
        const double close = 1e-7; // the model at rest has single precision
        static DQuat Turn(JsonElement e) => new(e[3].D(), e[4].D(), e[5].D(), e[6].D());
        static DQuat About(in DVec3 axis, double angle) => DQuat.FromAxisAngle(axis, angle);
        Golden.Near(body[1].D(), m.Rise, close, 1, where + " rise");
        Golden.Near(Turn(body), About(DVec3.UnitX, m.Pitch) * About(DVec3.UnitZ, m.Roll), close, where + " hull");
        Golden.Near(row.GetProperty("hammer")[1].D(), 0.33 + m.HammerY, close, 1, where + " hammer");
        Golden.Near(Turn(row.GetProperty("horn")), About(DVec3.UnitY, m.HornYaw) * About(DVec3.UnitX, m.HornPitch), close, where + " horn");
        Golden.Near(row.D("foot"), m.Foot, close, 1, where + " foot");
        foreach (var foot in row.Items("feet")) Golden.Near(foot[1].D(), 0.16 + m.FeetY, close, 1, where + " feet");
        for (var i = 0; i < 6; i++)
        {
            var (wheel, leaf) = (row.GetProperty("wheels")[i], row.GetProperty("leaves")[i]);
            Golden.Near(wheel[1].D(), 0.2 + m.WheelY[i], close, 1, $"{where} wheel {i}");
            Golden.Near(Turn(wheel), About(DVec3.UnitX, m.WheelTurn[i]), close, $"{where} turn of wheel {i}");
            Golden.Near(Turn(leaf), About(DVec3.UnitX, m.LeafTurn[i]), close, $"{where} leaf {i}");
        }
    }
}
