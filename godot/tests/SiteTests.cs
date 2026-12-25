using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Core.World.Sites;
using static Echolot.Tests.Golden;

namespace Echolot.Tests;

/// <summary>The Daedalus station against the browser version (goldens/site-daedalus.json.gz, tools/siteweb.mjs).</summary>
public class SiteTests
{
    private static readonly JsonElement Web = Load("site-daedalus");
    private static readonly HeightInit Moon = TerrainTests.Init("moon");
    private static readonly DaedalusPlan Plan = Build();

    private static byte[] Asset(string path) => File.ReadAllBytes(PathOf("game", "assets", path));

    private static DaedalusPlan Build()
    {
        using var model = new GlbFile(Asset("props/daedalus_station.glb"));
        return new DaedalusPlan(Places.Get("daedalus"), new HeightField(Moon), model);
    }

    /// <summary>The ground of the game without its picture.</summary>
    private sealed class Ground(TileTree tree) : ITerrain
    {
        public double HeightAt(in DVec3 dir) => tree.HeightAt(dir);
        public double Altitude(in DVec3 pos) => tree.Altitude(pos);
        public DVec3 NormalAt(in DVec3 pos, double eps = 1) => tree.NormalAt(pos, eps);
        public int Pending => 0;
        public int Drawn => 99;
        public bool NearReady => true;
        public double? SeaLevel => null;
    }

    [Fact]
    public void Anchors_WithinFiveCentimetres()
    {
        Assert.True(Plan.Origin.DistanceTo(Web.V("origin")) < 1e-3, $"origin {Plan.Origin}");
        Near(Web.Q("quat"), Plan.Quat, 1e-12, "quat");
        var anchors = Web.GetProperty("anchors").EnumerateObject().ToArray();
        Assert.Equal(Plan.Anchors.Count, anchors.Length);
        foreach (var a in anchors) Assert.True(Plan.ToWorld(Plan.Anchors[a.Name]).DistanceTo(a.Value.V()) < 1e-3, a.Name);
    }

    private static void SameMesh(JsonElement web, IReadOnlyList<float> positions, int triangles, string what, double tolerance = 2e-4, DVec3 offset = default)
    {
        Assert.Equal(web.GetProperty("points").GetInt32(), positions.Count / 3);
        Assert.Equal(web.GetProperty("triangles").GetInt32(), triangles);
        DVec3 sum = default, min = new(1e9, 1e9, 1e9), max = new(-1e9, -1e9, -1e9);
        for (var i = 0; i < positions.Count; i += 3)
        {
            var p = new DVec3(positions[i], positions[i + 1], positions[i + 2]) + offset;
            sum += p;
            min = min.Min(p);
            max = max.Max(p);
        }
        var n = positions.Count / 3.0;
        Assert.True((sum / n - web.V("sum") / n).Length < tolerance, $"{what}: mean {sum / n}, web {web.V("sum") / n}");
        Assert.True((min - web.V("min")).Length < tolerance * 5, $"{what}: min {min}, web {web.V("min")}");
        Assert.True((max - web.V("max")).Length < tolerance * 5, $"{what}: max {max}, web {web.V("max")}");
    }

    [Fact]
    public void Meshes_MatchWeb()
    {
        var meshes = Web.GetProperty("meshes");
        void Same(string name, MeshData mesh, DVec3 offset = default) => SameMesh(meshes.GetProperty(name), mesh.Positions, mesh.Indices.Count / 3, name, offset: offset);
        Same("kabel", Plan.Cables);
        Same("masten", Plan.Masts);
        Same("draht", Plan.Wires);
        Same("isolatoren", Plan.Insulators);
        Same("wall", Plan.Wall.Mesh);
        Same("fahrspur", Plan.Tracks[^1].Mesh);
        Same("cables", Plan.StationCables, Plan.Station);
    }

    [Fact]
    public void Dipoles_StandWhereTheyStoodInTheWeb()
    {
        var web = Web.GetProperty("meshes").GetProperty("dipolfeld").GetProperty("matrices").EnumerateArray().Select(e => e.GetDouble()).ToArray();
        Assert.Equal(web.Length, Plan.Dipoles.Count * 16);
        for (var i = 0; i < Plan.Dipoles.Count; i++)
        {
            var (pos, turn) = Plan.Dipoles[i];
            var m = web.AsSpan(i * 16, 16);
            Assert.True(pos.DistanceTo(new DVec3(m[12], m[13], m[14])) < 1e-4, $"dipole {i}");
            Assert.True(DVec3.UnitX.Rotate(turn).DistanceTo(new DVec3(m[0], m[1], m[2])) < 1e-4, $"turn of dipole {i}");
        }
    }

