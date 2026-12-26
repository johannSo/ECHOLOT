using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Ui;

/// <summary>Place in the picture in px.</summary>
public readonly record struct MapPoint(double X, double Y);

/// <summary>How a text of the map looks: on a black box, in a certain colour.</summary>
public enum MapInk { Distance, Chosen, Major, Minor, Ship }

/// <summary>What the map is drawn with. Everything is called in the order in which it lies on top of each other.</summary>
public interface IMapCanvas
{
    /// <summary>Opacity of everything that follows, 0…1.</summary>
    double Alpha { set; }
    double Width(string text, double size, bool medium);
    /// <summary>Dotted circle of a distance from the Sun.</summary>
    void Ring(ReadOnlySpan<MapPoint> points);
    /// <summary>An asteroid.</summary>
    void Dot(double x, double y);
    void Orbit(ReadOnlySpan<MapPoint> points, bool chosen, double alpha);
    /// <summary>Dashed curve from the ship to the destination. phase: how far the dashes have moved, in px.</summary>
    void Course(in MapPoint from, in MapPoint bend, in MapPoint to, double phase);
    void Sun(double x, double y, double r);
    /// <summary>Picture of a body; half its side (the rings of Saturn reach beyond the body).</summary>
    void Body(string id, double x, double y, double half);
    /// <summary>Ring around the chosen body.</summary>
    void Choice(double x, double y, double r);
    /// <summary>align: 0 = begins at x, 0.5 = around x, 1 = ends at x.</summary>
    void Label(string text, double x, double y, double size, double align, double width, MapInk ink);
    /// <summary>A listening post stands there.</summary>
    void Post(double x, double y);
    /// <summary>Name of somebody who would like to go somewhere, around x and y. line: where the line down to the body ends; null = no line.</summary>
    void Wish(string name, string color, double x, double y, double width, double? line);
    /// <summary>The bob that shows where the ship is.</summary>
    void Ship(double x, double y);
}

public sealed partial class SystemMap
{
    private const int BeltDots = 900, RingPoints = 90, OrbitParts = 12;
    private static readonly double[] Rings = [5, 10, 20, 30];
    private static readonly LText[] RingNames = [new("5 AE", "5 AU"), new("10 AE", "10 AU"), new("20 AE", "20 AU"), new("30 AE", "30 AU")];

    private record struct Spot(string Id, BodyDef Body, double X, double Y, double Z, double R);

    private readonly record struct Box(double Left, double Top, double Right, double Bottom);

    private readonly float[] _belt = new float[BeltDots * 3];
    private readonly MapPoint[] _points = new MapPoint[Math.Max(RingPoints, OrbitPoints / OrbitParts) + 1];
    private readonly Spot[] _spots = new Spot[16], _named = new Spot[16], _hit = new Spot[16];
    private readonly Box[] _boxes = new Box[40];
    private int _hits, _boxCount;
    private double _radius = 300, _middleX, _middleY, _rem, _clock;

    /// <summary>Asteroids between Mars and Jupiter, always the same ones.</summary>
    private void MakeBelt()
    {
        long seed = 7;
        double Next()
        {
            seed = seed * 16807 % 2147483647;
            return seed / 2147483647.0;
        }
        for (var i = 0; i < BeltDots; i++)
        {
            var a = Next() * 6.283;
            var r = (2.15 + 1.1 * (Next() * 0.5 + Next() * 0.5)) * AU;
            _belt[i * 3] = (float)(Math.Cos(a) * r);
            _belt[i * 3 + 1] = (float)((Next() - 0.5) * r * 0.14);
            _belt[i * 3 + 2] = (float)(Math.Sin(a) * r);
        }
    }

