using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Tests;

/// <summary>Plumes on Enceladus, Io and Triton against src/render/plumes.ts and flurry.ts (godot/goldens/plumes.json.gz).</summary>
public class PlumeTests
{
    private static readonly JsonElement Data = Golden.Load("plumes");

    /// <summary>Some numbers were written as floats of the graphics card.</summary>
    private const double Single = 2e-7;

    private static (GameCore, Plumes) Make(string body)
    {
        var g = new GameCore(new MemoryStorage(), 12345);
        var plumes = g.Add(new Plumes(g));
        g.SetRef(body);
        return (g, plumes);
    }

    [Fact]
    public void PlumeDensity_MatchesWeb()
    {
        var games = new[] { "enceladus", "io", "triton", "moon" }.ToDictionary(id => id, Make);
        var inside = new Dictionary<string, int>();
        foreach (var row in Data.Items("density"))
        {
            var id = row.S("id");
            var (g, plumes) = games[id];
            if (id == "triton" && row.GetProperty("wind").GetBoolean() && plumes.Winds[0] == DVec3.Zero)
            {
                g.World.Camera = MathX.LatLonToDir(-17, 77) * (Bodies.Get(id).R + 2000);
                plumes.Late(0.02);
            }
            var d = plumes.Density(row.V("p"));
            // Close to an axis of a jet the exponent magnifies the last bits of positions of a quarter of a million metres.
            Golden.Near(row.D("d"), d, 1e-7, what: $"{id} {row.V("p")}");
            if (d > 0.01) inside[id] = inside.GetValueOrDefault(id) + 1;
        }
        Assert.True(inside["enceladus"] > 150 && inside["io"] > 100 && inside["triton"] > 100, string.Join(' ', inside));
    }

    [Fact]
    public void JetsAndSources_MatchWeb()
    {
        var (_, plumes) = Make("enceladus");
        var jets = Data.Items("jets").ToArray();
        Assert.Equal(56, jets.Length);
        Assert.Equal(jets.Length, PlumeSources.Jets.Length);
        for (var i = 0; i < jets.Length; i++)
        {
            var jet = PlumeSources.Jets[i];
            Assert.Equal(jets[i].D("s"), jet.S);
            Assert.Equal(jets[i].D("i"), jet.Stripe);
            // The random number behind it is the fraction of a sine times 43758.
            Golden.Near(jets[i].D("k"), jet.K, 1e-9, what: $"k {i}");
            Golden.Near(jets[i].V("p"), jet.Foot, 1e-9, what: $"foot {i}");
            Golden.Near(jets[i].V("a"), jet.Axis, 1e-9, what: $"axis {i}");
            Golden.Near(jets[i].D("H"), jet.H, 1e-9, what: $"height {i}");
        }
        foreach (var row in Data.Items("sources"))
        {
            var expected = row.Items("list").ToArray();
            var actual = PlumeSources.Of(row.S("id"));
            Assert.Equal(expected.Length, actual.Count);
            for (var i = 0; i < expected.Length; i++)
            {
                Assert.Equal(expected[i].S("name"), actual[i].Name);
                Golden.Near(expected[i].V("dir"), actual[i].Dir, what: actual[i].Name);
            }
        }
        foreach (var row in Data.Items("nearest")) Golden.Near(row.V("dir"), plumes.NearestJet(row.V("p")), what: "nearest jet");
    }

    /// <summary>Choice of the body, everything the shaders get, exposure over bright moons, light of the polar night, particles.</summary>
    [Fact]
    public void PlumeLate_MatchesWeb()
    {
        GameCore g = null!;
        Plumes plumes = null!;
        var last = "";
        foreach (var row in Data.Items("late"))
        {
            var key = $"{row.S("ref")} {row.S("mode")} {row.D("fov")} {row.D("day")}";
            if (key != last)
            {
                (g, plumes) = Make(row.S("ref"));
                g.World.Jd += row.D("day");
                g.World.Update(0);
                g.SetMode(row.S("mode"));
                g.View.Fov = row.D("fov");
                g.Pipeline.Width = 1280;
                g.Pipeline.Height = 720;
                g.Pipeline.RefLum = 3;
                // The browser version reads the cockpit from the camera of the flight.
                g.Add(new Flight(g)).Cam = "cockpit";
                last = key;
            }
            g.World.Camera = row.V("camera");
            g.Pipeline.SceneGain = row.D("gain");
            g.Light.AmbientSky = new DVec3(0.01, 0.02, 0.03);
            g.Light.AmbientGround = new DVec3(0.3, 0.2, 0.1);
            g.Light.Sun = new DVec3(0.5, 0.4, 0.3);
            plumes.Late(0.02);

            var what = $"{key} {row.V("camera")}";
            Golden.Near(row.D("expMax"), g.Pipeline.ExpMax, 1e-9, what: $"ExpMax {what}");
            Golden.Near(row.V("sky"), g.Light.AmbientSky, 1e-9, what: $"sky {what}");
            Golden.Near(row.D("here"), plumes.Here, 1e-7, what: $"here {what}");
            Assert.Equal(row.GetProperty("id").GetString(), plumes.Body);
            Compare(row, plumes, what);
        }
    }