    [Fact]
    public void OldPrints_MatchWeb()
    {
        var web = Web.GetProperty("prints");
        double[] All(string name) => [.. web.GetProperty(name).EnumerateArray().Select(e => e.GetDouble())];
        double[] pos = All("iPos"), dir = All("iDir"), normal = All("iNrm"), par = All("iPar");
        Assert.Equal(par.Length / 4, Plan.OldPrints.Count);
        for (var i = 0; i < Plan.OldPrints.Count; i++)
        {
            var p = Plan.OldPrints[i];
            Assert.True(p.Pos.DistanceTo(new DVec3(pos[i * 3], pos[i * 3 + 1], pos[i * 3 + 2])) < 1e-4, $"print {i}");
            Assert.True(p.Dir.DistanceTo(new DVec3(dir[i * 3], dir[i * 3 + 1], dir[i * 3 + 2])) < 1e-4, $"direction {i}");
            Assert.True(p.Normal.DistanceTo(new DVec3(normal[i * 3], normal[i * 3 + 1], normal[i * 3 + 2])) < 1e-4, $"normal {i}");
            Assert.Equal(par[i * 4], p.Side);
            Near(par[i * 4 + 1], p.Strength, 1e-6);
            Near(par[i * 4 + 3], p.Random, 1e-6);
        }
    }

    [Fact]
    public void ObstaclesAndClearCircles_MatchWeb()
    {
        var web = Web.Items("colliders").ToArray();
        Assert.Equal(web.Length, Plan.Solids.Count);
        foreach (var (w, s) in web.Zip(Plan.Solids))
        {
            Assert.Equal(w.S("surface"), s.Surface.ToString().ToLowerInvariant());
            SameMesh(w, s.Mesh.Vertices.ToArray(), s.Mesh.Count, w.S("surface"));
        }
        var rocks = Web.Items("rocks").ToList();
        Assert.Equal(rocks.Count, Plan.Clear.Count);
        foreach (var c in Plan.Clear)
            Assert.True(rocks.RemoveAll(r => r.V("center").DistanceTo(c.Center) < 1e-3 && r.D("radius") == c.Radius) > 0, $"circle at {Plan.ToLocal(c.Center)}");
    }

    private static (GameCore G, Eva Eva) World(TileTree tree)
    {
        var g = new GameCore(new MemoryStorage(), 1);
        g.SetRef("moon");
        g.World.Update(0);
        g.Terrain = new Ground(tree);
        g.SurfaceId = "moon";
        g.SurfaceReady = true;
        g.Ship.Pos = Plan.Origin * -1.5;
        var eva = g.Add(new Eva(g));
        foreach (var s in Plan.Solids) eva.Colliders.Add(new Collider(s.Mesh, Plan.Origin, Plan.Quat, s.Surface));
        return (g, eva);
    }

    public static TheoryData<string> WalkNames => [.. Web.Items("walks").Select(w => w.S("name"))];

    [Theory]
    [MemberData(nameof(WalkNames))]
    public void WalkAgainstTheStation_MatchesWeb(string name)
    {
        using var tree = new TileTree(Moon, 1);
        const double dt = 1 / 60.0;
        var (g, eva) = World(tree);
        var walk = Web.Items("walks").First(w => w.S("name") == name);
        var at = walk.GetProperty("at");
        double x = at[0].D(), z = -at[1].D(), heading = walk.D("head") * MathX.Deg;
        var start = Plan.ToWorld(new DVec3(x, Plan.Ground(x, z), z));
        eva.SetPose(start, heading);
        g.SetMode("eva");
        eva.SetPose(start, heading);
        g.Input.Virtual["forward"] = 1;
        foreach (var key in walk.GetProperty("keys").EnumerateObject()) g.Input.Virtual[key.Name] = key.Value.D();
        var jump = walk.GetProperty("jump").GetBoolean();
        var samples = walk.Items("samples").ToArray();
        for (var i = 0; i < samples.Length * 15; i++)
        {
            if (i == 360) eva.Yaw = heading + 1.0;
            if (jump && i % 90 == 60) g.Input.Press("up");
            g.Step(dt);
            if (i % 15 != 14) continue;
            var here = Plan.ToLocal(eva.Pos);
            var web = samples[i / 15];
            var off = here.DistanceTo(web.V("pos"));
            Assert.True(off < 0.05, $"{name} after {(i + 1) * dt:0.00} s: {here}, web {web.V("pos")}");
            // Never through the ground or into the cabin
            Assert.True(eva.Pos.Length - Moon.R - tree.HeightAt(eva.Pos) > -0.02, $"{name}: below the ground after {i} frames");
        }
    }

    [Fact]
    public void WayToTheRack_ArrivesAsInTheWeb()
    {
        using var tree = new TileTree(Moon, 1);
        var (g, eva) = World(tree);
        var start = Plan.ToWorld(new DVec3(0, Plan.Ground(0, 88) + 1.2, 88));
        eva.SetPose(start, 10 * MathX.Deg);
        g.SetMode("eva");
        eva.SetPose(start, 10 * MathX.Deg);
        var walk = eva.GoTo(Plan.ToWorld(Plan.Anchors["rack"]), run: true);
        var frames = 0;
        for (; frames < 60 * 120 && !walk.IsDone; frames++) g.Step(1 / 60.0);
        var web = Web.GetProperty("goTo");
        Assert.True(walk.IsDone && walk.Value, "did not arrive");
        Assert.InRange(frames / 60.0, web.D("seconds") - 1, web.D("seconds") + 1);
        Assert.True(Plan.ToLocal(eva.Pos).DistanceTo(web.V("pos")) < 0.1, $"{Plan.ToLocal(eva.Pos)}, web {web.V("pos")}");
    }
}
