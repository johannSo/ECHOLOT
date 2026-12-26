using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Ui;

public enum MarkerEdge { None, Left, Right, Top, Bottom }

/// <summary>One marker as it has to be drawn. The same object lives as long as the marker does.</summary>
public sealed class MarkerView
{
    internal double SmoothUp = double.NaN;
    internal int SeenAt;
    internal readonly Tag Tag = new();
    internal bool Tagged;
    /// <summary>With a crew: the label hangs below the point. Null for markers that are not asked.</summary>
    internal bool? Beneath;

    /// <summary>"m:" and the id for a marker of the game, "b:" and the body, or "p:nav" for the destination.</summary>
    public string Key { get; internal init; } = "";
    /// <summary>
    /// "goal", "ship", "poi", "life", "target", "body" (a planet or moon with a ring around it) or "gauge" (ring on a prospector
    /// that fills up, without label and plumb line; at the edge of the picture arrow and label instead) or "crew" (set by a player).
    /// </summary>
    public string Kind { get; internal set; } = "";
    public string Name { get; internal set; } = "";
    public TextCell Distance { get; } = new();
    /// <summary>A body that is the destination.</summary>
    public bool Target { get; internal set; }
    /// <summary>Place in pixels from the upper left corner of the picture.</summary>
    public double X { get; internal set; }
    public double Y { get; internal set; }
    /// <summary>0…1 in steps of 0.05; 0 = not to be drawn.</summary>
    public double Opacity { get; internal set; }
    /// <summary>Outside the picture and held at this edge, with an arrow in the direction Turn (rad, clockwise from the right).</summary>
    public MarkerEdge Edge { get; internal set; }
    public double Turn { get; internal set; }
    /// <summary>With <see cref="Below"/> the label hangs under the point instead of standing above it.</summary>
    public bool Below { get; internal set; }
    /// <summary>Kind "crew": "#rrggbb".</summary>
    public string? Color { get; internal set; }
    /// <summary>So much further up the label stands (px), because of another one.</summary>
    public double Up { get; internal set; }
    /// <summary>Radius of the ring around a body or of a gauge in px.</summary>
    public double Radius { get; internal set; }
    /// <summary>Gauge: how full the ring is, 0…1 in steps of 0.01.</summary>
    public double Fill { get; internal set; }
    /// <summary>Gauge: the ring is shown, because the beam works now; the pips above it always are.</summary>
    public bool Open { get; internal set; }
    /// <summary>Gauge: hits that are needed, and how many of them have been made.</summary>
    public int Pips { get; internal set; }
    public int PipsOn { get; internal set; }
    /// <summary>Gauge: with a crew its name stands above the pips.</summary>
    public bool Titled { get; internal set; }
    /// <summary>Without its label.</summary>
    public bool Quiet { get; internal set; }
}

/// <summary>
/// Port of src/ui/markers.ts: markers in the world. A plumb line leads from the label to the point; outside the picture
/// they are held at its edge. Planets and moons carry name and distance.
/// </summary>
/// <remarks>The Godot side draws <see cref="Views"/> and the ring of the direction of flight (<see cref="ProgradeOn"/>).</remarks>
public sealed partial class Markers
{
    private const int SlowEvery = 6;

    private readonly GameCore g;
    private readonly HudSources _sources;
    private readonly List<(string Id, MarkerDef Def)> _defs = [];
    private readonly List<MarkerView> _views = [];
    private readonly List<(BodyDef Body, double D)> _near = [];
    private readonly List<Tag> _tags = [];
    private readonly TagStack _stack = new();
    private readonly (double X, double Y)[] _taken = new (double, double)[8];
    private readonly Dictionary<string, string> _bodyKeys = Bodies.All.ToDictionary(b => b.Id, b => "b:" + b.Id);
    private TravelTarget? _destination;
    private int _frame;
    private double _width = 1280, _height = 720, _rem = 16, _scale;
    private DQuat _toCamera;
    private bool _talking, _listener, _duel;

