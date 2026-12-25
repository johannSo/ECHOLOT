using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Story;

/// <summary>Port of SiteRef in src/story/ctx.ts: a place with spare points, so that it works before its scene is loaded, or if it never is.</summary>
public sealed class SiteRef
{
    private sealed class Known
    {
        public DVec3 Pos;
        public double Time;
        public bool Real;
    }

    private readonly GameCore g;
    private readonly Dictionary<string, Known> _cache = [];
    private readonly List<(string Name, object?[] Args)> _calls = [];

    public string Id { get; }
    public ISite? Site { get; private set; }

    public SiteRef(GameCore game, string id)
    {
        g = game;
        Id = id;
        if (g.Get<ISites>("sites")?.WhenReady(id) is { } ready)
        {
            ready.Finally(() =>
            {
                if (!ready.IsFailed) Loaded(ready.Value);
            });
        }
        if (g.Get<IClouds>("clouds")?.Scene(id) is { } scene) Loaded(scene);
    }

    private void Loaded(ISite site)
    {
        Site = site;
        foreach (var (name, args) in _calls) Invoke(name, args);
        _calls.Clear();
    }

    private object? Invoke(string name, object?[] args)
    {
        try
        {
            return Site!.Call(name, args);
        }
        catch (Exception e)
        {
            g.Warn($"Schauplatz {Id} {name}", e);
            return null;
        }
    }

    /// <summary>Calls a method of the place; before it is loaded, the call is made up for later.</summary>
    public object? Api(string name, params object?[] args)
    {
        if (Site is not null) return Invoke(name, args);
        _calls.Add((name, args));
        return null;
    }

    /// <summary>
    /// A named point. Until the place is loaded: so many metres east and north of its middle, height above the ground.
    /// live: ask for it every time, because it moves.
    /// </summary>
    public Func<DVec3?> At(string name, double east = 0, double north = 0, double height = 1.2, bool live = false)
    {
        var place = Places.Find(Id);
        return () =>
        {
            if (place is not null && g.World.Ref.Id != place.Body) return null;
            _cache.TryGetValue(name, out var known);
            if (known is not null && !live && g.Time - known.Time < (known.Real ? 1.5 : 0.7)) return known.Pos;
            var pos = Site?.Anchor(name);
            var real = pos is not null;
            if (pos is null)
            {
                if (place is null) return null;
                pos = Ground(g, place.Lat, place.Lon, east, north, height);
            }
            if (known is null) _cache[name] = known = new Known();
            known.Pos = pos.Value;
            known.Time = g.Time;
            known.Real = real;
            return known.Pos;
        };
    }

    /// <summary>Point in the terrain, moved by metres to the east and north.</summary>
    public static DVec3 Ground(GameCore g, double lat, double lon, double east = 0, double north = 0, double height = 0)
    {
        var r = g.World.Ref.R;
        var d = MathX.LatLonToDir(lat, lon);
        var (e, n) = MathX.EastNorth(d);
        d = d.AddScaled(e, east / r).AddScaled(n, north / r).Normalized();
        return d * (r + (g.Ground?.HeightAt(d) ?? 0) + height);
    }
}