    private static void Compare(JsonElement row, Plumes plumes, string what)
    {
        if (plumes.Body is not null)
        {
            Golden.Near(row.V("uCamB"), plumes.Camera, 1e-9, what: $"uCamB {what}");
            Golden.Near(row.V("uSunB"), plumes.Sun, 1e-9, what: $"uSunB {what}");
            Golden.Near(row.V("uE"), plumes.Light, 1e-9, what: $"uE {what}");
            Assert.Equal(row.D("uR"), plumes.R);
            Golden.Near(row.D("uH0"), plumes.Haze, 1e-7, what: $"uH0 {what}");
            var m = row.GetProperty("uInvRot");
            var axes = new[] { DVec3.UnitX, DVec3.UnitY, DVec3.UnitZ };
            for (var i = 0; i < 3; i++) Golden.Near(new DVec3(m[i * 3].D(), m[i * 3 + 1].D(), m[i * 3 + 2].D()), axes[i].Rotate(plumes.Turn), 1e-9, what: $"uInvRot {what}");
        }
        if (row.TryGetProperty("uSrcP", out var sources))
        {
            for (var i = 0; i < 4; i++)
            {
                Golden.Near(sources[i].V(), plumes.SourceDir[i], 1e-9, what: $"source {i} {what}");
                Golden.Near(sources[i][3].D(), plumes.SourceHeight[i], 1e-9, what: $"height {i} {what}");
                Golden.Near(row.GetProperty("uSrcK")[i].D(), plumes.SourceK[i], 1e-9, what: $"strength {i} {what}");
                if (row.TryGetProperty("uWind", out var winds)) Golden.Near(winds[i].V(), plumes.Winds[i], 1e-9, what: $"wind {i} {what}");
            }
        }
        if (row.TryGetProperty("uJP", out var feet))
        {
            var n = 0;
            foreach (var i in new[] { 0, 7, 55 })
            {
                var jet = PlumeSources.Jets[i];
                Golden.Near(feet[n].V(), jet.Foot - plumes.Camera / 1e3, 1e-9, what: $"jet {i} {what}");
                Golden.Near(feet[n][3].D(), jet.K, 1e-9, what: $"jet {i} {what}");
                n++;
            }
        }
        var flurry = plumes.Flurry;
        Assert.Equal(row.GetProperty("flurry").GetBoolean(), flurry.Visible);
        if (flurry.Visible) Compare(row, flurry, what);
    }

    private static void Compare(JsonElement row, Flurry flurry, string what)
    {
        Golden.Near(row.V("uOff"), flurry.Offset, 1e-7, what: $"uOff {what}");
        Golden.Near(row.V("uVel"), flurry.Streak, 1e-7, what: $"uVel {what}");
        Golden.Near(row.D("uK"), flurry.Light, 1e-7, what: $"uK {what}");
        Golden.Near(row.V("uCol"), flurry.Colour, Single, what: $"uCol {what}");
        Assert.Equal(row.D("uMin"), flurry.Nearest);
    }

    [Fact]
    public void Flurry_MatchesWeb()
    {
        var data = Data.GetProperty("flurry");
        var (points, ends) = Flurry.Lines(1100);
        Assert.Equal(data.D("count"), points.Length / 3);
        Assert.Equal(data.Items("first").Select(x => x.GetSingle()), points.Take(30));
        Assert.Equal(data.Items("last").Select(x => x.GetSingle()), points.TakeLast(30));
        Assert.Equal(data.Items("ends").Select(x => x.GetSingle()), ends.Take(6));
        Golden.Near(data.D("sum"), points.Sum(x => (double)x), 1e-9);

        var g = new GameCore(new MemoryStorage(), 1);
        g.SetMode("eva");
        var flight = g.Add(new Flight(g));
        flight.Cam = "chase";
        var flurry = new Flurry(70);
        var i = 0;
        foreach (var row in data.Items("rows"))
        {
            if (i == 11)
            {
                g.SetMode("flight");
                flight.Cam = "cockpit";
            }
            flurry.Update(g, row.V("cam"), row.D("amount"), 2 + i, row.V("wind"), row.D("dt"), new DVec3(0.9, 0.8, 0.7), i > 9 ? 0.7 : 2.2);
            Assert.Equal(row.GetProperty("visible").GetBoolean(), flurry.Visible);
            Compare(row, flurry, $"step {i}");
            i++;
        }
    }

    /// <summary>The story asks for the density outside of a frame, so nothing may depend on a picture.</summary>
    [Fact]
    public void Plumes_AreTheSystemOfTheStory()
    {
        var (g, plumes) = Make("enceladus");
        Assert.Same(plumes, g.Get<IPlumes>("plumes"));
        var foot = PlumeSources.Jets[0].Foot * 1e3;
        Assert.InRange(plumes.Density(foot.AddScaled(PlumeSources.Jets[0].Axis, 1000)), 0.05, 1);
    }

    [Fact]
    public void PlumeLate_AllocatesNothing()
    {
        var (g, plumes) = Make("triton");
        foreach (var body in new[] { "triton", "io", "enceladus" })
        {
            g.SetRef(body);
            g.World.Camera = PlumeSources.Of(body)[0].Dir * (Bodies.Get(body).R + 2000);
            plumes.Late(0.02);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 50; i++) plumes.Late(0.02);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }
    }
}
