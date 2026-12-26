using System.Text.Json.Nodes;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World;

namespace Echolot.Core.Game;

/// <summary>
/// Port of src/game/posts.ts: listening posts, set up by ear. Contract: docs/ACTION.md. This file: what stands (save game,
/// posts near the camera). Posts.Placing.cs: setting up. <see cref="PostGround"/> and <see cref="PostSearch"/>: where one can
/// stand.
/// </summary>
/// <remarks>The picture draws <see cref="Views"/> and the preview <see cref="Session"/> while <see cref="PreviewShown"/>.</remarks>
public sealed partial class Posts : IPosts
{
    private readonly record struct Known(JsonObject Record, double Lat, ITerrain Terrain, DVec3 Pos);

    private readonly GameCore g;
    private readonly PostGround _ground;
    private readonly PostSearch _search;
    private readonly List<PostView> _views = [];
    private readonly Dictionary<string, Known> _where = [];
    /// <summary>Kept places: the rocks only return when nobody is looking any more.</summary>
    private readonly List<RockCircle> _kept = [];
    private double _acc;

    public Posts(GameCore game)
    {
        g = game;
        _ground = new PostGround(g, this);
        _search = new PostSearch(g, _ground);
    }

    public string Name => "posts";
    public int Total => PostRules.Worlds.Length;
    public IReadOnlyList<PostView> Views => _views;

    private StorySystem? Story => g.Get<StorySystem>("story");
    private Eva? Eva => g.Get<Eva>("eva");

    /// <summary>Records by id: body, lat, lon in degrees, h = course (0 = north), y = height above the terrain on ice, k = kind.</summary>
    /// <remarks>Without lat it was given for free; its place is found at the next visit.</remarks>
    private JsonObject? Records
    {
        get
        {
            if (Story?.Flags is not { } flags) return null;
            if (flags["posts"] is not JsonObject records) flags["posts"] = records = [];
            return records;
        }
    }

    private JsonObject? Record(string id) => Records?[id] as JsonObject;
    private static string KindOf(JsonObject record) => record["k"].Text() ?? "posten";

    public GameTask Init()
    {
        var interact = g.Get<IInteract>("interact");
        interact?.Add(new Interactable("post_place", () => Session is { Word: null } s ? s.Hand : null, 7, () => Session is { } s ? PostRules.SetUp(s.Kind) : "", Put)
        {
            Anywhere = true, Hold = PostRules.Hold, Enabled = () => Session?.Live == true && Eva?.Locked != true,
        });
        interact?.Add(new Interactable("post_take", () => Reachable()?.Pos.AddScaled(Eva!.Up, 1.1), 3.2, () => Loc.L("Horchposten abbauen", "Take down the listening post"), TakeReachable)
        {
            Hold = PostRules.Hold, Enabled = () => Session?.Live != true && Story?.Done == true && Eva?.Locked != true,
        });
        g.Events.On("eva:exit", _ =>
        {
            if (Story?.Done == true && g.World.Ref.Landable) Offer(g.World.Ref.Id);
        });
        g.Events.On("eva:enter", _ => GiveUpOffer());
        g.Events.On<ModeChange>("mode", m =>
        {
            if (m.To == "cruise") GiveUpOffer();
        });
        g.Events.On("touchdown", _ => Aside());
        return GameTask.Completed;
    }

    public void OnRef(string from, string to)
    {
        while (_views.Count > 0) Drop(_views[^1]);
        Release(0);
        _ground.Clear();
        _where.Clear();
        _search.Forget();
        GiveUpOffer();
    }

    // ---------- What there is ----------

    public bool Has(string id) => Record(id) is not null;

    public int Count
    {
        get
        {
            var n = 0;
            foreach (var id in PostRules.Worlds) if (Has(id)) n++;
            return n;
        }
    }

    public DVec3? At(string id)
    {
        if (Record(id) is not { } r || g.Ground is not { } terrain || r["lat"].Number() is not { } lat || r["body"].Text() != g.World.Ref.Id) return null;
        if (_where.TryGetValue(id, out var known) && known.Record == r && known.Lat == lat && known.Terrain == terrain) return known.Pos;
        var dir = MathX.LatLonToDir(lat, r["lon"].Number() ?? 0);
        var p = dir * (g.World.Ref.R + terrain.HeightAt(dir) + (r["y"].Number() ?? 0));
        _where[id] = new Known(r, lat, terrain, p);
        return p;
    }

    /// <summary>Another post than this one within so many metres?</summary>
    internal bool AnyWithin(in DVec3 p, double distance, string? except)
    {
        if (Records is not { } records) return false;
        foreach (var (id, _) in records) if (id != except && At(id) is { } other && PostRules.Flat(other, p) < distance) return true;
        return false;
    }

