using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Core.World.Sites;
using static Echolot.Tests.Golden;
using MeshData = Echolot.Core.World.Sites.MeshData;

namespace Echolot.Tests;

/// <summary>What the tests of the two rock sites share: the plans, and comparing meshes with the browser version.</summary>
public static class RockSites
{
    public static readonly JsonElement Web = Load("rocksites");
    public static readonly HeightInit Mars = TerrainTests.Init("mars"), Titan = TerrainTests.Init("titan");
    public static readonly CandorPlan Candor = BuildCandor();
    public static readonly LigeiaPlan Ligeia = BuildLigeia();

    private static byte[] Asset(string path) => File.ReadAllBytes(PathOf("game", "assets", path));

    private static CandorPlan BuildCandor()
    {
        using GlbFile model = new(Asset("props/mars_overhang.glb")), rocks = new(Asset("props/rocks_mars.glb"));
        return new CandorPlan(Places.Get("candor"), new HeightField(Mars), model, rocks, Asset("sites/candor_occ.bin"));
    }

    private static LigeiaPlan BuildLigeia()
    {
        using var pebbles = new GlbFile(Asset("props/titan_cobbles.glb"));
        return new LigeiaPlan(Places.Get("ligeia"), new HeightField(Titan), pebbles);
    }

    /// <summary>The ground of the game without its picture.</summary>
    private sealed class Ground(TileTree tree, double? sea) : ITerrain
    {
        public double HeightAt(in DVec3 dir) => tree.HeightAt(dir);
        public double Altitude(in DVec3 pos) => tree.Altitude(pos);
        public DVec3 NormalAt(in DVec3 pos, double eps = 1) => tree.NormalAt(pos, eps);
        public int Pending => 0;
        public int Drawn => 99;
        public bool NearReady => true;
        public double? SeaLevel => sea;
    }

    public static (GameCore G, Eva Eva) World(SitePlan plan, TileTree tree)
    {
        var g = new GameCore(new MemoryStorage(), 1);
        var body = plan.Place.Body;
        g.SetRef(body);
        g.World.Update(0);
        g.Terrain = new Ground(tree, null);
        g.SurfaceId = body;
        g.SurfaceReady = true;
        g.Ship.Pos = plan.Origin * -1.5;
        var eva = g.Add(new Eva(g));
        foreach (var s in plan.Solids) eva.Colliders.Add(new Collider(s.Mesh, plan.Origin, plan.Quat, s.Surface));
        return (g, eva);
    }

    /// <summary>Camera and suit at a point in local axes, the lamp shines from there in a direction.</summary>
    public static void Stand(GameCore g, Eva eva, SitePlan plan, in DVec3 eye, in DVec3 look, bool lamp)
    {
        g.View.Pos = plan.ToWorld(eye);
        g.World.Camera = g.View.Pos;
        eva.Active = true;
        eva.Pos = plan.ToWorld(eye - DVec3.UnitY * 1.7);
        g.Lamps[0].Position = default;
        g.Lamps[0].Target = look.Rotate(plan.Quat);
        g.Lamps[0].Intensity = lamp ? 1 : 0;
    }

    private static int IndexSum(IEnumerable<int> indices)
    {
        long sum = 0;
        foreach (var i in indices) sum = (sum * 31 + i) % 1000003;
        return (int)sum;
    }

    /// <summary>Points, triangles, box, and per attribute the mean and some points in full.</summary>
    public static void Same(JsonElement web, IReadOnlyList<float> positions, IEnumerable<int> indices, string what, double tolerance = 2e-4)
    {
        Assert.Equal(web.GetProperty("points").GetInt32(), positions.Count / 3);
        Assert.Equal(web.GetProperty("triangles").GetInt32(), indices.Count() / 3);
        // 0: a mesh without shared points, which has no index in the web.
        var sum = web.GetProperty("indexSum").GetInt32();
        if (sum != 0) Assert.Equal(sum, IndexSum(indices));
        DVec3 min = new(1e9, 1e9, 1e9), max = new(-1e9, -1e9, -1e9);
        for (var i = 0; i < positions.Count; i += 3)
        {
            var p = new DVec3(positions[i], positions[i + 1], positions[i + 2]);
            min = min.Min(p);
            max = max.Max(p);
        }
        Near(web.V("min"), min, tolerance, 1, what + " min");
        Near(web.V("max"), max, tolerance, 1, what + " max");
        SameValues(web, "position", positions, 3, 0, what, tolerance);
    }

