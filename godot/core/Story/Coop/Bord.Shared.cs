using System.Text.Json.Nodes;
using Echolot.Core.Crew;
using Echolot.Core.Game;

namespace Echolot.Core.Story.Coop;

// What one finds or sets up on the side, all get: bodies and places measured, listening posts in free exploration.
public sealed partial class Bord
{
    /// <summary>So often it is looked at, s; so long a key stands so that all have seen it.</summary>
    private const double Every = 0.4, KeyLife = 12;

    /// <summary>What can be measured on the side, with its key.</summary>
    private static readonly (string Id, string Key)[] Measured =
    [
        .. Scans.All.Select((id, i) => (Id: id, Key: $"fund_{i}")).Where(m => m.Id.StartsWith("body_", StringComparison.Ordinal) || m.Id.StartsWith("ort_", StringComparison.Ordinal)),
    ];

    /// <summary>Own measurements not all have yet: how long the host has known them.</summary>
    private readonly Dictionary<string, double> _finds = [];
    private readonly Dictionary<string, double> _aged = [];
    /// <summary>Own posts to report: true = set up, false = taken down.</summary>
    private readonly Dictionary<string, bool> _posts = [];
    private readonly Dictionary<string, Rec> _took = [];
    private readonly Dictionary<string, double> _agedPosts = [];
    private bool _applying;
    private double _findT, _postT;

    /// <summary>Bodies and places somebody measures on the side are known to all. The host takes the key back after 12 s so that the list does not grow.</summary>
    private void Share(double dt, ICrew crew)
    {
        if (crew.Fast || Gating || Run < 0 || (_findT += dt) < Every) return;
        var t = _findT;
        _findT = 0;
        if (g.Get<Scan>("scan") is not { } scan) return;
        var log = g.Get<Logbook>("log");
        var claimed = 0;
        foreach (var (id, key) in Measured)
        {
            var own = _finds.TryGetValue(id, out var known);
            if (crew.Rec(key) is null)
            {
                if (own && claimed++ < 2)
                {
                    if (known > 8)
                    {
                        _finds.Remove(id);
                        crew.Unclaim(key);
                    }
                    else
                    {
                        crew.Claim(key);
                    }
                }
                if (crew.Host && crew.Met(key) is { } met) crew.Settle(key, met);
                _aged.Remove(key);
                continue;
            }
            if (own)
            {
                _finds[id] = known + t;
                if (known > 5)
                {
                    _finds.Remove(id);
                    crew.Unclaim(key);
                }
            }
            if (!scan.Done.Contains(id))
            {
                scan.Done.Add(id);
                log?.Unlock(id);
            }
            Age(crew, _aged, key, t);
        }
    }

    /// <summary>The host takes a key back once it is old and nobody claims it any more.</summary>
    private static void Age(ICrew crew, Dictionary<string, double> ages, string key, double t)
    {
        var age = ages[key] = ages.GetValueOrDefault(key) + t;
        if (crew.Host && age > KeyLife && crew.Claims(key).Count == 0) crew.Revoke(key);
    }

    private JsonObject PostRecords
    {
        get
        {
            if (s.Flags["posts"] is not JsonObject all) s.Flags["posts"] = all = [];
            return all;
        }
    }

    /// <summary>
    /// Listening posts in free exploration: whoever sets one up or takes it down reports it, the host checks and decides,
    /// all take it over. This key goes after 12 s too; from then on it stands in the state card.
    /// </summary>
    private void Build(double dt, ICrew crew)
    {
        if (!s.Done || Gating || crew.Fast || (_postT += dt) < Every) return;
        var t = _postT;
        _postT = 0;
        if (g.Get<IPosts>("posts") is not { } posts) return;
        var claimed = 0;
        foreach (var id in FreePosts.Worlds)
        {
            Report(crew, posts, id, true, t, ref claimed);
            Report(crew, posts, id, false, t, ref claimed);
        }
    }

    private void Report(ICrew crew, IPosts posts, string id, bool up, double t, ref int claimed)
    {
        var key = (up ? "post_" : "nimm_") + id;
        var mine = _posts.TryGetValue(id, out var placed) && placed == up;
        Func<double[], bool> good = up
            ? v => FreePosts.Good(v, id, g.World.Ref.Id == id && g.Ship.Landed ? g.Ship.Pos : null, 20000)
            : v => v.Length == 0;
        crew.Guard(key, good);
        if (!mine) crew.Unclaim(key);
        var rec = crew.Rec(key);
        if (rec is null)
        {
            _took.Remove(key);
            _agedPosts.Remove(key);
            if (mine) Claim(crew, id, key, up, ref claimed);
            if (!crew.Host || FirstGood(crew, key, good) is not { } best) return;
            crew.Revoke((up ? "nimm_" : "post_") + id);
            crew.Settle(key, best);
            rec = crew.Rec(key);
            if (rec is null) return;
        }
        if (mine)
        {
            _posts.Remove(id);
            crew.Unclaim(key);
        }
        if (!_took.TryGetValue(key, out var took) || took.Slot != rec.Slot || !took.V.AsSpan().SequenceEqual(rec.V))
        {
            _took[key] = rec;
            if (!up || good(rec.V)) Apply(posts, id, up ? rec.V : null, rec.Slot == crew.Me);
        }
        Age(crew, _agedPosts, key, t);
    }

    /// <summary>Reports the own post.</summary>
    private void Claim(ICrew crew, string id, string key, bool up, ref int claimed)
    {
        var record = PostRecords[id] as JsonObject;
        if (up && record?["lat"].Number() is null)
        {
            _posts.Remove(id);
            crew.Unclaim(key);
            return;
        }
        if (claimed++ >= 4) return;
        if (up) crew.Claim(key, record!["lat"].Number() ?? 0, record["lon"].Number() ?? 0, record["h"].Number() ?? 0, record["y"].Number() ?? 0);
        else crew.Claim(key);
    }

    private static Rec? FirstGood(ICrew crew, string key, Func<double[], bool> good)
    {
        foreach (var slot in crew.Claims(key)) if (crew.Said(key, slot) is var v && good(v ?? [])) return new Rec(slot, v ?? []);
        return null;
    }

    private void Apply(IPosts posts, string id, double[]? v, bool mine)
    {
        var record = PostRecords[id] as JsonObject;
        if (v is null ? record is null : mine && posts.Has(id)) return;
        if (v is not null && record is not null
            && Math.Abs((record["lat"].Number() ?? 999) - v[0]) < 1e-6 && Math.Abs((record["lon"].Number() ?? 999) - v[1]) < 1e-6) return;
        _applying = true;
        try
        {
            if (posts.Placing is { } placing && placing.Id == id) placing.Cancel();
            if (record is not null) posts.Take(id);
            if (v is null) return;
            PostRecords[id] = CrewCtx.NewRecord(id, "posten", v);
            g.Events.Emit("post", new PostEvent(id, "placed", posts.At(id)));
            s.Autosave();
        }
        finally
        {
            _applying = false;
        }
    }
}
