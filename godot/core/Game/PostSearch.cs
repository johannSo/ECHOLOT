using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Game;

/// <summary>
/// The search of src/game/posts.ts for a good place (spot): level, free, within reach on foot, not at the ship, not where the
/// story lands, not in methane. The same question gets the same answer; it may be asked every frame.
/// </summary>
internal sealed class PostSearch(GameCore g, PostGround ground)
{
    private sealed class Answer
    {
        public required string Body;
        public required int Seed;
        public required double Near, Far;
        public required DVec3 Center;
        public DVec3 Ship;
        /// <summary>Number of colliders of the places when it was found.</summary>
        public int Colliders;
        public DVec3? Place;
    }

    private readonly List<Answer> _answers = [];

    private ITerrain Terrain => g.Ground!;

    public void Forget() => _answers.Clear();

    public DVec3? Spot(in DVec3 center, int seed, double near, double far)
    {
        if (g.Ground is null) return null;
        var n = (g.Get<Eva>("eva")?.Colliders.Count ?? 0) - ground.Mine.Count;
        var ship = g.Ship.Landed ? g.Ship.Pos : DVec3.Zero;
        var known = Find(center, seed, near, far);
        if (known is not null && known.Colliders == n && known.Ship.DistanceToSq(ship) < 1) return known.Place;
        ground.Gather(center, far * 1.6 + 6);
        // More of the place has been loaded, or the ship has moved: what is still good stays.
        if (known?.Place is { } old)
        {
            known.Colliders = n;
            known.Ship = ship;
            if (StillGood(old)) return old;
        }
        var found = Search(center, seed, near, far);
        if (known is null)
        {
            _answers.Insert(0, known = new Answer { Body = g.World.Ref.Id, Seed = seed, Near = near, Far = far, Center = center });
            if (_answers.Count > 6) _answers.RemoveAt(6);
        }
        known.Colliders = n;
        known.Ship = ship;
        return known.Place = found;
    }

    private Answer? Find(in DVec3 center, int seed, double near, double far)
    {
        foreach (var a in _answers)
        {
            if (a.Body == g.World.Ref.Id && a.Seed == seed && a.Near == near && a.Far == far && a.Center.DistanceToSq(center) < 4) return a;
        }
        return null;
    }

    private bool StillGood(in DVec3 old)
    {
        var p = old;
        if (ground.KeepOff(p) is not null || AtLanding(p)) return false;
        ground.Check(ref p, "mast", Math.Max(old.Length - g.World.Ref.R, Terrain.HeightAt(old)) + 2.4);
        return ground.Bad < 1.6 && ground.Blocked(p, "mast", null, false) is null;
    }

    /// <summary>Within a landing place of the story?</summary>
    private bool AtLanding(in DVec3 p)
    {
        foreach (var place in Places.All)
        {
            if (place.Body == g.World.Ref.Id && PostRules.Flat(Landing(place, p.Length), p) < PostRules.Ship) return true;
        }
        return g.Get<Flight>("flight")?.Auto?.Target is { } target && PostRules.Flat(target, p) < PostRules.Ship;
    }

    private DVec3 Landing(Place place, double radius)
    {
        if (g.Get<ISites>("sites")?.Site(place.Id)?.Anchor("landing") is { } anchor) return anchor;
        var up = MathX.LatLonToDir(place.Lat, place.Lon);
        var north = PostRules.LandingNorth(place.Id);
        return north == 0 ? up * radius : (up * radius).AddScaled(MathX.EastNorth(up).North, north);
    }

    private DVec3? Search(in DVec3 center, int seed, double near, double far)
    {
        var r = g.World.Ref.R;
        var up = center.Normalized();
        var (east, north) = MathX.EastNorth(up);
        var start = ground.Floor(center, Math.Max(center.Length - r, Terrain.HeightAt(center)) + 2.4);
        var sea = Terrain.SeaLevel;
        DVec3? best = null;
        var score = double.PositiveInfinity;
        var first = seed * 1.7 + 0.6;
        for (var turn = 0; turn < 3 && best is null; turn++)
        {
            var reach = turn == 2 ? far * 1.6 : far;
            var tries = turn == 2 ? 220 : 110;
            var soft = turn switch { 0 => 1, 1 => 1.6, _ => 2.6 };
            for (var i = 0; i < tries && score > 0.2; i++)
            {
                var d = Math.Sqrt(near * near + (reach * reach - near * near) * ((i * 0.618034 + 0.37) % 1));
                var a = first + i * 2.399963;
                double x = Math.Cos(a) * d, z = Math.Sin(a) * d;
                var p = (up * r).AddScaled(east, x).AddScaled(north, z);
                if (ground.KeepOff(p) is not null || AtLanding(p)) continue;
                var h = ground.Floor(p, start + d * 0.35 + 2.4);
                ground.Check(ref p, "mast", h + 1.2);
                if (ground.Bad > soft) continue;
                var value = ground.Bad + Math.Abs(d - (near + reach) / 2) * 0.008 - MathX.Clamp((h - start) / d, -0.1, 0.1) * 2;
                if (value >= score) continue;
                if (sea is { } level && ground.Wet(p, h, east, north, level)) continue;
                if (ground.Blocked(p, "mast", null, false) is not null) continue;
                var (steep, last) = WayThere(up, east * x, north * z, d, start, sea);
                if (steep > 0.62 || Math.Abs(last - (p.Length - r)) > 0.6)
                {
                    if (turn < 2 || steep > 1.2) continue;
                    value += steep;
                }
                if (value < score && WallBefore(center, up, p)) value += 0.6;
                if (value >= score) continue;
                score = value;
                best = p;
            }
        }
        return best;
    }

    /// <summary>
    /// The way to a point d metres off (east + north): its steepest step, and the height at its end. No step, no abyss, no
    /// methane.
    /// </summary>
    private (double Steep, double Last) WayThere(in DVec3 up, in DVec3 east, in DVec3 north, double d, double start, double? sea)
    {
        double last = start, steep = 0;
        var m = (int)Math.Ceiling(d / 1.5);
        for (var j = 1; j <= m; j++)
        {
            var y = ground.Floor((up * g.World.Ref.R).AddScaled(east, (double)j / m).AddScaled(north, (double)j / m), last + 2);
            steep = Math.Max(steep, Math.Abs(y - last) * m / d);
            if (y < sea) steep = 9;
            last = y;
        }
        return (steep, last);
    }

    private bool WallBefore(in DVec3 center, in DVec3 up, in DVec3 p)
    {
        if (!ground.Crowded) return false;
        var way = p - center;
        var l = way.Length;
        return ground.Hit(center.AddScaled(up, 1.2), way / l, l);
    }
}