    /// <summary>One attribute of the web against numbers that lie at an offset in rows of ours.</summary>
    public static void SameValues(JsonElement web, string attribute, IReadOnlyList<float> ours, int row, int offset, string what, double tolerance = 2e-4)
    {
        var sums = web.GetProperty("sums").GetProperty(attribute).EnumerateArray().Select(e => e.GetDouble()).ToArray();
        var count = ours.Count / row;
        for (var k = 0; k < sums.Length; k++)
        {
            double sum = 0;
            for (var i = 0; i < count; i++) sum += ours[i * row + offset + k];
            Near(sums[k] / count, sum / count, tolerance, 1, $"{what} {attribute}.{k} mean");
        }
        if (!web.TryGetProperty("samples", out var samples)) return;
        var at = web.Items("at").Select(e => e.GetInt32()).ToArray();
        var rows = samples.Items(attribute).ToArray();
        for (var i = 0; i < rows.Length; i++)
            for (var k = 0; k < sums.Length; k++) Near(rows[i][k].D(), ours[at[i] * row + offset + k], tolerance, 1, $"{what} {attribute}.{k} of {at[i]}");
    }

    public static void SameRock(JsonElement web, RockMesh rock, string what)
    {
        var mesh = rock.Mesh;
        Same(web, mesh.Positions, mesh.Indices, what);
        SameValues(web, "normal", mesh.Normals, 3, 0, what, 1e-3);
        SameValues(web, "uv", mesh.Uvs, 2, 0, what, 1e-5);
        SameValues(web, "aG", rock.Ground, 4, 0, what);
        if (web.GetProperty("samples").TryGetProperty("color", out _)) SameValues(web, "color", mesh.Colors, 4, 0, what, 1e-5);
    }

    public static void SameNumbers(JsonElement web, SiteRockLook look, string body)
    {
        foreach (var u in look.Uniforms(Looks.Get(Bodies.Get(body).Style)))
        {
            var expected = web.GetProperty("numbers").Items(u.Name).Select(e => e.GetDouble()).ToArray();
            Assert.Equal(expected.Length, u.Value.Length);
            for (var i = 0; i < expected.Length; i++) Near(expected[i], u.Value[i], 1e-6, 1, $"{u.Name}.{i}");
        }
    }

    public static void SamePlace(JsonElement web, SitePlan plan)
    {
        Assert.True(plan.Origin.DistanceTo(web.V("origin")) < 1e-3, $"origin {plan.Origin}");
        Near(web.Q("quat"), plan.Quat, 1e-12, "quat");
        SameAnchorsAndCircles(web, plan);
        SameSolids([.. web.Items("colliders")], plan);
    }

    public static void SameAnchorsAndCircles(JsonElement web, SitePlan plan)
    {
        var anchors = web.GetProperty("anchors").EnumerateObject().ToArray();
        Assert.Equal(plan.Anchors.Count, anchors.Length);
        foreach (var a in anchors) Assert.True(plan.Anchors[a.Name].DistanceTo(a.Value.V()) < 1e-3, $"{a.Name}: {plan.Anchors[a.Name]}, web {a.Value.V()}");
        var rocks = web.Items("rocks").ToList();
        Assert.Equal(rocks.Count, plan.Clear.Count);
        foreach (var (r, c) in rocks.Zip(plan.Clear))
        {
            Assert.True(r.V("center").DistanceTo(c.Center) < 1e-3, $"circle at {plan.ToLocal(c.Center)}");
            Assert.Equal(r.D("radius"), c.Radius);
        }
    }

    public static void SameSolids(JsonElement[] solids, SitePlan plan)
    {
        Assert.Equal(solids.Length, plan.Solids.Count);
        foreach (var (w, s) in solids.Zip(plan.Solids))
        {
            Assert.Equal(w.S("surface"), s.Surface.ToString().ToLowerInvariant());
            Assert.Equal(w.GetProperty("triangles").GetInt32(), s.Mesh.Count);
            var p = s.Mesh.Vertices.ToArray();
            Assert.Equal(w.GetProperty("points").GetInt32(), p.Length / 3);
            SameValues(w, "position", p, 3, 0, "collider");
        }
    }

