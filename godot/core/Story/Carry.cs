using System.Text.Json.Nodes;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Story;

/// <summary>
/// Port of the logic of src/story/carry.ts: one thing hangs in the left hand, the rest stands where it was put down and
/// stays in the save game (flags.props). Kinds (root nodes of props/horchposten.glb): quelle, antenne, batterie.
/// </summary>
/// <remarks>
/// The Godot side draws <see cref="Held"/> in the hand (sizes in <see cref="Holds"/>; the antenna folds up within 0.8 s)
/// and everything in <see cref="Shown"/>. What stands is an obstacle, a cylinder with radius and height from Holds, and keeps
/// loose rocks away. If WireTo is set, a cable lies on the ground from <see cref="Socket"/> to that point.
/// </remarks>
public sealed class Carry
{
    /// <summary>Point to grip, pitch and turn in the left hand; radius and height of the obstacle.</summary>
    public sealed record Hold(DVec3 Grip, double PitchX, double TurnY, double Radius, double Height);

    /// <summary>A thing that stands within sight.</summary>
    public sealed class Standing
    {
        public required string Id { get; init; }
        public required string Kind { get; init; }
        public required DVec3 Pos { get; init; }
        public required DQuat Quat { get; init; }
        /// <summary>Foot of the post at the other end of the cable, or null = no cable.</summary>
        public DVec3? WireTo { get; internal set; }
        internal JsonObject Rec { get; init; } = [];
        internal string? Wire => Rec["wire"].Text();
        public required Collider Solid { get; init; }
        internal RockCircle? Circle { get; init; }
    }

    public static readonly DVec3 Socket = new(0.13, 0.575, -0.25);

    public static readonly IReadOnlyDictionary<string, Hold> Holds = new Dictionary<string, Hold>
    {
        ["quelle"] = new(new DVec3(0, 0.703, 0), 0, Math.PI / 2, 0.25, 0.7),
        ["antenne"] = new(new DVec3(0.085, 1.27, 0), -1.68, -Math.PI / 2, 0.3, 1.8),
        ["batterie"] = new(new DVec3(0, 0.27, 0), 0, Math.PI / 2, 0.18, 0.28),
    };

    /// <summary>Half the width of a thing in the hand, m: so far the arm keeps it away from the leg.</summary>
    public static double HalfWidth(string kind) => kind switch { "quelle" => 0.24, "antenne" => 0.14, _ => 0.13 };

    private const double Near = 700, Far = 900, LongestWire = 40;

    private readonly GameCore g;
    private readonly StorySystem _story;
    private readonly List<Standing> _shown = [];
    private JsonObject? _seen;
    private double _acc;

    public Carry(GameCore game, StorySystem story)
    {
        g = game;
        _story = story;
        g.Events.On("ref", _ => Clear());
        g.Events.On<PostEvent>("post", e =>
        {
            if (e.Kind == "taken" || (e.Kind == "moved" && e.Alone)) Cut(e.Id);
            else if (e is { Kind: "moved", From: { } from, Pos: { } to }) Follow(e.Id, from, to);
        });
    }

    /// <summary>In the hand, or null.</summary>
    public string? Held { get; private set; }

    public IReadOnlyList<Standing> Shown => _shown;

    /// <summary>Position in degrees, h = heading in rad (0 = north), wire = id of the post a cable leads to.</summary>
    private JsonObject Records
    {
        get
        {
            if (_story.Flags["props"] is JsonObject known) return known;
            var made = new JsonObject();
            _story.Flags["props"] = made;
            return made;
        }
    }

    /// <summary>Takes something into the left hand; id = it stands somewhere already and vanishes there.</summary>
    public void Take(string kind, string? id = null)
    {
        if (id is not null) Remove(id);
        Held = kind;
        g.Events.Emit("prop", new PropEvent("take", kind));
    }

    /// <summary>Empties the hand without leaving anything, for example because it becomes a post.</summary>
    public void Drop() => Held = null;

    /// <summary>Puts something down; it stands there from now on, also after loading. face = true point the front looks at.</summary>
    public void Stand(string id, string kind, in DVec3 pos, DVec3? face = null, string? wire = null)
    {
        Remove(id);
        if (Held == kind) Held = null;
        var (lat, lon) = MathX.DirToLatLon(pos);
        var (east, north) = MathX.EastNorth(pos.Normalized());
        var d = (face ?? pos) - pos;
        var rec = new JsonObject { ["n"] = kind, ["body"] = g.World.Ref.Id, ["lat"] = lat, ["lon"] = lon, ["h"] = Math.Atan2(d.Dot(east), d.Dot(north)) };
        if (wire is not null) rec["wire"] = wire;
        Records[id] = rec;
        _acc = 9;
        g.Events.Emit("prop", new PropEvent("set", kind, id, pos));
    }

