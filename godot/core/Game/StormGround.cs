using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>All numbers of the storm (STORM in src/game/storm.ts) in s, m and m/s.</summary>
public static class StormRules
{
    /// <summary>Until the front is there, and how long it takes to pass.</summary>
    public const double Wait = 40, Pass = 12;
    /// <summary>Once all three anchors hold, the clock runs so much faster until only Soon seconds are left.</summary>
    public const double Haste = 6, Soon = 4;
    /// <summary>Speed of the front, and wind at the ground.</summary>
    public const double Speed = 22, Wind = 11;
    /// <summary>Distance of the anchors from the mast.</summary>
    public const double Ring = 12;
    /// <summary>Time after the arrival when it creaks, and when it gives way.</summary>
    public const double Creak = 0.5, Yield = 3.4;
    /// <summary>Time it takes to stand up again.</summary>
    public const double Raise = 1.8;
    /// <summary>Length of the mast (node a_spitze of props/horchposten.glb), and height of the ropes at it.</summary>
    public const double Tip = 5.1, Eye = 4.4;
    /// <summary>Push on the figure in m/s².</summary>
    public const double Push = 1.5;
    public const double Gravity = 1.35;
}

/// <summary>The part of src/game/storm.ts that reads the terrain: where the wind comes from, and where the anchors go.</summary>
internal static class StormGround
{
    private const int Steps = 36;
    private static readonly double[] SeaRings = [40, 90, 180, 320];
    private static readonly double[] Rings = [0, -0.8, 0.8];
    private static readonly double[] WetRings = [4, 8];

    /// <summary>True horizontal direction the wind blows to.</summary>
    public static DVec3 WindFrom(GameCore g, in DVec3 mast)
    {
        var up = mast.Normalized();
        var (east, north) = MathX.EastNorth(up);
        var o = DVec3.Zero;
        if (g.Ground is { SeaLevel: { } sea } terrain)
        {
            foreach (var r in SeaRings)
            {
                for (var i = 0; i < 24; i++)
                {
                    var a = i / 24.0 * Math.PI * 2;
                    var d = (east * Math.Cos(a)).AddScaled(north, Math.Sin(a));
                    if (terrain.HeightAt((up * g.World.Ref.R).AddScaled(d, r).Normalized()) < sea - 0.05) o -= d;
                }
            }
        }
        if (o.LengthSq < 4)
        {
            o = g.Ship.Pos - mast;
            o = o.AddScaled(up, -o.Dot(up));
            if (o.LengthSq is < 1 or > 1e6) o = -north;
        }
        return o.Normalized();
    }

    /// <summary>
    /// Three places about 12 m around the mast: level, dry, free of blocks, not at the ship, as evenly spread as possible and
    /// one of them against the wind.
    /// </summary>
    public static DVec3[] AnchorSpots(GameCore g, DVec3 mast, in DVec3 wind)
    {
        var terrain = g.Ground;
        var r = g.World.Ref.R;
        var up = mast.Normalized();
        var (east, north) = MathX.EastNorth(up);
        var middle = terrain?.HeightAt(up) ?? 0;
        var spots = new DVec3[Steps];
        var costs = new double[Steps];
        for (var i = 0; i < Steps; i++)
        {
            costs[i] = 1e9;
            var a = (double)i / Steps * Math.PI * 2;
            foreach (var d in Rings)
            {
                var p = At(a, StormRules.Ring + d);
                var cost = Cost(p, a, d);
                if (cost >= costs[i]) continue;
                costs[i] = cost;
                spots[i] = p;
            }
        }

        int[] best = [0, 12, 24];
        var least = 1e9;
        for (var first = 0; first < 12; first++)
        {
            var pick = new int[3];
            double sum = 0, against = double.NegativeInfinity;
            for (var k = 0; k < 3; k++)
            {
                var (index, cost) = Near(first + k * 12);
                pick[k] = index;
                sum += cost;
                against = Math.Max(against, -(spots[index] - mast).Normalized().Dot(wind));
            }
            sum += 0.8 * (1 - against);
            if (sum >= least) continue;
            least = sum;
            best = pick;
        }
        return [.. best.Select(i => spots[i])];

        DVec3 At(double a, double distance)
        {
            var dir = (up * r).AddScaled(east, Math.Sin(a) * distance).AddScaled(north, Math.Cos(a) * distance).Normalized();
            return dir * (r + (terrain?.HeightAt(dir) ?? 0));
        }

        double Cost(in DVec3 p, double a, double d)
        {
            var h = p.Length - r;
            var cost = Math.Abs(d) * 0.12;
            if (terrain?.SeaLevel is { } sea)
            {
                cost += 60 * MathX.Smoothstep(sea + 0.3, sea + 0.1, h);
                foreach (var q in WetRings) if (At(a, q).Length - r < sea + 0.05) cost += 8;
            }
            if (terrain is not null)
            {
                cost += 40 * MathX.Smoothstep(0.94, 0.9, terrain.NormalAt(p, 0.7).Dot(up)) + 0.15 * Math.Abs(h - middle)
                    + 20 * MathX.Smoothstep(3.2, 4.5, Math.Abs(h - middle));
            }
            if (g.Ship.Landed)
            {
                var s = p.DistanceTo(g.Ship.Pos);
                cost += 50 * MathX.Smoothstep(11.5, 9.5, s) + MathX.Smoothstep(16, 11, s);
            }
            if (BigRock(g, p)) cost += 6;
            if (g.Get<ISites>("sites")?.Site("ligeia")?.Call("free", p, 0.5) is false) cost += 6;
            return cost;
        }

        // The cheapest of seven neighbours.
        (int Index, double Cost) Near(int i)
        {
            var index = 0;
            var cost = 1e9;
            for (var o = -3; o <= 3; o++)
            {
                var j = (i + o + Steps) % Steps;
                var c = costs[j] + 0.09 * o * o;
                if (c < cost) (index, cost) = (j, c);
            }
            return (index, cost);
        }
    }

    private static bool BigRock(GameCore g, in DVec3 p)
    {
        if (g.Get<IRocks>("rocks")?.Nearest(p, 1.1) is not { } rocks) return false;
        for (var i = 0; i < rocks.Count; i++) if (rocks[i].R > 0.22) return true;
        return false;
    }
}