    public Markers(GameCore game, HudSources sources)
    {
        g = game;
        _sources = sources;
        g.Events.On<CruiseStart>("cruiseStart", t => _destination = new TravelTarget(t.Body, t.Place));
        g.Events.On<TravelTarget>("travel", t => _destination = t);
    }

    public IReadOnlyList<MarkerView> Views => _views;
    /// <summary>What has been set with Set, in that order.</summary>
    public IEnumerable<MarkerDef> Defs => _defs.Select(d => d.Def);
    /// <summary>Counts up when a view appears or goes for good.</summary>
    public int ListVersion { get; private set; }

    /// <summary>The ring that shows where the ship is flying, in the outside view.</summary>
    public bool ProgradeOn { get; private set; }
    public double ProgradeX { get; private set; }
    public double ProgradeY { get; private set; }

    public void Set(string id, MarkerDef? marker)
    {
        var i = _defs.FindIndex(d => d.Id == id);
        if (marker is null)
        {
            if (i < 0) return;
            _defs.RemoveAt(i);
            Drop("m:" + id);
        }
        else if (i >= 0)
        {
            // Another kind looks different: begin anew. The browser version kept the old look here.
            if (_defs[i].Def.Kind != marker.Kind) Drop("m:" + id);
            _defs[i] = (id, marker);
        }
        else _defs.Add((id, marker));
    }

    /// <summary>Somebody else has set a marker of this kind.</summary>
    public bool Has(string kind)
    {
        foreach (var (id, def) in _defs) if (def.Kind == kind && !id.StartsWith("ui:", StringComparison.Ordinal)) return true;
        return false;
    }

    private bool HasId(string id)
    {
        foreach (var d in _defs) if (d.Id == id) return true;
        return false;
    }

    private MarkerView? Find(string key)
    {
        foreach (var v in _views) if (v.Key == key) return v;
        return null;
    }

    private void Drop(string key)
    {
        for (var i = 0; i < _views.Count; i++)
        {
            if (_views[i].Key != key) continue;
            _views[i].Opacity = 0;
            _views.RemoveAt(i);
            ListVersion++;
            return;
        }
    }

    /// <summary>The view for a key, new if necessary.</summary>
    private MarkerView View(string key, string kind, string name, out bool fresh)
    {
        var v = Find(key);
        fresh = v is null;
        if (v is null)
        {
            v = new MarkerView { Key = key, Kind = kind };
            _views.Add(v);
            ListVersion++;
        }
        v.SeenAt = _frame;
        v.Name = name;
        return v;
    }

    /// <summary>True position to picture, in px from its middle; Z = depth, greater than 0 in front of the camera.</summary>
    private DVec3 Project(in DVec3 p)
    {
        var v = (p - g.View.Pos).Rotate(_toCamera);
        var z = -v.Z;
        if (z <= 0) return new DVec3(v.X * 1e3, -v.Y * 1e3, z);
        var k = _scale / Math.Max(z, 1e-9);
        return new DVec3(v.X * k, -v.Y * k, z);
    }

    /// <summary>The reference body stands between camera and point.</summary>
    private bool Hidden(in DVec3 p, string? own)
    {
        var body = g.World.Ref;
        if (own == body.Id || body.Id == "sun") return false;
        var c = g.View.Pos;
        var r = body.R * 0.998;
        var d = p - c;
        var l = d.Length;
        d = d / l;
        var t = -c.Dot(d);
        return t > 0 && t < l && c.AddScaled(d, t).LengthSq < r * r;
    }

