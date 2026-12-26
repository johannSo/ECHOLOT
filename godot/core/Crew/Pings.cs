using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Crew;

/// <summary>
/// Port of src/crew/pings.ts: marks and phrases (CREW.md 5.5). Whatever arrives gets its name here: only numbers travel.
/// </summary>
/// <remarks>The Godot side draws the wheel (<see cref="Open"/>, <see cref="Pick"/>) and the line (<see cref="Line"/>).</remarks>
public sealed partial class Pings(GameCore g) : IPings
{
    /// <summary>By number; the number travels, the sentence appears in the language of the reader.</summary>
    public static readonly IReadOnlyList<LText> Phrases =
    [
        new("Hier!", "Here!"), new("Hört ihr das?", "Do you hear that?"), new("Leise!", "Quiet!"), new("Ich mache das", "I've got it"),
        new("Hilfe!", "Help!"), new("Danke", "Thanks"), new("Bereit", "Ready"), new("Seht euch das an", "Look at that"),
    ];

    /// <summary>A mark stands for so long (s), so many for each person, so far apart (s).</summary>
    private const double Stay = 6, Apart = 1.5;
    private const int Each = 2;
    private const double Far = 6000;

    /// <summary>What a mark means, and up to three numbers. The numbers go over the network.</summary>
    private const int OnGround = 0, OnThing = 1, OnShip = 2, OnIce = 3, OnBody = 4, Direction = 5;

    /// <summary>Something that has a name and stands here.</summary>
    /// <param name="Told">It carries its own label at this place already: the mark is silent for so long.</param>
    private sealed record Thing(string Label, double R, Func<DVec3?> Pos, Func<bool>? Told = null);

    private readonly record struct Ping(string Id, int From, double Until);

    private readonly GameCore g = g;
    private readonly List<Ping> _list = [];
    /// <summary>Time of the last mark and of the last phrase of each slot.</summary>
    private readonly double[] _at = [-9, -9, -9, -9], _spoke = [-9, -9, -9, -9];
    private double _t, _last = -9, _said = -9, _lineT;
    private int _n;

    public string Name => "pings";

    /// <summary>Ids of the marks that stand now, the oldest first.</summary>
    public IReadOnlyList<string> Marks => [.. _list.Select(p => p.Id)];

    private ICrew Crew => g.Crew!;

    public GameTask Init()
    {
        Crew.OnEvent((from, kind, v) =>
        {
            if (kind == EventKind.Ping) Show(from, v);
            else if (kind == EventKind.Phrase) Heard(from, v);
        });
        return GameTask.Completed;
    }

    private bool Free()
    {
        if (g.Mode is not ("flight" or "cruise" or "eva" or "dive")) return false;
        return g.Ui?.MenuOpen != true && !Crew.Quiet && g.Get<IStoryGoal>("story")?.Cine != true;
    }

    private Member? Find(int slot)
    {
        for (var i = 0; i < Crew.Members.Count; i++) if (Crew.Members[i].Slot == slot) return Crew.Members[i];
        return null;
    }

    public void Update(double dt)
    {
        if (dt <= 0) return;
        _t += dt;
        var ok = Free();
        Turn(dt, ok);
        // At the controls the brake lies on the right stick.
        if (ok && _open <= 0 && g.Input.Pressed("mark") && !(Crew.Pilot && g.Mode == "flight" && g.Input.PadTap("mark"))) Mark();
        for (var k = _list.Count - 1; k >= 0; k--) if (_t > _list[k].Until) Drop(k);
        if (_lineT > 0 && (_lineT -= dt) <= 0) Line = null;
    }

    private void Drop(int k)
    {
        g.Ui?.Marker(_list[k].Id, null);
        _list.RemoveAt(k);
    }

    public void OnRef(string from, string to)
    {
        while (_list.Count > 0) Drop(0);
    }

    // ---------- Setting a mark ----------

    private List<Thing> Things()
    {
        List<Thing> all = [];
        if (g.Get<Machines>("machines") is { } machines)
        {
            foreach (var x in machines.List)
            {
                if (x.Placed) all.Add(new Thing(Loc.L("Schürfer", "Prospector"), 1.3, () => x.Horn, () => machines.Gauged == x));
            }
        }
        if (g.Get<Scan>("scan") is not { } scan) return all;
        foreach (var p in scan.Points)
        {
            if (p.Beam is not null || p.Log.StartsWith("body_", StringComparison.Ordinal) || p.Enabled?.Invoke() == false) continue;
            if (p.Label() is { Length: > 0 } label) all.Add(new Thing(label, p.Radius, p.Pos));
        }
        return all;
    }