    /// <summary>Old save game: counts as set up; the place is found at the next visit.</summary>
    public void Grant(string id)
    {
        if (Records is not { } records || records.ContainsKey(id) || Bodies.Find(id) is null) return;
        records[id] = new JsonObject { ["body"] = id, ["k"] = PostRules.KindOf(id) };
    }

    /// <summary>With a crew: a new host has decided differently, the post moves to the place that counts for all.</summary>
    public void Shift(string id, double lat, double lon, double heading, double height)
    {
        if (Record(id) is not { } record) return;
        var from = At(id);
        record["lat"] = lat;
        record["lon"] = lon;
        record["h"] = heading;
        if (height != 0) record["y"] = height;
        else record.Remove("y");
        // The place is remembered by record and latitude only.
        _where.Remove(id);
        if (View(id) is { } v) Drop(v);
        // Only the post: what hangs on its cable stood right already.
        if (from is not null && At(id) is { } pos) g.Events.Emit("post", new PostEvent(id, "moved", pos, from, Alone: true));
        Story?.Autosave();
    }

    public void Take(string id)
    {
        if (Records is not { } records || !records.ContainsKey(id)) return;
        var pos = At(id);
        records.Remove(id);
        if (View(id) is { } v)
        {
            Unsolid(v);
            v.Leaving = true;
        }
        g.Events.Emit("post", new PostEvent(id, "taken", pos));
        Story?.Autosave();
    }

    /// <summary>
    /// Additional turn around the foot (true axes), such as a falling mast; null = stands. lift raises the foot in m.
    /// </summary>
    public void Tilt(string id, DQuat? turn, double lift = 0)
    {
        if (View(id) is not { } v) return;
        v.Tilt = turn;
        v.Lift = lift;
        v.Solid.Quat = v.Turn;
    }

    /// <summary>An own post nearby is working: sentence for the Listener, which would otherwise say "only noise".</summary>
    public string? Sending
    {
        get
        {
            if (Eva is not { Active: true } eva) return null;
            foreach (var v in _views)
            {
                if (v.Leaving || v.Pos.DistanceTo(eva.Pos) >= 40) continue;
                return v.Kind == "antenne" ? Loc.L("Antenne sendet", "Antenna is live") : Loc.L("Horchposten sendet", "Post is live");
            }
            return null;
        }
    }

    public PostView? View(string id)
    {
        foreach (var v in _views) if (v.Id == id) return v;
        return null;
    }

    private PostView? Reachable()
    {
        if (Eva is not { Active: true } eva) return null;
        PostView? best = null;
        var nearest = 3.2;
        foreach (var v in _views)
        {
            if (v.Leaving || v.Build < 1) continue;
            var d = v.Pos.DistanceTo(eva.Pos);
            if (d >= nearest) continue;
            nearest = d;
            best = v;
        }
        return best;
    }

    private void TakeReachable()
    {
        if (Reachable() is not { } v) return;
        Take(v.Id);
        Offer(v.Record["body"].Text()!);
    }

    public DVec3? Spot(in DVec3 center, int seed = 0, double near = 15, double far = 35) => _search.Spot(center, seed, near, far);

    /// <summary>For tests: the next search starts anew.</summary>
    internal void ForgetSpots() => _search.Forget();

    /// <summary>The ship has landed on a post: afterwards it stands 14 m beside it.</summary>
    private void Aside()
    {
        if (g.Ground is not { } terrain || Records is not { } records) return;
        var ship = g.Ship.Pos;
        foreach (var id in records.Select(r => r.Key).ToArray())
        {
            if (At(id) is not { } from || PostRules.Flat(from, ship) >= PostRules.Ship - 2) continue;
            var record = Record(id)!;
            var best = Beside(id, KindOf(record), from);
            SetPlace(record, best, terrain);
            if (View(id) is { } v) Drop(v);
            g.Events.Emit("post", new PostEvent(id, "moved", At(id), from));
            Story?.Autosave();
        }
    }

    /// <summary>The best of 64 places around the ship, on the side where the post stood.</summary>
    private DVec3 Beside(string id, string kind, in DVec3 from)
    {
        var ship = g.Ship.Pos;
        var up = ship.Normalized();
        var d = from - ship;
        d = d.AddScaled(up, -d.Dot(up));
        if (d.LengthSq < 0.01) d = DVec3.UnitX.Rotate(g.Ship.Quat);
        d = d.Normalized();
        _ground.Gather(ship, 30);
        var best = DVec3.Zero;
        var score = double.PositiveInfinity;
        for (var i = 0; i < 64; i++)
        {
            var a = ((i & 1) != 0 ? 1 : -1) * Math.Ceiling(i % 16 / 2.0) * Math.PI / 8;
            var r = PostRules.Ship + 0.4 + 2.2 * (i >> 4);
            var p = d.RotateAxisAngle(up, a) * r + ship;
            var reason = _ground.Check(ref p, kind, _ground.Floor(p, ship.Length - g.World.Ref.R + 1) + 1.5);
            var value = _ground.Bad + (reason is null ? 0 : 4) + (_ground.Blocked(p, kind, id) is null ? 0 : 8) + Math.Abs(a) * 0.15 + (r - PostRules.Ship) * 0.12;
            if (value >= score) continue;
            score = value;
            best = p;
        }
        return best;
    }