    private void Put(MarkerView v, double x, double y, double opacity, bool edge, bool inFront, bool mute = false)
    {
        double w = _width, h = _height, r = _rem, mx = r * 2.2, my = r * 2.4;
        var side = MarkerEdge.None;
        if (edge && (!inFront || Math.Abs(x) > w / 2 - mx || Math.Abs(y) > h / 2 - my))
        {
            var k = Math.Min((w / 2 - mx) / Math.Max(1e-6, Math.Abs(x)), (h / 2 - my) / Math.Max(1e-6, Math.Abs(y)));
            v.Turn = Math.Atan2(y, x);
            x *= k;
            y *= k;
            // Room for the instruments below, also above the subtitle, and for objective and notes above.
            if (y > h / 2 - r * 13.5 && (Math.Abs(x) > w * 0.2 || _talking)) y = h / 2 - r * 13.5;
            if (y < r * 8 - h / 2 && x < r * 25 - w / 2) y = r * 8 - h / 2;
            if (y < r * 8 - h / 2 && x > w / 2 - r * 22) y = r * 8 - h / 2;
            if (g.Crew is not null) Dodge(ref x, ref y);
            // Below the display of the Listener.
            else if (_listener && x > w / 2 - r * 20 && y > h * -0.16 - r * 2.2 && y < h * -0.16 + r * 8.2) y = h * -0.16 + r * 8.2;
            var horizontal = Math.Abs(x) >= w / 2 - mx - 2 || Math.Abs(y) < h / 2 - my - 2;
            side = horizontal ? x > 0 ? MarkerEdge.Right : MarkerEdge.Left : y > 0 ? MarkerEdge.Bottom : MarkerEdge.Top;
        }
        v.Edge = side;
        v.X = x + w / 2;
        v.Y = y + h / 2;
        v.Quiet = mute || (y < r * 7.5 - h / 2 && x < r * 25 - w / 2) || (List is { } list
            ? v.Beneath is null && side == MarkerEdge.None && x > list.Left - r * 8 && y < list.Bottom + r * 0.6
            : y < r * 7.5 - h / 2 && x > w / 2 - r * 21);
        // During a fight it would lie below the prompts; the way to the ship stands on the right.
        if (_duel && v.Kind == "ship" && side != MarkerEdge.None) opacity = 0;
        v.Opacity = MathX.Round(opacity * 20) / 20;
    }


    /// <summary>Once per frame, when the camera is fixed. Sizes in px.</summary>
    public void Update(double width, double height, double rem, bool talking)
    {
        _frame++;
        (_width, _height, _rem, _talking) = (width, height, rem, talking);
        _listener = _sources.Listener?.Shown() == true;
        _duel = g.Mode == "eva" && g.Get<Scan>("scan")?.Fight == true;
        _toCamera = g.View.Quat.Inverse();
        _scale = height / Math.Tan(g.View.Fov * Math.PI / 360) / 2;
        var slow = _frame % SlowEvery == 0;
        var use = g.Mode == "eva" ? _sources.Using?.Invoke() : null;
        _tags.Clear();
        var crew = g.Crew is not null;
        if (crew) BeginCrew();
        foreach (var (id, m) in _defs) Story(id, m, use, slow);
        if (crew) HideDoubles();
        _stack.Arrange(_tags, _rem * 0.4, -_height / 2, _rem * 12, crew ? Names : null);
        foreach (var v in _views)
        {
            if (!v.Tagged) continue;
            v.SmoothUp = double.IsNaN(v.SmoothUp) ? v.Tag.Up : v.SmoothUp + (v.Tag.Up - v.SmoothUp) * 0.3;
            v.Up = MathX.Round(v.SmoothUp);
        }
        if (crew) SpreadEdges();
        SkyBodies(slow);
        NavPlace();
        Prograde();
        if (_frame % 40 == 0) DropOld();
    }