    /// <summary>One walk of the browser version with the real suit. Every leg has to arrive, on the same way.</summary>
    public static void Walk(JsonElement site, SitePlan plan, HeightInit body, string name)
    {
        const double dt = 1 / 60.0;
        using var tree = new TileTree(body, 1);
        var (g, eva) = World(plan, tree);
        var walk = site.Items("walks").First(w => w.S("name") == name);
        var from = walk.GetProperty("from");
        double x = from[0].D(), z = from[1].D();
        // A third number is a height: the suit stands on something, not on the ground below.
        var start = plan.ToWorld(new DVec3(x, from.GetArrayLength() > 2 ? from[2].D() : plan.Ground(x, z), z));
        eva.SetPose(start, 0);
        g.SetMode("eva");
        eva.SetPose(start, 0);
        if (from.GetArrayLength() > 2) eva.Pos = start;
        var samples = walk.Items("samples").ToArray();
        var frames = walk.Items("frames").ToArray();
        int next = 0, leg = 0;
        double worst = 0;
        foreach (var l in walk.Items("legs"))
        {
            var to = l.GetProperty("to");
            double gx = to[0].D(), gz = to[1].D();
            var run = l.TryGetProperty("run", out var r) && r.GetBoolean();
            var stop = l.TryGetProperty("stop", out var s) ? s.D() : 1.2;
            var done = eva.GoTo(plan.ToWorld(new DVec3(gx, plan.Ground(gx, gz), gz)), run, stop);
            var i = 0;
            for (; i < 120 * 60 && !done.IsDone; i++)
            {
                g.Step(dt);
                if (i % 30 != 29 || next >= samples.Length) continue;
                worst = Math.Max(worst, plan.ToLocal(eva.Pos).DistanceTo(samples[next++].V()));
            }
            Assert.True(done.IsDone && done.Value, $"{name}, leg {leg}: stuck at {plan.ToLocal(eva.Pos)}");
            Assert.True(Math.Abs(i - frames[leg].GetInt32()) <= 30, $"{name}, leg {leg}: {i} frames, web {frames[leg]}");
            leg++;
        }
        Assert.True(worst < 0.15, $"{name}: {worst:0.000} m beside the way of the web");
        Assert.True(plan.ToLocal(eva.Pos).DistanceTo(walk.V("end")) < 0.15, $"{name}: ends at {plan.ToLocal(eva.Pos)}, web {walk.V("end")}");
    }
}

/// <summary>Candor Chasma against the browser version (goldens/rocksites.json.gz).</summary>
public class CandorTests
{
    private static readonly JsonElement Web = RockSites.Web.GetProperty("candor");
    private static readonly CandorPlan Plan = RockSites.Candor;

    private static JsonElement[] Meshes(string name) => [.. Web.Items("meshes").Where(m => m.S("name") == name)];

    private static MarsMat Film() => new(Plan.FilmOptions);

    [Fact]
    public void Place_MatchesWeb()
    {
        RockSites.SamePlace(Web, Plan);
        Near(Web.D("oy"), Plan.ModelY, 1e-5);
    }

    [Fact]
    public void RocksAndGround_MatchWeb()
    {
        var rock = Meshes("rock");
        var scree = Meshes("talus");
        var rubble = Meshes("steine");
        Assert.Equal(rock.Length, Plan.Rock.Length);
        Assert.Equal(scree.Length, Plan.Scree.Length);
        Assert.Equal(rubble.Length, Plan.Rubble.Count);
        for (var i = 0; i < rock.Length; i++) RockSites.SameRock(rock[i], Plan.Rock[i], $"rock {i}");
        for (var i = 0; i < scree.Length; i++) RockSites.SameRock(scree[i], Plan.Scree[i], $"scree {i}");
        for (var i = 0; i < rubble.Length; i++) RockSites.SameRock(rubble[i], Plan.Rubble[i].Rock, $"rubble {i}");
        RockSites.SameNumbers(rock[0], Plan.RockLook, "mars");
        RockSites.SameNumbers(scree[0], CandorPlan.ScreeLook, "mars");
        RockSites.SameNumbers(rubble[0], CandorPlan.RubbleLook, "mars");

        var sand = Meshes("sand")[0];
        RockSites.Same(sand, Plan.Sand.Mesh.Positions, Plan.Sand.Mesh.Indices, "sand");
        RockSites.SameValues(sand, "normal", Plan.Sand.Mesh.Normals, 3, 0, "sand", 1e-3);
        RockSites.SameValues(sand, "aDet", Plan.Sand.Grain, 4, 0, "sand", 1e-3);
        RockSites.SameValues(sand, "aG", Plan.Sand.Look, 4, 1, "sand", 1e-3);
    }