    public bool Has(string id) => Records.ContainsKey(id);

    public void Remove(string id)
    {
        Records.Remove(id);
        Unshow(id);
    }

    /// <summary>True position of the foot, null on another world.</summary>
    public DVec3? At(string id) => Records[id] is JsonObject rec ? Place(rec) : null;

    private DVec3? Place(JsonObject rec)
    {
        if (g.Ground is not { } ground || rec["body"].Text() != g.World.Ref.Id) return null;
        if (rec["lat"].Number() is not { } lat || rec["lon"].Number() is not { } lon) return null;
        var dir = MathX.LatLonToDir(lat, lon);
        return dir * (g.World.Ref.R + ground.HeightAt(dir));
    }

    /// <summary>The post is gone: no cable until one stands within reach again.</summary>
    private void Cut(string post)
    {
        foreach (var s in _shown) if (s.Wire == post) s.WireTo = null;
    }

    /// <summary>The post had to make way for the ship: what hangs on its cable stands beside it at the same distance again.</summary>
    private void Follow(string post, in DVec3 from, in DVec3 to)
    {
        foreach (var (id, node) in Records.ToList())
        {
            if (node is not JsonObject rec || rec["wire"].Text() != post) continue;
            if (Place(rec) is not { } p || p.DistanceTo(from) > LongestWire) continue;
            var (lat, lon) = MathX.DirToLatLon(p - from + to);
            rec["lat"] = lat;
            rec["lon"] = lon;
            Unshow(id);
            _acc = 9;
        }
    }

    /// <summary>Takes everything out of the picture (new start, other world); the save game keeps it.</summary>
    public void Clear()
    {
        while (_shown.Count > 0) UnshowAt(_shown.Count - 1);
    }

    public void Update(double dt)
    {
        if ((_acc += dt) < 0.4) return;
        _acc = 0;
        var records = Records;
        if (records != _seen)
        {
            _seen = records;
            Clear();
        }
        for (var i = _shown.Count - 1; i >= 0; i--)
        {
            var s = _shown[i];
            if (records[s.Id] != s.Rec || s.Pos.DistanceTo(g.View.Pos) > Far) UnshowAt(i);
        }
        if (records.Count == 0 || g.Ground is null || g.Mode == "cruise") return;
        foreach (var (id, node) in records)
        {
            if (node is not JsonObject rec || !Holds.ContainsKey(rec["n"].Text() ?? "") || Place(rec) is not { } p || p.DistanceTo(g.View.Pos) > Near) continue;
            var s = _shown.Find(x => x.Id == id);
            if (s is null) _shown.Add(s = Show(id, rec, p));
            if (s.Wire is { } wire && s.WireTo is null && g.Get<IPosts>("posts")?.At(wire) is { } end && end.DistanceTo(p) is >= 0.6 and <= LongestWire) s.WireTo = end;
        }
    }

    private Standing Show(string id, JsonObject rec, in DVec3 pos)
    {
        var (east, north) = MathX.EastNorth(pos.Normalized());
        var h = rec["h"].Number() ?? 0;
        var normal = g.Ground!.NormalAt(pos, 0.3);
        var quat = MathX.LookQuat((north * Math.Cos(h)).AddScaled(east, Math.Sin(h)), normal);
        var kind = rec["n"].Text()!;
        var (radius, height) = (Holds[kind].Radius, Holds[kind].Height);
        var hull = new MeshParts().Cylinder(new DVec3(0, height / 2, 0), DQuat.Identity, radius, radius, height, 8).BuildAlone();
        var s = new Standing
        {
            Id = id, Kind = kind, Pos = pos, Quat = quat, Rec = rec,
            Solid = new Collider(hull, pos, quat), Circle = g.Get<IRocks>("rocks")?.Exclude(pos, radius + 0.2),
        };
        g.Get<Eva>("eva")?.Colliders.Add(s.Solid);
        return s;
    }

    private void Unshow(string id)
    {
        var i = _shown.FindIndex(s => s.Id == id);
        if (i >= 0) UnshowAt(i);
    }

    private void UnshowAt(int i)
    {
        var s = _shown[i];
        _shown.RemoveAt(i);
        g.Get<Eva>("eva")?.Colliders.Remove(s.Solid);
        if (s.Circle is not null) g.Get<IRocks>("rocks")?.Include(s.Circle);
    }
}
