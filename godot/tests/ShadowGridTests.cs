using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Tests;

public class ShadowGridTests
{
    /// <summary>The grid of every split is a whole part of the next one, at all fields of view, shapes of the window and distances of the ship.</summary>
    [Theory]
    [InlineData(30, 16 / 9.0), InlineData(62, 16 / 9.0), InlineData(120, 16 / 9.0), InlineData(62, 2560 / 1080.0), InlineData(120, 2560 / 1080.0), InlineData(62, 0.6)]
    public void Splits_FitIntoEachOther(double fov, double aspect)
    {
        var ends = new double[ShadowSplits.Max];
        var tan = Math.Tan(fov * Math.PI / 360);
        var k2 = tan * tan * (1 + aspect * aspect);
        foreach (var quality in (string[])["niedrig", "mittel", "hoch"])
        {
            foreach (var ship in (double[])[0, 14, 34, 90])
            {
                var g = new GameCore(new MemoryStorage(), 1);
                g.Settings.Quality = quality;
                g.SurfaceId = g.World.Ref.Id;
                g.Terrain = new StubTerrain();
                g.View.Pos = new DVec3(0, g.World.Ref.R + 2, 0);
                g.Light.Sun = g.Light.SunRaw = new DVec3(10, 10, 10);
                g.View.Fov = fov;
                (g.View.FocusOn, g.View.Focus) = (ship > 0, g.View.Pos + DVec3.UnitX * ship);
                var count = SurfaceRules.SplitEnds(g, QualityTier.Of(g.Settings), aspect, ends);
                Assert.Equal(quality == "niedrig" ? 2 : 4, count);
                Assert.True(ends[0] >= ship);
                var before = SurfaceRules.SliceRadius(g.View.Near, ends[0], k2);
                for (var k = 1; k < count; k++)
                {
                    Assert.True(ends[k] > ends[k - 1] * 1.4, $"{quality}, {ship} m: {string.Join(" ", ends)}");
                    var radius = SurfaceRules.SliceRadius(ends[k - 1], ends[k], k2);
                    Assert.Equal(Math.Round(radius / before), radius / before, 1e-6);
                    before = radius;
                }
            }
        }
    }

    /// <summary>However the camera moves, a point of the ground keeps its place in the grid, and the scene stays at the origin.</summary>
    [Fact]
    public void Ground_KeepsItsPlaceInTheGrid()
    {
        const double unit = 3.6, fine = unit / 200;
        var rng = new Rng(5);
        var toSun = new DVec3(0.3, 0.5, -0.8).Normalized();
        var turn = MathX.LookQuat(-toSun, DVec3.UnitY);
        DVec3 x = DVec3.UnitX.Rotate(turn), y = DVec3.UnitY.Rotate(turn), camera = new(1.1e6, 1.2e6, -4e5), point = camera + new DVec3(3, -2, 5);
        var grid = new ShadowGrid();
        grid.Move(camera, x, y, unit);
        double Phase(DVec3 axis) => (point - camera + grid.Shift).Dot(axis) / fine;
        double px = Phase(x), py = Phase(y);
        for (var i = 0; i < 5000; i++)
        {
            camera += new DVec3(rng.Next() - 0.45, rng.Next() - 0.5, rng.Next() - 0.5) * 0.4;
            grid.Move(camera, x, y, unit);
            Assert.True(grid.Shift.Length < unit);
            foreach (var d in (double[])[Phase(x) - px, Phase(y) - py]) Assert.Equal(Math.Round(d), d, 1e-3);
        }
        grid.Move(camera, x, y, 0);
        Assert.Equal(0, grid.Shift.Length);
    }

    private sealed class StubTerrain : ITerrain
    {
        public double HeightAt(in DVec3 dir) => 0;
        public double Altitude(in DVec3 pos) => 2;
        public DVec3 NormalAt(in DVec3 pos, double eps = 1) => pos.Normalized();
        public int Pending => 0;
        public int Drawn => 1;
        public bool NearReady => true;
        public double? SeaLevel => null;
    }
}
