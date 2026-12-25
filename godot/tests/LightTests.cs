using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using static Echolot.Tests.Golden;

namespace Echolot.Tests;

public class LightTests
{
    [Fact]
    public void Atmosphere_CpuMatchesWeb()
    {
        var bodies = 0;
        foreach (var b in Load("atmosphere").Items("bodies"))
        {
            var air = new Atmosphere(Bodies.Get(b.S("id")));
            foreach (var r in b.Items("rows"))
            {
                Near(new DVec3(r[2].D(), r[3].D(), r[4].D()), air.SunTransmittance(r[0].D(), r[1].D()), 1e-9, what: b.S("id") + " sun");
                Near(new DVec3(r[5].D(), r[6].D(), r[7].D()), air.SkyIrradiance(r[0].D(), r[1].D()), 1e-9, what: b.S("id") + " sky");
            }
            foreach (var r in b.Items("air"))
            {
                Near(r[1].D(), air.Density(r[0].D()));
                Near(r[2].D(), air.Pressure(r[0].D()));
            }
            bodies++;
        }
        Assert.Equal(9, bodies);
    }

    [Fact]
    public void Lighting_MatchesWebInAllViews()
    {
        var views = 0;
        foreach (var view in Load("views").GetProperty("views").EnumerateObject().Select(p => p.Value))
        {
            var name = view.S("picture");
            // Under the ice and inside clouds other systems change the light afterwards.
            if (view.S("mode") == "dive" || name.Contains("clouds_")) continue;
            var g = new GameCore(new MemoryStorage(), 1);
            g.SetRef(view.S("body"));
            g.World.Jd = view.D("jd");
            g.World.Update(0);
            g.View.Pos = g.World.Camera = view.GetProperty("camera").V("pos");
            var nearest = Bodies.All.Where(b => b.Atmo is not null)
                .Select(b => (Body: b, Distance: (g.World.BodyPos(b.Id) - g.World.Camera).Length / b.R)).MinBy(x => x.Distance);
            if (nearest.Distance < 60) g.Atmos = new Atmosphere(nearest.Body);
            Lighting.Update(g);
            var u = view.GetProperty("uniforms");
            Near(u.V("uSunDir"), g.Light.SunDir, 1e-9, what: name);
            Near(u.V("uSunRaw"), g.Light.SunRaw, 1e-9, 1e-6, name);
            Near(u.V("uSunColor"), g.Light.Sun, 1e-9, 1e-6, name);
            Near(u.V("uAmbGround"), g.Light.AmbientGround, 1e-9, 1e-6, name);
            // Damascus tints the light from the sky itself.
            if (!name.Contains("site_damascus")) Near(u.V("uAmbSky"), g.Light.AmbientSky, 1e-9, 1e-6, name);
            Near(u.GetProperty("uShine")[3].D(), g.Light.ShineShare, 1e-9, what: name);
            Near(view.GetProperty("pipeline").D("refLum"), g.Pipeline.RefLum, 1e-9, 1e-6, name);
            views++;
        }
        Assert.True(views >= 35, $"{views} views");
    }

    private static GameCore OverMoon(double sunElevation)
    {
        var g = new GameCore(new MemoryStorage(), 1);
        g.SetRef("moon");
        var sun = g.World.SunDir;
        var side = sun.Cross(DVec3.UnitY).Normalized();
        g.View.Pos = (side * Math.Cos(sunElevation) + sun * Math.Sin(sunElevation)).Normalized() * (g.World.Ref.R + 2);
        g.World.Camera = g.View.Pos;
        Lighting.Update(g);
        return g;
    }

    [Fact]
    public void Moon_DayAndNight()
    {
        var day = OverMoon(0.5);
        // About 1 AU from the sun: 10, at most 3.4 % less or more over the year.
        Assert.InRange(day.Light.Sun.X, 9.6, 10.4);
        Assert.Equal(day.Light.SunRaw, day.Light.Sun);
        Assert.InRange(day.Light.SunDir.Dot(day.Light.Up), 0.45, 0.5);
        Assert.InRange(day.Pipeline.RefLum, 2.8, 3.2);
        Assert.Equal(1, day.Pipeline.SunVisible);
        Assert.True(day.Light.AmbientGround.X > 0.5);
        var night = OverMoon(-0.5);
        Assert.Equal(DVec3.Zero, night.Light.Sun);
        Assert.Equal(0, night.Pipeline.SunVisible);
        Assert.True(night.Light.AmbientSky.X > 0, "starlight remains");
    }

    [Fact]
    public void CloudTone_MatchesViewsFromOrbit()
    {
        foreach (var name in new[] { "orbit_earth_day", "orbit_jupiter", "orbit_saturn" })
        {
            var view = Load("views").GetProperty("views").GetProperty(name);
            var g = new GameCore(new MemoryStorage(), 1);
            g.SetRef(view.S("body"));
            g.World.Camera = view.GetProperty("camera").V("pos");
            var tone = new CloudTone(g);
            for (var i = 0; i < 600; i++) tone.Late(1 / 30.0);
            Near(view.GetProperty("pipeline").D("exposureBias"), g.Pipeline.ExposureBias, 0.001, what: name);
            // Far away the picture returns to normal.
            g.World.Camera *= 100;
            for (var i = 0; i < 600; i++) tone.Late(1 / 30.0);
            Assert.Equal(1, g.Pipeline.ExposureBias);
        }
    }

    [Fact]
    public void Resolution_GoesDownOnlyWhereItHelps()
    {
        var tier = QualityTier.Of(new Settings());
        // Graphics are the brake: frame time follows the number of pixels.
        var helps = new DynamicResolution();
        for (var i = 0; i < 3000; i++) helps.Frame(0.026 * helps.Scale * helps.Scale, tier);
        Assert.InRange(helps.Scale, 0.5, 0.95);
        // The processor is the brake: two tries, then back to full resolution.
        var futile = new DynamicResolution();
        var lowest = 1.0;
        for (var i = 0; i < 1000; i++)
        {
            futile.Frame(0.033, tier);
            lowest = Math.Min(lowest, futile.Scale);
        }
        Assert.InRange(lowest, 0.69, 0.71);
        Assert.Equal(1, futile.Scale);
    }
}