    [Fact]
    public void LightInTheCave_MatchesWeb()
    {
        foreach (var q in Web.Items("open"))
        {
            // The volume has cells: exactly on a border the last bit decides, so the web's own point is used.
            var open = Plan.Volume.Open(new DVec3(q[0].D(), q[1].D(), q[2].D()));
            Near(q[3].D(), open, 1e-6, 1, $"open at {q}");
        }
        Assert.True(Plan.Film.Middle.DistanceTo(Web.V("film")) < 1e-3);
        Assert.True(Plan.Film.Out.DistanceTo(Web.V("out")) < 1e-6);
        Near(Web.D("filmOpen"), Plan.FilmOpen, 1e-3, 0.01, "filmOpen");
    }

    [Fact]
    public void Veil_MatchesWeb()
    {
        using var film = Film();
        var web = Web.GetProperty("veil");
        double[] points = [.. web.Items("pts").Select(e => e.GetDouble())], normals = [.. web.Items("nrm").Select(e => e.GetDouble())];
        for (var i = 0; i < points.Length; i++)
        {
            var at = i / 3 * 300 + i % 3;
            Near(points[i], film.CellPoints[at], 1e-3, 1, $"point {at}");
            Near(normals[i], film.CellNormals[at], 5e-3, 1, $"normal {at}");
        }
        void Knobs(string name, float[] ours, double tolerance)
        {
            var w = web.GetProperty("knobs").Items(name).Select(e => e.GetDouble()).ToArray();
            Assert.Equal(w.Length, ours.Length);
            for (var i = 0; i < w.Length; i++) Near(w[i], ours[i], tolerance, 1, $"{name} {i}");
        }
        Knobs("aA", film.KnobPlaces, 1e-3);
        Knobs("aN", film.KnobNormals, 5e-3);
        Knobs("aU", film.KnobUvs, 1e-6);
        var veil = Meshes("veil")[0];
        RockSites.Same(veil, film.Veil["position"], film.Veil.Indices, "veil", 1e-3);
        RockSites.SameValues(veil, "uv", film.Veil["uv"], 2, 0, "veil");
        var knob = Meshes("knobs")[0];
        RockSites.Same(knob, film.Knob["position"], film.Knob.Indices, "knob");
        RockSites.SameValues(knob, "normal", film.Knob["normal"], 3, 0, "knob");
    }

    [Fact]
    public void VeilAnswersLampAndStory_AsInTheWeb()
    {
        var frame = RockSites.Web.D("frame");
        using var tree = new TileTree(RockSites.Mars, 1);
        using var film = Film();
        var (g, eva) = RockSites.World(Plan, tree);
        g.SetMode("eva");
        var life = new CandorLife(g);
        DVec3 eye = Web.V("eye"), look = Web.V("look");
        var web = Web.Items("steps").ToArray();
        var before = "";
        foreach (var step in web)
        {
            var what = step.S("what");
            if (what == "react" && before != "react") life.React();
            before = what;
            for (var i = 0; i < 30; i++)
            {
                g.Time += frame;
                RockSites.Stand(g, eva, Plan, eye, look, what == "lamp");
                life.Update(frame);
                life.Late(frame, Plan, film);
            }
            Near(step.D("exposure"), film.Exposure, 2e-3, 0.1, $"{what} exposure");
            Near(step.D("indoor"), life.Indoor, 1e-6, 1, $"{what} indoor");
            var values = step.Items("values").ToArray();
            for (var i = 0; i < values.Length; i++) Near(values[i].D(), film.Values[i * 97], 3e-3, 1, $"{what} cell {i * 97}");
            Near(step.D("bytes"), film.State.Sum(b => (double)b), 3e-3, 1000, $"{what} bytes");
        }
        Assert.True(film.Exposure > 0.05, "the veil did not draw back");
    }