    /// <summary>Is it better in the middle of the view than what was found so far?</summary>
    private struct Aiming(DVec3 from, DVec3 dir, double hit)
    {
        private double _best = 1;

        public bool Closer(in DVec3 p, double r, double slack = 0.035)
        {
            var d = p - from;
            var l = d.Length;
            if (l < 0.5 || l > hit + r + 2) return false;
            var k = Math.Acos(MathX.Clamp(d.Dot(dir) / l, -1, 1)) / Math.Max(slack, Math.Atan(r / l));
            if (!(k < _best)) return false;
            _best = k;
            return true;
        }
    }

    public void Mark()
    {
        if (_t - _last < Apart || !Free() || Crew.My.Station == Station.Down) return;
        var from = g.View.Pos;
        var dir = new DVec3(0, 0, -1).Rotate(g.View.Quat);
        var ground = Cast(from, dir);
        var aiming = new Aiming(from, dir, ground ?? 1e13);
        double[]? v = null;
        if (g.Mode != "cruise")
        {
            foreach (var x in Things()) if (x.Pos() is { } p && aiming.Closer(p, x.R)) v = [OnThing, p.X, p.Y, p.Z];
            if (g.Mode == "eva" && aiming.Closer(g.Ship.Pos, 5)) v = [OnShip];
            if (g.Get<IceFight>("ice") is { } ice)
            {
                for (var k = 0; k < ice.Pieces.Count; k++)
                {
                    var p = ice.Pieces[k];
                    if (p.Live && aiming.Closer(ice.PosOf(p), p.R, 0.06)) v = [OnIce, k];
                }
            }
        }
        if (v is null && ground is null && g.Mode != "dive")
        {
            for (var k = 0; k < Bodies.All.Count; k++)
            {
                var b = Bodies.All[k];
                if (b.Id != g.World.Ref.Id && aiming.Closer(g.World.BodyPos(b.Id), b.R)) v = [OnBody, k];
            }
            v ??= [Direction, dir.X, dir.Y, dir.Z];
        }
        if (v is null)
        {
            var p = from.AddScaled(dir, ground ?? 14);
            v = [OnGround, p.X, p.Y, p.Z];
        }
        _last = _t;
        Crew.Event(EventKind.Ping, v);
    }

    /// <summary>Way to the terrain or to the next solid thing, m; null = hits nothing.</summary>
    internal double? Cast(in DVec3 from, in DVec3 dir)
    {
        if (g.Mode == "dive")
        {
            var l = g.Get<Dive>("dive")?.Clear(from, dir, 60) ?? 60;
            return l < 60 ? l : null;
        }
        if (g.Mode == "cruise") return null;
        var far = double.PositiveInfinity;
        if (g.Get<Eva>("eva") is { Active: true } eva)
        {
            var l = eva.ClearRay(from, dir, 200);
            if (l < 200) far = l;
        }
        if (g.Terrain is not { } terrain || g.SurfaceId != g.World.Ref.Id)
        {
            double b = from.Dot(dir), c = from.LengthSq - g.World.Ref.R * g.World.Ref.R, q = b * b - c;
            return q > 0 && b < 0 ? -b - Math.Sqrt(q) : null;
        }
        double t = 0, before = 0;
        for (var i = 0; i < 160 && t < Math.Min(far, Far); i++)
        {
            var height = terrain.Altitude(from.AddScaled(dir, t));
            if (height < 0.05)
            {
                double lo = before, hi = t;
                for (var k = 0; k < 10; k++)
                {
                    var m = (lo + hi) / 2;
                    if (terrain.Altitude(from.AddScaled(dir, m)) < 0) hi = m;
                    else lo = m;
                }
                return Math.Min(far, hi);
            }
            before = t;
            t += Math.Max(0.35, height * 0.6);
        }
        return double.IsFinite(far) ? far : null;
    }

    // ---------- Showing a mark ----------