    private void Story(string id, MarkerDef m, in DVec3? use, bool slow)
    {
        MarkerView? v = null;
        foreach (var known in _views) if (known.Key.Length == id.Length + 2 && known.Key[0] == 'm' && known.Key.AsSpan(2).SequenceEqual(id)) v = known;
        if (v is not null) v.Tagged = false;
        if (m.Pos() is not { } p)
        {
            if (v is not null) v.Opacity = 0;
            return;
        }
        v = View(v?.Key ?? "m:" + id, m.Kind, m.Text, out var fresh);
        var d = (p - g.View.Pos).Length;
        if (slow || fresh) SetDistance(v, m.Bare ? null : d);
        if (m.Gauge is { } gauge) SetGauge(v, gauge(), d);
        // The key in front of a thing already names it.
        var mute = use is { } thing && thing.DistanceToSq(p) < 0.5;
        v.Color = m.Color;
        var s = Project(p);
        var low = g.Crew is null ? 0 : Beneath(v, m, s);
        var opacity = (m.MinDist > 0 ? MathX.Smoothstep(m.MinDist * 0.7, m.MinDist * 1.25, d) : 1) * (Hidden(p, null) ? 0.45 : 1);
        if (m.Kind == "poi") opacity *= MathX.Smoothstep(2500, 1200, d);
        Put(v, s.X, s.Y, opacity, m.AtEdge, s.Z > 0, mute);
        if (v.Below) v.Up = low;
        else if (v.Opacity > 0 && v.Edge == MarkerEdge.None && !v.Quiet && m.Gauge is null && s.Z > 0)
        {
            var t = v.Tag;
            (t.X, t.Y) = (s.X, s.Y);
            t.W = _rem * Math.Max(3, m.Text.Length * 0.5);
            t.H = _rem * (m.Bare ? 1.25 : 2.35);
            t.Gap = _rem * 3.1;
            v.Tagged = true;
            _tags.Add(t);
        }
        else
        {
            v.SmoothUp = 0;
            v.Up = 0;
        }
    }

    private void SetGauge(MarkerView v, in MarkerGauge gauge, double d)
    {
        v.Radius = MathX.Round(Math.Max(_rem * 1.5, Math.Min(_height * 0.2, gauge.R / Math.Max(d, 0.3) * _scale)));
        v.Fill = MathX.Round(gauge.P * 100) / 100;
        v.Open = gauge.On;
        v.Titled = g.Crew is not null;
        (v.Pips, v.PipsOn) = (gauge.Of, gauge.N);
    }

    private static void SetDistance(MarkerView v, double? d)
    {
        var w = new CharWriter(stackalloc char[64]);
        if (d is { } metres) Fmt.DistUnit(ref w, metres);
        v.Distance.Set(w.Text);
    }

    /// <summary>Clear view of the sky: no names on bodies below dense haze.</summary>
    private double Clear()
    {
        var alt = g.Ship.Alt;
        var haze = g.World.Ref.Id switch
        {
            "titan" => MathX.Smoothstep(1.2e5, 3.5e5, alt),
            "venus" => MathX.Smoothstep(6.6e4, 9e4, alt),
            _ => 1,
        };
        return MathX.Smoothstep(3e4, 4e5, g.Get<IClouds>("clouds")?.Visibility ?? 1e6) * haze;
    }

    private TravelTarget? Nav => _sources.Nav?.Invoke() ?? _destination;

    /// <summary>Names of bodies count: in flight, but not during the fight with the ice.</summary>
    private bool Flying => g.Mode == "flight" && !g.Ship.Landed && g.Get<IIce>("ice")?.State != "läuft";

    private bool IsNear(string id)
    {
        foreach (var n in _near) if (n.Body.Id == id) return true;
        return false;
    }

    private void FindNear(TravelTarget? nav)
    {
        _near.Clear();
        if (!Flying) return;
        var here = g.World.Ref;
        if (g.Ship.Alt > 6000)
        {
            // By index: the enumerator of an interface would be allocated.
            for (var i = 0; i < Bodies.All.Count; i++)
            {
                var b = Bodies.All[i];
                var d = (g.World.BodyPos(b.Id) - g.View.Pos).Length;
                if (b.Id == here.Id)
                {
                    if (d > b.R * 9) AddNear(b, 0);
                    continue;
                }
                var kin = b.Parent == here.Id || b.Id == here.Parent || (b.Parent == here.Parent && b.Parent != "sun");
                if (kin ? b.Major || d < 3e8 : b.Parent == "sun" && b.Major) AddNear(b, kin ? d : d * 4);
            }
            if (_near.Count > 6) _near.RemoveRange(6, _near.Count - 6);
        }
        if (nav is not null && nav.Body != here.Id && !IsNear(nav.Body)) _near.Add((Bodies.Get(nav.Body), 0));
    }

    /// <summary>Keeps the list sorted by distance, equal ones in the order they came.</summary>
    private void AddNear(BodyDef body, double d)
    {
        var i = _near.Count;
        while (i > 0 && _near[i - 1].D > d) i--;
        _near.Insert(i, (body, d));
    }