    [Fact]
    public void HowDarkItIs_MatchesWeb()
    {
        using var tree = new TileTree(RockSites.Mars, 1);
        using var film = Film();
        var (g, eva) = RockSites.World(Plan, tree);
        g.SetMode("eva");
        var life = new CandorLife(g);
        foreach (var q in Web.Items("indoor"))
        {
            double x = q[0].D(), z = q[2].D();
            RockSites.Stand(g, eva, Plan, new DVec3(x, Plan.Ground(x, z) + q[1].D(), z), -DVec3.UnitZ, false);
            life.Late(1 / 30.0, Plan, film);
            Near(q[3].D(), life.Indoor, 1e-6, 1, $"indoor at {x} {z}");
            Assert.Equal(q[4].D() > 0, life.FilmVisible);
        }
    }

    [Theory]
    [InlineData("in")]
    [InlineData("out")]
    [InlineData("along the walls")]
    public void WalkThroughTheCave_ArrivesAsInTheWeb(string name) => RockSites.Walk(Web, Plan, RockSites.Mars, name);
}

/// <summary>Ligeia Mare against the browser version (goldens/rocksites.json.gz).</summary>
public class LigeiaTests
{
    private static readonly JsonElement Web = RockSites.Web.GetProperty("ligeia");
    private static readonly LigeiaPlan Plan = RockSites.Ligeia;

    private static TitanFilm Film() => new(LigeiaPlan.FilmOptions);

    [Fact]
    public void Place_MatchesWeb()
    {
        RockSites.SamePlace(Web, Plan);
        Near(Web.D("sea"), Plan.FilmY, 1e-4);
    }

    [Fact]
    public void SeaAndPebbles_MatchWeb()
    {
        var sea = Web.Items("meshes").First(m => m.S("name") == "ligeia_mare");
        RockSites.Same(sea, Plan.Sea.Mesh.Positions, Plan.Sea.Mesh.Indices, "sea");
        RockSites.SameValues(sea, "aD", Plan.Sea.Depth, 1, 0, "sea");
        var pebbles = Web.Items("meshes").Where(m => m.S("material") == "site-rock").ToArray();
        Assert.Equal(pebbles.Length, Plan.Pebbles.Count);
        for (var i = 0; i < pebbles.Length; i++) RockSites.SameRock(pebbles[i], Plan.Pebbles[i].Rock, $"pebbles {i}");
        RockSites.SameNumbers(pebbles[0], LigeiaPlan.PebbleLook, "titan");
    }

    [Fact]
    public void FreePlaces_MatchWeb()
    {
        var web = Web.Items("big").ToArray();
        Assert.Equal(web.Length, Plan.Large.Count);
        foreach (var (w, b) in web.Zip(Plan.Large)) Near(new DVec3(w.D("x"), w.D("z"), w.D("r")), new DVec3(b.X, b.Z, b.R), 1e-9);
        foreach (var q in Web.Items("free")) Assert.Equal(q[2].D() > 0, Plan.Free(Plan.ToWorld(new DVec3(q[0].D(), 0, q[1].D())), 0.45));
    }

    [Fact]
    public void Rafts_MatchWeb()
    {
        using var film = Film();
        // They were recorded after build, before the first frame.
        foreach (var (w, r) in Web.Items("rafts").Zip(film.Rafts))
        {
            Near(w.D("x"), r.X, 1e-12, 1, "x");
            Near(w.D("z"), r.Z, 1e-12, 1, "z");
            Near(w.D("size"), r.Size, 1e-12, 1, "size");
            Near(w.D("heading"), r.Heading, 1e-12, 1, "heading");
            Near(w.D("spin"), r.Spin, 1e-12, 1, "spin");
            Near(w.D("seed"), r.Seed, 1e-12, 1, "seed");
        }
        var b = Web.Items("aB").Select(e => e.GetDouble()).ToArray();
        for (var i = 0; i < b.Length; i++) Near(b[i], film.B[i], 1e-6, 1, $"aB {i}");
        var sheet = Web.Items("meshes").First(m => m.S("name") == "rafts");
        RockSites.Same(sheet, film.Sheet["position"], film.Sheet.Indices, "sheet", 1e-6);
    }

