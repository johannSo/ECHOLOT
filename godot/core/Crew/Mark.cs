using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World;

namespace Echolot.Core.Crew;

/// <summary>What the display at the head shows about the last landing spot.</summary>
/// <param name="T">Game time in s.</param>
public readonly record struct Verdict(string Text, bool Ok, double T);

/// <summary>
/// Port of src/crew/mark.ts: landing spot chosen at the heads, with a verdict (CREW.md 5.5). Every computer judges by itself,
/// from the same terrain; if the mark counts, it is the target for everybody, also for the autopilot.
/// </summary>
public sealed class Mark(GameCore g) : IMark
{
    /// <summary>
    /// Slope in rad: below it the ship stands calmly; it can touch down up to 0.36 (flight). Site = distance to what is built, m;
    /// Far = distance to where the story wants to land, m.
    /// </summary>
    public const double Slope = 0.17, Site = 14, Far = 160;

    /// <summary>
    /// Here everybody works after the landing (anchor, stand-in in m east/north as in the stages): if the ship stood on it, the
    /// ladder would be in front of the thing. Also counts while the place is still loading.
    /// </summary>
    private static readonly Dictionary<string, (string Anchor, double East, double North)> Work = new()
    {
        ["daedalus"] = ("rack", 22, 14), ["conamara"] = ("capsule", 55, 25), ["damascus"] = ("crack", 45, 40), ["ligeia"] = ("shore", 60, 40), ["triton_feld"] = ("klopfer", 26, 46),
    };

    private const double WorkRoom = 24;

    /// <summary>Points of the place where the story wants to land.</summary>
    private sealed record Around(string Id, Func<DVec3?> Pad, Func<DVec3?>? Work);

    private readonly GameCore g = g;
    private DVec3? _pos;
    private Func<DVec3?>? _at;
    private bool _shown;
    private Around? _around;

    public string Name => "mark";

    /// <summary>Last verdict in words, for the display at the head.</summary>
    public Verdict? Verdict { get; private set; }

    private IStoryGoal? Story => g.Get<IStoryGoal>("story");

    public GameTask Init()
    {
        g.Events.On("touchdown", _ => Down());
        g.Events.On("story", _ => Clear());
        return GameTask.Completed;
    }

    public void OnRef(string from, string to) => Clear();

    public Func<DVec3?>? Landing() => _pos is null ? null : _at ??= () => _pos;

    public void Clear()
    {
        _pos = null;
        if (!_shown) return;
        _shown = false;
        g.Ui?.Marker("landung", null);
    }

    /// <summary>Is a landing place being looked for?</summary>
    private bool Wanted()
    {
        if (g.Mode != "flight" || g.Ship.Landed || g.Terrain is null || g.SurfaceId != g.World.Ref.Id || !g.World.Ref.Landable) return false;
        return Story is { } s && (s.LandTarget is not null || s.Goal?.Kind == "land" || s.Done);
    }

    public bool Take(int from, in DVec3 pos)
    {
        if (!Wanted()) return false;
        Member? m = null;
        for (var i = 0; i < g.Crew!.Members.Count; i++) if (g.Crew.Members[i].Slot == from) m = g.Crew.Members[i];
        if (m is null || m.Lost || m.Body is not null || !double.IsFinite(pos.LengthSq) || pos.LengthSq == 0) return false;
        var up = pos.Normalized();
        var p = up * (g.World.Ref.R + g.Terrain!.HeightAt(up));
        if (Judge(p) is { } no)
        {
            if (!m.Me) return false;
            Verdict = new Verdict(no, false, g.Time);
            g.Ui?.Notify(no);
            return false;
        }
        _pos = p;
        var good = Loc.L("Flach genug", "Flat enough");
        if (m.Me) Verdict = new Verdict(good, true, g.Time);
        g.Ui?.Notify(m.Me ? good : $"{m.Name}: {Loc.L("Hier landen. Flach genug", "Land here. Flat enough")}");
        // Lower down the autopilot does not look for another place any more.
        if (g.Crew.Pilot && g.Get<Flight>("flight")?.Auto is { Remote: false } auto && g.Ship.RadarAlt > 60) auto.Target = p;
        if (Story?.LandTarget is not null) return true;
        _shown = true;
        g.Ui?.Marker("landung", new MarkerDef(Landing()!, Loc.L("Landeplatz", "Landing spot"), "target", 15));
        return true;
    }

    /// <summary>Null = good, otherwise the reason.</summary>
    private string? Judge(in DVec3 p)
    {
        var t = g.Terrain!;
        var around = Place(Story?.LandPlace);
        if (around?.Pad() is { } pad && pad.DistanceTo(p) > Far) return Loc.L("Zu weit weg", "Too far");
        if (t.SeaLevel is { } sea && p.Length - g.World.Ref.R < sea + 0.5) return Loc.L("Da ist kein fester Boden", "There is no solid ground there");
        if (Solid(p) || (around?.Work?.Invoke() is { } work && work.DistanceTo(p) < WorkRoom)) return Loc.L("Zu nah an der Station", "Too close to the site");
        // Below the whole ship, not only in the middle.
        var up = p.Normalized();
        var slope = Math.Acos(Math.Min(1, t.NormalAt(p, 5).Dot(up)));
        var e = new DVec3(up.Z, 0, -up.X);
        e = e.LengthSq < 1e-6 ? DVec3.UnitX : e.Normalized();
        var f = up.Cross(e);
        for (var k = 0; k < 4; k++)
        {
            var a = k * Math.PI / 2;
            var q = p.AddScaled(e, Math.Cos(a) * 5).AddScaled(f, Math.Sin(a) * 5);
            slope = Math.Max(slope, 0.8 * Math.Acos(Math.Min(1, t.NormalAt(q, 3).Dot(up))));
        }
        return slope > Slope ? Loc.L("Zu steil", "Too steep") : null;
    }

    private Around? Place(string? id)
    {
        if (id is null) return null;
        if (_around?.Id == id) return _around;
        var site = new SiteRef(g, id);
        // The same point as Ctx.Pad.
        var pad = site.At("landing", 0, id switch { "daedalus" => -90, "triton_feld" => -80, _ => 0 }, 0);
        return _around = new Around(id, pad, Work.TryGetValue(id, out var w) ? site.At(w.Anchor, w.East, w.North) : null);
    }

    /// <summary>Buildings of the place, posts, machines closer than allowed.</summary>
    private bool Solid(in DVec3 p)
    {
        if (g.Get<Eva>("eva") is { } eva)
        {
            foreach (var c in eva.Colliders)
            {
                // Rocks and caves are ground, not a building.
                if (c.Radius <= 60 && c.Center.DistanceTo(p) < c.Radius + Site) return true;
            }
        }
        if (g.Get<Machines>("machines") is not { } machines) return false;
        foreach (var x in machines.List) if (x.Placed && x.Pos.DistanceTo(p) < Site) return true;
        return false;
    }

    private void Down()
    {
        if (_pos is not { } p) return;
        var up = p.Normalized();
        var d = g.Ship.Pos - p;
        var m = MathX.Round(d.AddScaled(up, -d.Dot(up)).Length);
        if (m < 400) g.Ui?.Notify(m < 2 ? Loc.L("Genau auf der Marke", "Right on the mark") : Loc.L($"{m} m neben der Marke", $"{m} m from the mark"));
        if (_shown) Clear();
    }
}
