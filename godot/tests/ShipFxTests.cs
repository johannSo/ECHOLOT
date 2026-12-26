using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Tests;

/// <summary>Glow of the entry, dust cloud and light cones, against goldens/shipfx.json.gz (tools/goldens/shipfx.ts).</summary>
public sealed class ShipFxTests
{
    private static readonly Lazy<JsonElement> Web = new(() => Golden.Load("shipfx"));

    private sealed class SomeClouds(JsonElement data) : IClouds
    {
        public string Name => "clouds";
        public string? Id => data.S("id");
        public double Here => data.D("here");
        public double Visibility => data.D("visibility");
        public ISite? Scene(string id) => null;
    }

    private static GameCore World(string body)
    {
        var g = new GameCore(new MemoryStorage(), 1);
        g.SetRef(body);
        g.Pipeline.RefLum = Web.Value.D("refLum");
        return g;
    }

    [Fact]
    public void EntryGlow_MatchesWeb()
    {
        var shown = 0;
        foreach (var run in Web.Value.Items("entry"))
        {
            var g = World(run.S("id"));
            var sun = run.V("sun");
            var day = MathX.Clamp((sun.X * 0.2126 + sun.Y * 0.7152 + sun.Z * 0.0722) / g.Pipeline.RefLum / 2, 0, 1);
            var glow = new EntryGlow();
            var n = 0;
            foreach (var web in run.Items("samples"))
            {
                var what = $"{run.S("id")} {n++}";
                (g.Ship.Vel, g.Ship.Quat, g.Ship.HeatFlux, g.Ship.Landed) = (web.V("vel"), web.Q("quat"), web.D("heatFlux"), web.GetProperty("landed").GetBoolean());
                g.SetMode(web.S("mode"));
                glow.Late(g, web.D("hullT"), day, web.GetProperty("inside").GetBoolean());
                Golden.Near(web.D("cockpit"), glow.Cabin, 1e-12, 1, what + " cabin");
                Golden.Near(web.V("flow"), glow.Flow, 1e-12, 1, what + " flow");
                Golden.Near(web.V("glow"), glow.Skin, 1e-12, 1, what + " skin");
                Assert.True(web.GetProperty("shown").GetBoolean() == glow.Gas, what);
                if (!glow.Gas) continue;
                shown++;
                var gas = web.GetProperty("gas");
                Golden.Near(gas.V("flow"), glow.LocalFlow, 1e-12, 1, what + " local flow");
                double[] heat = [glow.Strength, glow.Gap, glow.Wake, glow.Width];
                for (var i = 0; i < 4; i++) Golden.Near(gas.GetProperty("heat")[i].GetDouble(), heat[i], 1e-12, 1, $"{what} heat {i}");
                Golden.Near(gas.V("hot"), glow.Hot, 1e-12, 1, what);
                Golden.Near(gas.V("mid"), glow.Middle, 1e-12, 1, what);
                Golden.Near(gas.V("cool"), glow.Cool, 1e-12, 1, what);
                Golden.Near(gas.D("lum"), glow.Light, 1e-12, 1, what + " light");
            }
        }
        Assert.True(shown > 40, $"the gas shines only {shown} times");
    }

    [Fact]
    public void DustCloud_MatchesWeb()
    {
        foreach (var run in Web.Value.Items("landing"))
        {
            var pressure = run.D("pressure");
            var cloud = new DustCloud();
            var (frame, touched, seen) = (0, false, 0);
            foreach (var web in run.Items("samples"))
            {
                for (; frame <= web.D("i"); frame++)
                {
                    var t = frame * Web.Value.D("dt");
                    var alt = Math.Max(0, 60 - 5 * t);
                    var lift = alt > 0 ? 0.55 + 0.3 * Math.Sin(t) : Math.Max(0, 0.4 - (t - 12) * 0.8);
                    if (alt == 0 && !touched)
                    {
                        touched = true;
                        cloud.Touchdown(run.D("touch"), pressure);
                    }
                    cloud.Update(DustCloud.Source(lift, alt), pressure, Web.Value.D("dt"));
                }
                var what = $"{run.S("id")} {web.D("i")}";
                Golden.Near(web.D("a"), cloud.Amount, 1e-12, 1, what + " amount");
                Golden.Near(web.D("r"), cloud.Radius, 1e-12, 1, what + " radius");
                Golden.Near(web.D("age"), cloud.Age, 1e-12, 1, what + " age");
                if (web.GetProperty("uC").ValueKind == JsonValueKind.Null) continue;
                seen++;
                Golden.Near(web.GetProperty("uC")[0].GetDouble(), cloud.Density(pressure), 1e-12, 1, what + " density");
                Golden.Near(web.GetProperty("uC")[2].GetDouble(), cloud.Height, 1e-12, 1, what + " height");
                Golden.Near(web.GetProperty("uD")[1].GetDouble(), cloud.Top(pressure), 1e-12, 1, what + " top");
            }
            Assert.True(seen > 10, $"{run.S("id")}: only {seen} samples with dust");
            Assert.True(run.S("id") == "moon" || seen > 50, "no cloud where there is air");
        }
    }

    [Fact]
    public void LampHaze_MatchesWeb()
    {
        foreach (var web in Web.Value.Items("haze"))
        {
            var g = World(web.S("id"));
            g.SetMode("flight");
            g.Ship.Pressure = web.D("pressure");
            g.Lamps[0].Intensity = web.D("lamps");
            if (web.GetProperty("clouds") is { ValueKind: JsonValueKind.Object } clouds) g.Add(new SomeClouds(clouds));
            Golden.Near(web.D("fog"), LampHaze.Density(g, 1), 1e-15, 1, web.GetRawText());
            Assert.Equal(0, LampHaze.Density(g, 0));
        }
    }

    [Fact]
    public void TileNoise_MatchesWeb()
    {
        var web = Web.Value.GetProperty("noise");
        var ours = TileNoise.Create();
        Assert.Equal((long)web.D("sum"), ours.Sum(x => (long)x));
        var i = 0;
        foreach (var value in web.Items("values")) Assert.Equal(value.GetInt32(), ours[i++ * (int)web.D("every")]);
    }
}