    /// <summary>Whole number from the network as an index, −1 = nonsense.</summary>
    private static int Index(double[] v, int i, int count) => i < v.Length && v[i] >= 0 && v[i] < count && v[i] == Math.Floor(v[i]) ? (int)v[i] : -1;

    /// <summary>What a mark points at, or null = nonsense or gone.</summary>
    private sealed record Aim(Func<DVec3?> Pos, string Label = "", double MinDist = 0, bool Bare = false, bool Sounds = false);

    /// <summary>Shows a mark of somebody else, or the own one.</summary>
    private void Show(int from, double[] v)
    {
        if (Find(from) is not { } m || from is < 0 or > 3 || _t - _at[from] < Apart * 0.7) return;
        _at[from] = _t;
        var kind = Index(v, 0, 6);
        Aim? aim;
        if (kind is OnGround or OnThing)
        {
            if (Point(v) is not { } p || (g.Mode != "dive" && Math.Abs(p.Length - g.World.Ref.R) > 6e4)) return;
            if (kind == OnGround && CrewTables.HeadOf(m.Station) is not null && Crew.Mark.Take(from, p))
            {
                Cue("mark");
                return;
            }
            aim = kind == OnThing ? Named(p) : new Aim(() => p, Sounds: true);
        }
        else
        {
            aim = Other(kind, v);
        }
        if (aim is null) return;
        var mine = _list.Count(p => p.From == from);
        if (mine >= Each) Drop(_list.FindIndex(p => p.From == from));
        var id = $"ruf_{from}_{_n++ % 9}";
        _list.Add(new Ping(id, from, _t + Stay));
        g.Ui?.Marker(id, new MarkerDef(aim.Pos, Words(m, aim.Label), "crew", aim.MinDist, true, aim.Bare) { Color = m.Color });
        Cue("mark", aim.Sounds ? aim.Pos() : null);
        Crew.Tags.Tap(from);
    }

    /// <summary>Never only a name: that would look as if somebody stood there.</summary>
    private static string Words(Member m, string label)
    {
        if (m.Me) return label != "" ? Loc.L($"Deine Marke: {label}", $"Your mark: {label}") : Loc.L("Deine Marke", "Your mark");
        return label != "" ? $"{m.Name}: {label}" : Loc.L($"{m.Name} zeigt hierher", $"{m.Name} points here");
    }

    private static DVec3? Point(double[] v)
    {
        if (v.Length != 4) return null;
        var p = new DVec3(v[1], v[2], v[3]);
        return double.IsFinite(p.LengthSq) ? p : null;
    }

    /// <summary>The thing that stands closest to this place, at most 4 m away.</summary>
    private Aim Named(DVec3 p)
    {
        Thing? found = null;
        double best = 4;
        foreach (var x in Things())
        {
            if (x.Pos() is not { } q || q.DistanceTo(p) - x.R is var d && d >= best) continue;
            best = d;
            found = x;
        }
        if (found is null) return new Aim(() => p, Sounds: true);
        return new Aim(() => found.Told?.Invoke() == true ? null : found.Pos() ?? p, found.Label, Sounds: true);
    }

    private Aim? Other(int kind, double[] v)
    {
        switch (kind)
        {
            case OnShip when g.Mode != "dive":
                return new Aim(() => g.Ship.Pos.AddScaled(g.Ship.Pos.Normalized(), 2.5), Loc.L("Schiff", "Ship"), 4);
            case OnIce:
                if (g.Get<IceFight>("ice") is not { } ice || Index(v, 1, ice.Pieces.Count) is not (>= 0 and var k) || !ice.Pieces[k].Live) return null;
                var piece = ice.Pieces[k];
                return new Aim(() => piece.Live ? ice.PosOf(piece) : null, Loc.L("Eis", "Ice"));
            case OnBody:
                if (Index(v, 1, Bodies.All.Count) is not (>= 0 and var i)) return null;
                var body = Bodies.All[i];
                return new Aim(() => g.World.BodyPos(body.Id), body.Name);
            case Direction:
                if (Point(v) is not { } d || Math.Abs(d.Length - 1) > 0.05) return null;
                return new Aim(() => g.World.Camera.AddScaled(d, 1e9), Bare: true);
            default:
                return null;
        }
    }

    private void Cue(string name, DVec3? pos = null) => Crew.Sound.Crew(name, pos);
}