    /// <summary>Moves the camera of the map.</summary>
    /// <param name="panel">Width of the panel on the right.</param>
    public void Tick(double dt, double width, double height, double rem, double panel)
    {
        _clock += dt;
        if (g.Crew is { } crew && _clock >= _wishAt)
        {
            _wishAt = _clock + 0.25;
            _wishes.Clear();
            _wishes.AddRange(CrewWish.Of(crew));
        }
        _rem = rem;
        Yaw = MathX.Damp(Yaw, _yawGoal, 9, dt);
        Tilt = MathX.Damp(Tilt, _tiltGoal, 9, dt);
        Zoom = MathX.Damp(Zoom, _zoomGoal, 9, dt);
        _radius = Math.Min((width - panel) * 0.455, _level.Sun ? height * 0.43 / Math.Max(0.62, Math.Sin(Tilt)) : height * 0.41);
        _middleX = (width - panel) / 2;
        _middleY = height * 0.515;
        if (_old is null) return;
        _oldT += dt / 0.55;
        if (_oldT >= 1) _old = null;
    }

    public void Draw(IMapCanvas canvas)
    {
        _hits = 0;
        if (_old is null)
        {
            Draw(canvas, _level, 1, 1, true);
            return;
        }
        var e = _oldT * _oldT * (3 - 2 * _oldT);
        Draw(canvas, _old, 1 - e, _into ? 1 + e * 2.4 : 1 - e * 0.75, false);
        Draw(canvas, _level, e, _into ? 0.25 + 0.75 * e : 2.6 - 1.6 * e, true);
    }

    /// <summary>True position relative to the middle → picture. The distance is compressed, the direction true. Z = towards the viewer.</summary>
    private DVec3 Project(Level level, in DVec3 p, double k)
    {
        var r = MathX.Hypot(p.X, p.Y, p.Z);
        var q = r > 0 ? level.Squeeze(r) / r * _radius * k * Zoom : 0;
        double x = p.X * q, y = p.Y * q, z = p.Z * q;
        double cosYaw = Math.Cos(Yaw), sinYaw = Math.Sin(Yaw);
        var right = x * cosYaw + z * sinYaw;
        var near = -x * sinYaw + z * cosYaw;
        double sinTilt = Math.Sin(Tilt), cosTilt = Math.Cos(Tilt);
        return new DVec3(_middleX + right, _middleY + near * sinTilt - y * cosTilt, near * cosTilt + y * sinTilt);
    }

    private void Draw(IMapCanvas c, Level level, double alpha, double k, bool live)
    {
        c.Alpha = alpha;
        if (level.Sun) DrawSpace(c, level, k);
        DrawOrbits(c, level, k);
        var count = Place(level, k);
        var ship = ShipSpot(level, k);
        DrawCourse(c, level, count, ship);
        _boxCount = 0;
        for (var i = 0; i < count; i++)
        {
            ref var s = ref _spots[i];
            if (s.Id == "sun") c.Sun(s.X, s.Y, s.R);
            else c.Body(s.Id, s.X, s.Y, s.Id == "saturn" ? s.R * 2.38 : s.R);
            if (live) _hit[_hits++] = s;
            _boxes[_boxCount++] = new Box(s.X - s.R, s.Y - s.R, s.X + s.R, s.Y + s.R);
            if (s.Id == Selected && live) c.Choice(s.X, s.Y, s.R + _rem * 0.38);
        }
        DrawNames(c, count);
        if (_wishes.Count > 0) DrawWishes(c, count, ship);
        if (ship is not { } at) return;
        var y = at.Y - _rem * 0.35;
        c.Ship(at.X, y);
        c.Label("Kormoran", at.X, y - _rem * 2.6, _rem * 0.88, 0.5, c.Width("Kormoran", _rem * 0.88, false), MapInk.Ship);
    }

    private readonly List<CrewWish> _wishes = [];
    private double _wishAt;

    /// <summary>Suggestions of the crew: name above the destination, a line in the colour of the person.</summary>
    private void DrawWishes(IMapCanvas c, int count, MapPoint? ship)
    {
        for (var i = 0; i < _wishes.Count; i++)
        {
            var wish = _wishes[i];
            var at = SpotOf(wish.Body, count);
            if (at < 0) continue;
            ref var spot = ref _spots[at];
            var before = 0;
            for (var j = 0; j < i; j++) if (SpotOf(_wishes[j].Body, count) == at) before++;
            // The ship has its own name above it.
            var free = ship is { } s && MathX.Hypot(s.X - spot.X, s.Y - spot.Y) < _rem * 3 ? _rem * 3 : 0;
            var y = spot.Y - spot.R - _rem * (2.1 + 1.35 * before) - free;
            c.Wish(wish.Who.Name, wish.Who.Color, spot.X, y, c.Width(wish.Who.Name, _rem * 0.88, true), before == 0 ? spot.Y - spot.R - _rem * 0.2 : null);
        }
    }