    private void SkyBodies(bool slow)
    {
        var nav = Nav;
        if (slow || _near.Count == 0) FindNear(nav);
        // A marker of the story already carries this name.
        foreach (var (_, m) in _defs)
        {
            for (var i = 0; i < _near.Count; i++)
            {
                if ((string)_near[i].Body.Name != m.Text) continue;
                _near.RemoveAt(i);
                break;
            }
        }
        var clear = Clear();
        var used = 0;
        foreach (var (b, _) in _near)
        {
            var p = g.World.BodyPos(b.Id);
            var d = (p - g.View.Pos).Length;
            var target = nav?.Body == b.Id;
            var v = View(_bodyKeys[b.Id], "body", b.Name, out var fresh);
            v.Target = target;
            if (slow || fresh) SetDistance(v, d - b.R);
            var ring = Math.Max(_rem * 0.42, b.R / d * _scale + 4);
            var s = Project(p);
            v.Radius = MathX.Round(Math.Min(ring, _height * 0.4));
            var hidden = Hidden(p, b.Id);
            // Of names that would cover each other only the nearer one is shown.
            var cover = b.Id == "sun" && !target;
            if (s.Z > 0 && !hidden)
            {
                for (var i = 0; i < used && !target; i++)
                {
                    if (Math.Abs(_taken[i].X - s.X) < _rem * 7.5 && Math.Abs(_taken[i].Y - s.Y) < _rem * 2.6) cover = true;
                }
                if (!cover && used < _taken.Length) _taken[used++] = (s.X, s.Y);
            }
            var opacity = 0.0;
            if (!cover && (!hidden || target))
            {
                var middle = MathX.Hypot(s.X, s.Y) / _height;
                var shown = target ? hidden ? 0.5 : 1 : s.Z > 0 ? 0.35 + 0.65 * MathX.Smoothstep(0.55, 0.12, middle) : 0;
                opacity = clear * shown * MathX.Smoothstep(_height * 0.42, _height * 0.22, ring);
            }
            Put(v, s.X, s.Y, opacity, target, s.Z > 0);
        }
        foreach (var v in _views) if (v.Key[0] == 'b' && v.SeenAt != _frame) v.Opacity = 0;
    }

    /// <summary>Place of the destination, as long as the story sets no marker of its own.</summary>
    private void NavPlace()
    {
        var here = g.World.Ref;
        var place = Nav?.Place is { } id ? Places.Find(id) : null;
        if (place is null || !Flying || place.Body != here.Id || HasId("goal") || g.Ship.Alt <= 300)
        {
            Drop("p:nav");
            return;
        }
        var dir = MathX.LatLonToDir(place.Lat, place.Lon);
        var ground = g.Ship.Alt < 5e4 && g.Ground is { } terrain ? terrain.HeightAt(dir) : 0;
        var p = dir * (here.R + ground);
        var v = View("p:nav", "target", place.Name, out _);
        SetDistance(v, (p - g.View.Pos).Length);
        var s = Project(p);
        Put(v, s.X, s.Y, Hidden(p, null) ? 0.45 : 1, true, s.Z > 0);
    }

    private void Prograde()
    {
        var ship = g.Ship;
        ProgradeOn = false;
        if (g.Mode != "flight" || ship.Speed <= 2 || ship.Landed || g.Get<Flight>("flight")?.Cam != "chase") return;
        var p = Project(ship.Pos + ship.Vel.WithLength(1e5));
        ProgradeOn = p.Z > 0 && Math.Abs(p.X) < _width / 2 && Math.Abs(p.Y) < _height / 2;
        if (!ProgradeOn) return;
        ProgradeX = p.X + _width / 2;
        ProgradeY = p.Y + _height / 2;
    }

    private void DropOld()
    {
        for (var i = _views.Count - 1; i >= 0; i--)
        {
            if (_views[i].Key[0] != 'b' || _frame - _views[i].SeenAt <= 40) continue;
            _views.RemoveAt(i);
            ListVersion++;
        }
    }
}
