using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Tests;

/// <summary>
/// Port of tests/action_kit.ts: helpers for the tests of fight, building and thrills. The names of the tests are those of
/// tests/action_&lt;name&gt;.ts.
/// </summary>
internal static class ActionKit
{
    public const double Dt = StoryBench.Dt;

    /// <summary>A running game without a mission, on gentle waves. Reads and writes nothing but its own storage.</summary>
    public static StoryBench Game(uint seed = 12345)
    {
        var b = new StoryBench();
        b.G.Rng = new Rng(seed);
        return b;
    }

    /// <summary>Steps for so many seconds; true as soon as "each", asked before every step, says so.</summary>
    public static bool Tick(this StoryBench b, double seconds, Func<bool>? each = null, double dt = Dt)
    {
        for (double t = 0; t < seconds; t += dt)
        {
            if (each?.Invoke() == true) return true;
            b.Step(dt);
        }
        return false;
    }

    /// <summary>Player on foot at a place: landed ship, the figure so many metres east and north beside it.</summary>
    public static StoryBench OnFoot(string place, double east = 12, double north = 0, uint seed = 12345)
    {
        var p = Places.Get(place);
        return At(Game(seed), p.Body, p.Lat, p.Lon, east, north);
    }

    public static StoryBench At(StoryBench b, string body, double lat, double lon, double east = 12, double north = 0)
    {
        var g = b.G;
        g.SetRef(body);
        var d = MathX.LatLonToDir(lat, lon);
        var r = g.World.Ref.R;
        g.Ship.Pos = d * (r + 3);
        g.View.Pos = g.Ship.Pos;
        g.Ship.Gear = g.Ship.GearTarget = 1;
        b.Step(Dt);
        g.Ship.Pos = g.Ship.Pos.WithLength(r + g.Terrain!.HeightAt(d) + 2.95);
        g.Ship.Quat = MathX.LookQuat(MathX.EastNorth(d).North, d);
        g.Ship.Vel = DVec3.Zero;
        g.Ship.Landed = true;
        g.View.Pos = g.Ship.Pos;
        g.SetMode("eva");
        b.Eva.SetPose(Off(b, east, north), 0);
        b.Step(Dt);
        return b;
    }

    /// <summary>Point on the ground so many metres east and north of the ship.</summary>
    public static DVec3 Off(StoryBench b, double east, double north, double height = 0)
    {
        var up = b.G.Ship.Pos.Normalized();
        var (e, n) = MathX.EastNorth(up);
        var r = b.G.World.Ref.R;
        var d = up.AddScaled(e, east / r).AddScaled(n, north / r).Normalized();
        return d * (r + b.G.Terrain!.HeightAt(d) + height);
    }

    /// <summary>
    /// Share of the frames of so many seconds in which Update and Late of a system allocate nothing. Events, new texts and
    /// markers may allocate, a frame in which nothing happens may not.
    /// </summary>
    public static double FreeFrames(StoryBench b, string system, double seconds, Action? each = null)
    {
        var s = b.G.Get<IGameSystem>(system)!;
        int frames = 0, free = 0;
        b.Tick(seconds, () =>
        {
            each?.Invoke();
            var before = GC.GetAllocatedBytesForCurrentThread();
            s.Update(1e-4);
            s.Late(1e-4);
            if (GC.GetAllocatedBytesForCurrentThread() == before) free++;
            frames++;
            return false;
        });
        return (double)free / frames;
    }

    /// <summary>Turns the view to a true point at once, through the figure, as with the mouse.</summary>
    public static void LookAt(StoryBench b, in DVec3 p)
    {
        var eva = b.Eva;
        var d = (p - (eva.Eye.LengthSq > 0 ? eva.Eye : eva.Pos)).Normalized();
        var up = eva.Pos.Normalized();
        var s = d.Dot(up);
        eva.Fwd = d.AddScaled(up, -s).Normalized();
        eva.Pitch = Math.Asin(Math.Max(-1, Math.Min(1, s)));
    }
}

/// <summary>Ground with any shape, for the tests that need a slope, a sea or a wall. Like the browser version's, by true position.</summary>
internal sealed class ShapedGround(double r, Func<DVec3, double> height, Func<DVec3, double, DVec3>? normal = null, double? sea = null) : ITerrain
{
    public int Pending => 0;
    public int Drawn => 99;
    public bool NearReady => true;
    public double? SeaLevel => sea;
    public double HeightAt(in DVec3 dir) => height(dir);
    public double Altitude(in DVec3 pos) => pos.Length - r - height(pos);
    public DVec3 NormalAt(in DVec3 pos, double eps) => normal?.Invoke(pos, eps) ?? pos.Normalized();
}

/// <summary>The real height field of a world.</summary>
internal sealed class RealGround(string id) : ITerrain
{
    private readonly HeightField _field = new(TerrainTests.Init(id));
    /// <summary>Heights asked for so far.</summary>
    public int Asked;
    public int Pending => 0;
    public int Drawn => 99;
    public bool NearReady => true;
    public double? SeaLevel => _field.SeaLevel;

    public double HeightAt(in DVec3 dir)
    {
        Asked++;
        return _field.Height(dir / dir.Length, 0.3);
    }

    public double Altitude(in DVec3 pos) => pos.Length - _field.R - HeightAt(pos);

    public DVec3 NormalAt(in DVec3 pos, double eps)
    {
        var up = pos.Normalized();
        var (east, north) = MathX.EastNorth(up);
        return up.AddScaled(east, -(H(eps, 0) - H(-eps, 0)) / (2 * eps)).AddScaled(north, -(H(0, eps) - H(0, -eps)) / (2 * eps)).Normalized();

        double H(double a, double b) => HeightAt((up * _field.R).AddScaled(east, a).AddScaled(north, b));
    }
}