    /// <summary>The body itself, otherwise the planet it belongs to; −1 = not on this level.</summary>
    private int SpotOf(string body, int count)
    {
        for (var i = 0; i < count; i++) if (_spots[i].Id == body) return i;
        var system = SystemOf(body);
        for (var i = 0; i < count; i++) if (_spots[i].Id == system) return i;
        return -1;
    }

    private void DrawSpace(IMapCanvas c, Level level, double k)
    {
        foreach (var a in Rings)
        {
            for (var i = 0; i <= RingPoints; i++)
            {
                var t = (double)i / RingPoints * 6.2832;
                var p = Project(level, new DVec3(Math.Cos(t) * a * AU, 0, Math.Sin(t) * a * AU), k);
                _points[i] = new MapPoint(p.X, p.Y);
            }
            c.Ring(_points.AsSpan(0, RingPoints + 1));
        }
        for (var i = 0; i < Rings.Length; i++)
        {
            var t = 2.25 + Yaw;
            var p = Project(level, new DVec3(Math.Cos(t) * Rings[i] * AU, 0, Math.Sin(t) * Rings[i] * AU), k);
            string name = RingNames[i];
            c.Label(name, p.X, p.Y, _rem * 0.82, 0.5, c.Width(name, _rem * 0.82, false), MapInk.Distance);
        }
        for (var i = 0; i < _belt.Length; i += 3)
        {
            var p = Project(level, new DVec3(_belt[i], _belt[i + 1], _belt[i + 2]), k);
            c.Dot(p.X, p.Y);
        }
    }

    /// <summary>Bright behind the body and fading: shows in which direction it runs.</summary>
    private void DrawOrbits(IMapCanvas c, Level level, double k)
    {
        const int each = OrbitPoints / OrbitParts;
        foreach (var (id, o) in level.Orbits)
        {
            var chosen = id == Selected;
            var strength = chosen ? 0.95 : id == Hover ? 0.7 : 0.5;
            for (var q = 0; q < OrbitParts; q++)
            {
                for (var i = 0; i <= each; i++)
                {
                    var n = (q * each + i) * 3;
                    var p = Project(level, new DVec3(o[n], o[n + 1], o[n + 2]), k);
                    _points[i] = new MapPoint(p.X, p.Y);
                }
                c.Orbit(_points.AsSpan(0, each + 1), chosen, strength * Math.Pow(1 - (double)q / OrbitParts, 1.5) + (chosen ? 0.2 : 0.09));
            }
        }
    }

    /// <summary>Fills _spots with the bodies of a level, the farthest first. Returns their number.</summary>
    private int Place(Level level, double k)
    {
        var w = g.World;
        var center = w.InertialPos(level.Id);
        var count = 0;
        foreach (var b in level.Bodies)
        {
            var p = Project(level, w.InertialPos(b.Id) - center, k);
            var r = b.Id == level.Id
                ? _radius * level.Disc * (level.Sun ? 0.62 : 1) * Math.Min(k, 1.4) * Math.Sqrt(Zoom)
                : _rem * MathX.Clamp(0.42 + 0.3 * Math.Log10(b.R / (level.Sun ? 1.2e6 : 1.5e5)), 0.26, 1.15) * Math.Min(1.6, Math.Sqrt(k * Zoom));
            var spot = new Spot(b.Id, b, p.X, p.Y, p.Z, r);
            var i = count++;
            for (; i > 0 && _spots[i - 1].Z > spot.Z; i--) _spots[i] = _spots[i - 1];
            _spots[i] = spot;
        }
        return count;
    }