    [Fact]
    public void BeatAndStorm_MatchWeb()
    {
        var frame = RockSites.Web.D("frame");
        using var tree = new TileTree(RockSites.Titan, 1);
        using var film = Film();
        var (g, eva) = RockSites.World(Plan, tree);
        g.SetMode("eva");
        var life = new LigeiaLife(g);
        life.Start(Plan);
        var eye = Web.GetProperty("anchors").V("shore") + DVec3.UnitY * 1.7;
        var look = new DVec3(0.7, -0.2, -0.7).Normalized();
        var wind = Web.GetProperty("storm").V("wind");
        var i = 0;
        var before = "";
        foreach (var step in Web.Items("steps"))
        {
            var what = step.S("what");
            if (what != before) i = 0;
            before = what;
            life.Measures = what == "measure";
            for (var k = 0; k < 20; k++)
            {
                i++;
                g.Time += frame;
                RockSites.Stand(g, eva, Plan, eye, look, false);
                life.Late(frame, Plan, film, what == "storm" ? new GustFront(wind, 300 - i * 3, Math.Min(1, i / 40.0)) : new GustFront(wind, 0, 0));
            }
            Near(step.D("time"), g.Time, 1e-9);
            Near(step.D("uT"), film.Time, 1e-9);
            Near(step.D("measure"), life.Ripples, 1e-9, 1, $"{what} ripples");
            Near(step.D("beat"), life.Phase, 1e-9, 1, $"{what} beat");
            Near(step.D("y"), life.FilmY, 1e-4, 1, $"{what} height");
            Near(new DVec3(step.GetProperty("wind")[0].D(), step.GetProperty("wind")[1].D(), 0), new DVec3(life.Wind.X, life.Wind.Z, 0), 1e-9, 1, $"{what} wind");
            for (var s = 0; s < 3; s++) Near(step.GetProperty("amps")[s].D(), film.Swell[s].Amp, 1e-9, 1, $"{what} amplitude {s}");
            Assert.Equal(step.GetProperty("visible").GetBoolean(), life.FilmVisible);
            var a = step.Items("aA").Select(e => e.GetDouble()).ToArray();
            for (var s = 0; s < a.Length; s++) Near(a[s], film.A[s], 1e-6, 1, $"{what} aA {s}");
        }
    }

    [Fact]
    public void SkyMap_AgreesWithTheLightOfTheSky()
    {
        // The web draws this map with the graphics card, so it cannot be recorded in node. What it must fit to is the light
        // from the sky that the same air gives by another way, and the symmetry around the sun.
        var map = new SkyMap(new Atmosphere(Bodies.Get("titan")));
        var up = DVec3.UnitY.Rotate(Plan.Quat);
        var sun = new DVec3(0, 0.6, -0.8).Rotate(Plan.Quat);
        var sky = map.Make(Plan.Origin, Plan.Quat, sun, DVec3.One);
        Assert.Equal(SkyMap.Width * SkyMap.Height * 4, sky.Length);
        Assert.All(sky, x => Assert.True(float.IsFinite(x) && x >= 0));
        DVec3 east = SkyMap.At(sky, 1.0, 0.4), west = SkyMap.At(sky, -1.0 - 1e-6, 0.4);
        Near(east, west, 1e-3, 1e-3, "the sun is in the north, so east and west are alike");

        // Irradiance = integral of radiance times the sine of the height
        DVec3 sum = default;
        const int n = 64;
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                double e = (i + 0.5) / n * Math.PI / 2, a = (j + 0.5) / n * 2 * Math.PI;
                sum += SkyMap.At(sky, a, e) * (Math.Sin(e) * Math.Cos(e) * (Math.PI / 2 / n) * (2 * Math.PI / n));
            }
        }
        var rough = new Atmosphere(Bodies.Get("titan")).SkyIrradiance(Plan.Origin.Length - Bodies.Get("titan").R, sun.Dot(up));
        for (var c = 0; c < 3; c++)
        {
            double ours = c == 0 ? sum.X : c == 1 ? sum.Y : sum.Z, theirs = c == 0 ? rough.X : c == 1 ? rough.Y : rough.Z;
            Assert.True(ours > theirs / 3 && ours < theirs * 3, $"channel {c}: map {sum}, two-stream model {rough}");
        }
    }

    [Theory]
    [InlineData("to the shore")]
    [InlineData("along the shore")]
    public void WalkAtTheShore_ArrivesAsInTheWeb(string name) => RockSites.Walk(Web, Plan, RockSites.Titan, name);
}
