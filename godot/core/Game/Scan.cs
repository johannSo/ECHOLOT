using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World;

namespace Echolot.Core.Game;

/// <summary>Something the beam can measure.</summary>
public sealed class ScanPoint
{
    public required string Id { get; init; }
    /// <summary>True position; null = not there at the moment.</summary>
    public required Func<DVec3?> Pos { get; init; }
    /// <summary>Size of the target in m.</summary>
    public required double Radius { get; set; }
    /// <summary>Reach in m.</summary>
    public required Func<double> Range { get; init; }
    /// <summary>Asked every frame: return finished texts, build none.</summary>
    public required Func<string> Label { get; init; }
    public bool Life { get; init; }
    /// <summary>Entry of the logbook it opens.</summary>
    public required string Log { get; init; }
    public Func<bool>? Enabled { get; init; }
    /// <summary>Seconds; null = 1.6, for life 2.6.</summary>
    public double? Time { get; init; }
    public Action? Done { get; init; }
    /// <summary>Opponent (machine, ice): gets the beam itself in every frame and is never "measured": no logbook, no event "scanned".</summary>
    public Action<double>? Beam { get; init; }
    /// <summary>Its progress, 0…1.</summary>
    public Func<double>? Fill { get; init; }
    /// <summary>Beam axis of its own: offset compared with the beam, up to 1 = hit (instead of the angle to the centre of the picture).</summary>
    public Func<double>? Miss { get; init; }
    /// <summary>The beam does nothing at the moment: hint without a key (empty label = no hint).</summary>
    public Func<bool>? Idle { get; init; }
}

/// <summary>Port of src/game/scan.ts: the measuring beam (hold R). The target closest to the centre of the picture is measured and entered in the logbook.</summary>
/// <remarks>The Godot side draws the beam while <see cref="Active"/>, towards <see cref="Current"/>.</remarks>
public sealed class Scan(GameCore g) : IScan
{
    private readonly OrderedDictionary<string, ScanPoint> _points = [];
    private (string? Text, string? Label, bool Bare, double Step) _shown;
    private int _n;
    private double _empty;

    public string Name => "scan";
    public ScanPoint? Current { get; private set; }
    public double Progress { get; private set; }
    /// <summary>The beam is on.</summary>
    public bool Active { get; private set; }
    /// <summary>Everything measured so far, in this order.</summary>
    public IdSet Done { get; } = new();
    /// <summary>Beam overloaded: dead until the key is let go.</summary>
    public bool Jammed { get; private set; }
    /// <summary>In a fight only targets with a Beam are offered (set by machines and ice).</summary>
    public bool Fight { get; set; }

    public GameTask Init()
    {
        // Every body can be measured from orbit.
        var w = g.World;
        foreach (var b in Bodies.All)
        {
            var id = "body_" + b.Id;
            var range = b.Id == "sun" ? 1.2e11 : b.R * 16;
            Add(new ScanPoint
            {
                Id = id, Label = b.Name.ToString, Log = id, Radius = b.R, Range = () => range, Time = 2,
                Pos = () => w.Ref.Id == b.Id ? DVec3.Zero : w.BodyPos(b.Id),
                Enabled = () => (g.Mode == "flight" || (g.Mode == "cruise" && g.Crew is not null)) && !g.Ship.Landed && g.Get<StorySystem>("story")?.Lesson != true
                    && (w.Ref.Id != b.Id || g.Ship.Alt > Math.Max(9e4, b.R * 0.03)) && g.Get<Logbook>("log")?.Entry(id) is not null,
            });
        }
        return GameTask.Completed;
    }

    public void Add(ScanPoint point) => _points[point.Id] = point;
    /// <summary>All targets in the order they were added.</summary>
    public OrderedDictionary<string, ScanPoint>.ValueCollection Points => _points.Values;
    internal ScanPoint? Find(string id) => _points.GetValueOrDefault(id);

    public void Remove(string id)
    {
        _points.Remove(id);
        if (Current?.Id != id) return;
        Current = null;
        Progress = 0;
    }

    /// <summary>Has it been measured?</summary>
    public bool Has(string id) => Done.Contains(id);

    public void Jam()
    {
        if (Jammed) return;
        Jammed = true;
        g.Events.Emit("scan:jam");
    }