    /// <summary>Where the ship is; beside a planet it is moved out of the disc. Null = not on this level.</summary>
    private MapPoint? ShipSpot(Level level, double k)
    {
        var here = g.World.Ref.Id;
        if (!level.Sun && !Array.Exists(level.Bodies, b => b.Id == here)) return null;
        var p = _ship - g.World.InertialPos(level.Id);
        var far = p.Length;
        var edge = level.Disc * 1.35;
        if (!level.Sun && level.Squeeze(far) < edge)
        {
            double low = far, high = far * 1e4;
            for (var i = 0; i < 40; i++)
            {
                var middle = Math.Sqrt(low * high);
                if (level.Squeeze(middle) < edge) low = middle;
                else high = middle;
            }
            p *= high / far;
        }
        var o = Project(level, p, k);
        return new MapPoint(o.X, o.Y);
    }

    private void DrawCourse(IMapCanvas c, Level level, int count, MapPoint? ship)
    {
        var here = g.World.Ref.Id;
        if (ship is not { } from || Selected == here || (level.Sun && SystemOf(here) == Selected)) return;
        for (var i = 0; i < count; i++)
        {
            ref var to = ref _spots[i];
            if (to.Id != Selected) continue;
            var bend = new MapPoint((from.X + to.X) / 2 + (to.Y - from.Y) * 0.16, (from.Y + to.Y) / 2 - (to.X - from.X) * 0.16);
            c.Course(from, bend, new MapPoint(to.X, to.Y), _clock * 1000 / 60 % (_rem * 0.6));
        }
    }

    // ---------- Names ----------

    /// <summary>The chosen one first, then planets, then the larger ones; what finds no room beside the others is left out.</summary>
    private void DrawNames(IMapCanvas c, int count)
    {
        for (var n = 0; n < count; n++)
        {
            var spot = _spots[n];
            var i = n;
            for (; i > 0 && Before(spot, _named[i - 1]); i--) _named[i] = _named[i - 1];
            _named[i] = spot;
        }
        for (var n = 0; n < count; n++) DrawName(c, _named[n]);
    }

    private bool Before(in Spot a, in Spot b)
    {
        bool aChosen = a.Id == Selected, bChosen = b.Id == Selected;
        if (aChosen != bChosen) return aChosen;
        if (a.Body.Major != b.Body.Major) return a.Body.Major;
        return a.R > b.R;
    }

    private void DrawName(IMapCanvas c, in Spot s)
    {
        var size = _rem * 0.98;
        string name = s.Body.Name;
        var chosen = s.Id == Selected || s.Id == Hover;
        var width = c.Width(name, size, chosen);
        var beside = (s.Id == "saturn" ? s.R * 2 : s.R) + _rem * 0.55;
        var half = size * 0.62;
        for (var way = 0; way < 4; way++)
        {
            var (x, y, align) = way switch
            {
                0 => (s.X + beside, s.Y, 0.0),
                1 => (s.X - beside, s.Y, 1.0),
                2 => (s.X, s.Y + s.R + _rem * 0.95, 0.5),
                _ => (s.X, s.Y - s.R - _rem * 0.95, 0.5),
            };
            var left = x - width * align;
            var box = new Box(left - 2, y - half, left + width + 2, y + half);
            // The last way is good enough for the chosen one, whatever is there.
            if (!Free(box) && !(chosen && way == 3)) continue;
            _boxes[_boxCount++] = box;
            c.Label(name, x, y, size, align, width, chosen ? MapInk.Chosen : s.Body.Major ? MapInk.Major : MapInk.Minor);
            if (_sources.HasPost(s.Id)) c.Post(way == 1 ? left - _rem * 0.5 : left + width + _rem * 0.5, y);
            return;
        }
    }

    private bool Free(in Box a)
    {
        for (var i = 0; i < _boxCount; i++)
        {
            ref var b = ref _boxes[i];
            if (a.Left < b.Right && a.Right > b.Left && a.Top < b.Bottom && a.Bottom > b.Top) return false;
        }
        return true;
    }
}