    private void SetPlace(JsonObject record, in DVec3 p, ITerrain terrain)
    {
        var (lat, lon) = MathX.DirToLatLon(p);
        var y = p.Length - g.World.Ref.R - terrain.HeightAt(p);
        record["lat"] = lat;
        record["lon"] = lon;
        if (Math.Abs(y) > 0.002) record["y"] = y;
        else record.Remove("y");
    }

    // ---------- Posts near the camera ----------

    private void Grow(double dt)
    {
        for (var i = _views.Count - 1; i >= 0; i--)
        {
            var v = _views[i];
            if (!v.Leaving && v.Build >= 1) continue;
            v.Build = Math.Min(1, v.Build + (v.Leaving ? -dt : dt) / PostRules.Size(v.Kind).Build);
            if (v.Build <= 0 && v.Leaving) Drop(v);
        }
        if ((_acc += dt) <= 0.5) return;
        _acc = 0;
        Tend();
    }

    private void Release(double far)
    {
        for (var i = _kept.Count - 1; i >= 0; i--)
        {
            if (_kept[i].Center.DistanceTo(g.View.Pos) < far) continue;
            g.Get<IRocks>("rocks")?.Include(_kept[i]);
            _kept.RemoveAt(i);
        }
    }

    /// <summary>Loads posts nearby, unloads far ones, finds a place for one that was given for free.</summary>
    private void Tend()
    {
        var records = Records;
        for (var i = _views.Count - 1; i >= 0; i--)
        {
            var v = _views[i];
            var p = v.Leaving ? v.Pos : At(v.Id);
            if (g.Ground is null || p != v.Pos || v.Pos.DistanceTo(g.View.Pos) > PostRules.Far || (!v.Leaving && Record(v.Id) != v.Record)) Drop(v);
        }
        if (_kept.Count > 0) Release(250);
        if (records is null || g.Ground is null || !g.SurfaceReady || g.Mode == "cruise") return;
        foreach (var (id, node) in records)
        {
            if (node is not JsonObject r || r["body"].Text() != g.World.Ref.Id) continue;
            if (r["lat"].Number() is null) Settle(r);
            if (View(id) is null && At(id) is { } p && p.DistanceTo(g.View.Pos) < PostRules.Near) Show(id, 1);
        }
    }

    /// <summary>Place for a post that was given for free: close to the scene of its mission, otherwise at the ship.</summary>
    private void Settle(JsonObject record)
    {
        DVec3 center;
        if (MissionPlace(g.World.Ref.Id) is { } place)
        {
            var up = MathX.LatLonToDir(place.Lat, place.Lon);
            center = up * (g.World.Ref.R + g.Ground!.HeightAt(up));
            if (center.DistanceTo(g.View.Pos) > 1500 || (g.Get<ISites>("sites") is { } sites && sites.Site(place.Id) is null)) return;
        }
        else if (g.Ship.Landed) center = g.Ship.Pos;
        else return;
        if (Spot(center, 5) is not { } p) return;
        SetPlace(record, p, g.Ground!);
        record["h"] = 0.7;
    }

    private static Place? MissionPlace(string body)
    {
        foreach (var p in Places.All) if (p.Body == body && !string.IsNullOrEmpty(p.Mission)) return p;
        return null;
    }

    private void Show(string id, double build)
    {
        if (Record(id) is not { } record || At(id) is not { } pos || View(id) is not null) return;
        var kind = KindOf(record);
        _ground.Gather(pos, 2);
        var p = pos;
        _ground.Check(ref p, kind, pos.Length - g.World.Ref.R + 1.2);
        var heading = record["h"].Number() ?? 0;
        var (east, north) = MathX.EastNorth(pos.Normalized());
        var quat = MathX.LookQuat((north * Math.Cos(heading)).AddScaled(east, Math.Sin(heading)), _ground.Normal);
        var v = new PostView(id, record, kind, pos, quat, build);
        _views.Add(v);
        _ground.Mine.Add(v.Solid);
        Eva?.Colliders.Add(v.Solid);
        v.Circle = g.Get<IRocks>("rocks")?.Exclude(pos, PostRules.Size(kind).Foot + 0.25);
    }

    private void Unsolid(PostView v)
    {
        _ground.Mine.Remove(v.Solid);
        Eva?.Colliders.Remove(v.Solid);
    }

    private void Drop(PostView v)
    {
        Unsolid(v);
        _views.Remove(v);
        if (v.Circle is not null) g.Get<IRocks>("rocks")?.Include(v.Circle);
        v.Circle = null;
    }
}