    public void Update(double dt)
    {
        if (dt <= 0) return;
        var ui = g.Ui;
        var heads = g.Crew?.Heads;
        var head = heads is { On: true, Locked: false };
        var ok = (g.Mode is "flight" or "eva" or "dive" || (g.Mode == "cruise" && head)) && ui?.MenuOpen != true && g.Get<IStoryGoal>("story")?.Cine != true
            && !(g.Mode == "flight" && (g.Get<Flight>("flight")?.Locked == true || heads is { On: true, Locked: true }));
        // Power given away makes the beam faster.
        var more = dt * (heads?.Boost("beam") ?? 1);
        var down = g.Input.Held("scan") > 0.3;
        if (!down) Jammed = false;
        var held = ok && down && !Jammed;
        if (held != Active)
        {
            Active = held;
            g.Events.Emit(held ? "scan:start" : "scan:stop", new BeamEvent(Current?.Id));
        }
        if (!ok) Current = null;
        else if (held || _n++ % 6 == 0) Pick();

        if (Current is { } c && held)
        {
            _empty = 0;
            if (c.Beam is { } beam)
            {
                beam(more);
                Progress = c.Fill?.Invoke() ?? 0;
            }
            else
            {
                Progress += more / (c.Time ?? (c.Life ? 2.6 : 1.6));
                if (Progress >= 1) Finish(c);
            }
        }
        else
        {
            Progress = Math.Max(0, Progress - dt * 1.5);
            _empty = held ? _empty + dt : 0;
        }
        Show(ui);
    }

    private void Pick()
    {
        var o = g.View.Pos;
        var f = new DVec3(0, 0, -1).Rotate(g.View.Quat);
        var fly = g.Mode is "flight" or "cruise";
        var heads = g.Crew?.Heads;
        var head = heads is { On: true } ? heads.Head : null;
        var hidden = g.World.Ref.R - 3000;
        ScanPoint? best = null;
        var bestScore = 1e9;
        foreach (var p in _points.Values)
        {
            if (Done.Contains(p.Id) || (Fight && p.Beam is null) || (p.Enabled is { } enabled && !enabled())) continue;
            if (p.Pos() is not { } q) continue;
            var d = q - o;
            var l = d.Length;
            if (l > p.Range()) continue;
            d /= l == 0 ? 1 : l;
            var angle = Math.Acos(Math.Min(1, Math.Max(-1, d.Dot(f))));
            var tolerance = Math.Max(0.09, Math.Atan(p.Radius / Math.Max(l, 0.1)));
            var k = p.Miss?.Invoke() ?? angle / tolerance;
            if (k > 1 && (p.Miss is not null || l > p.Radius * 1.2)) continue;
            // Hidden behind the body; its own centre does not count.
            if (fly && l > 5e4 && q != DVec3.Zero)
            {
                var t = -o.Dot(d);
                if (t > 0 && t < l && o.AddScaled(d, t).Length < hidden) continue;
            }
            // The hull is in the way.
            if (head is { } h && p.Beam is null && !heads!.Sees(q, h)) continue;
            var score = k + (p.Log.StartsWith("body_", StringComparison.Ordinal) ? 1.2 : 0) - (p == Current ? 0.2 : 0);
            if (score >= bestScore) continue;
            bestScore = score;
            best = p;
        }
        if (best == Current) return;
        Current = best;
        Progress = 0;
    }

    private void Finish(ScanPoint c)
    {
        Progress = 0;
        Done.Add(c.Id);
        Current = null;
        g.Get<Logbook>("log")?.Unlock(c.Log);
        g.Events.Emit("scanned", new Scanned(c.Id, c.Life));
        try
        {
            c.Done?.Invoke();
        }
        catch (Exception e)
        {
            g.Warn($"scan {c.Id}", e);
        }
    }

    /// <summary>Co-op: R belongs to a task of one's own right now (checking a seal, measuring the ground), so no target is missing.</summary>
    private bool Keyed() => g.Crew is not null && g.Get<IStoryGoal>("story")?.Goal is { Kind: "key", Id: "scan" };

    private void Show(IUi? ui)
    {
        var c = Current;
        string? text = null, label = null;
        if (Jammed) text = Loc.L("Strahl überlastet: Taste loslassen", "Beam overloaded: let go of the key");
        else if (c?.Beam is not null) text = c.Label() is { Length: > 0 } own ? own : null;
        else if (c is not null)
        {
            text = Active ? Loc.L("Messe: ", "Scanning: ") : Loc.L("Vermessen: ", "Scan: ");
            label = c.Label();
        }
        else if (_empty > 0.4 && g.Get<IIce>("ice")?.State != "läuft" && !Keyed()) text = Loc.L("Kein Messziel im Strahl", "Nothing to scan in the beam");
        var bare = !Jammed && c?.Idle?.Invoke() == true;
        (string? Text, string? Label, bool Bare, double Step) now = text is null ? default : (text, label, bare, MathX.Round(Progress * 50));
        if (now == _shown) return;
        _shown = now;
        ui?.Prompt("scan", text is null ? null : text + label,
            text is null ? null : bare ? new PromptOpts() : new PromptOpts("R", c is not null && !Jammed ? Progress : null));
    }
}
