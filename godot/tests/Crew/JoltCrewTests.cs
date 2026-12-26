using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using static Echolot.Tests.ActionKit;

namespace Echolot.Tests.Crew;

/// <summary>What only a crew uses of src/game/jolts.ts: a stroke for all at the same place, and a fuse that somebody changes.</summary>
public sealed class JoltCrewTests
{
    private sealed class PowerMeter : IShipView
    {
        public double Value = 1;
        public string Name => "shipView";
        public void Power(double k) => Value = k;
    }

    private readonly StoryBench _bench = Game();
    private readonly PowerMeter _power = new();
    private Jolts Jolts => _bench.G.Get<Jolts>("jolts")!;

    private DVec3 OverJupiter()
    {
        var g = _bench.G;
        g.Add(_power);
        g.SetRef("jupiter");
        _bench.Flight.Place(MathX.LatLonToDir(10, 20), 60e3);
        _bench.Step();
        return g.Ship.Pos.AddScaled(new DVec3(0, 0, -1).Rotate(g.Ship.Quat), 1200);
    }

    /// <summary>Seconds until the power comes back.</summary>
    private double Dark()
    {
        double t = 0;
        _bench.Tick(20, () =>
        {
            if (_power.Value > 0) return true;
            t += Dt;
            return false;
        });
        return t;
    }

    [Fact]
    public void A_stroke_at_a_place_with_its_own_darkness()
    {
        var at = OverJupiter();
        var strokes = 0;
        _bench.G.Events.On("jolt", _ => strokes++);
        Jolts.Hit(at, 6);
        Assert.Equal((1, 0.0), (strokes, _power.Value));
        Assert.Equal(at, Jolts.Bolt!.At);
        Assert.InRange(Dark(), 5.9, 6.2);
        _bench.Tick(1.5);
        Assert.Equal(1, _power.Value);
        Jolts.Hit(at);
        Assert.InRange(Dark(), 1.4, 1.7);
    }

    [Fact]
    public void Somebody_has_changed_the_fuse()
    {
        var at = OverJupiter();
        Jolts.Sooner(3);
        Assert.Equal(1, _power.Value);
        Jolts.Hit(at, 6);
        _bench.Tick(1);
        ((IJolts)Jolts).Sooner(3);
        Assert.InRange(Dark(), 1.8, 2.2);
        // The rest cannot get shorter than nothing.
        _bench.Tick(2);
        Jolts.Hit(at, 6);
        Jolts.Sooner(60);
        Assert.InRange(Dark(), 0, 0.1);
        _bench.Tick(1.5);
        Assert.Equal(1, _power.Value);
    }
}
