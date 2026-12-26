using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Story.Coop;

/// <summary>Marker that <see cref="CrewCtx.Track"/> shows outside.</summary>
public sealed record TrackMark(Func<DVec3?> Pos, string Label, string Kind = "goal", string Id = "goal", bool? Edge = null, double Min = 0);

// Travelling, landing, walking.
public sealed partial class CrewCtx
{
    /// <summary>Longest cruise that waits for talk and finds, s.</summary>
    private const double LongestTrip = 110;

    /// <summary>
    /// A place for all: latitude, longitude, height above the ground, body. The result stands on the local terrain. The
    /// body belongs to it: whoever is just coming back still stands where their save game was.
    /// </summary>
    public async GameTask<Func<DVec3?>> Place(string key, Func<DVec3?> find)
    {
        var g = G;
        var v = await Decide(key, () =>
        {
            if (find() is not { } p || g.Terrain is not { } terrain) return null;
            var (lat, lon) = MathX.DirToLatLon(p);
            return [lat, lon, p.Length - g.World.Ref.R - terrain.HeightAt(MathX.LatLonToDir(lat, lon)), IndexOf(g.World.Ref.Id)];
        }, v => find() is { } p && v.Length == 4 && BodyAt(v[3]) == g.World.Ref.Id && Math.Abs(v[2]) < 500
            && MathX.LatLonToDir(v[0], v[1]).AngleTo(p) * g.World.Ref.R < 100);
        var body = v.Length == 4 ? BodyAt(v[3]) : null;
        if (body is null) return () => null;
        var dir = MathX.LatLonToDir(v[0], v[1]);
        var up = v[2];
        return () => g.World.Ref.Id == body && g.Ground is { } ground ? dir * (g.World.Ref.R + ground.HeightAt(dir) + up) : null;
    }

    internal static int IndexOf(string body)
    {
        for (var i = 0; i < Bodies.All.Count; i++) if (Bodies.All[i].Id == body) return i;
        return -1;
    }

    /// <summary>Id of the body with this number out of the network, or null.</summary>
    internal static string? BodyAt(double i) => i >= 0 && i < Bodies.All.Count && double.IsInteger(i) ? Bodies.All[(int)i].Id : null;

    /// <summary>
    /// Cruise, approach and landing take the same time for all: whoever is still catching up here has nothing left to catch
    /// up on, and after 1.5 s gets everything to see, hear and do again.
    /// </summary>
    private Action Caught()
    {
        double t = 0;
        return () =>
        {
            if (Fast && (t += S.Dt) > 1.5) Crew.Fast = false;
        };
    }

    public override GameTask Travel(string body, string? place = null, string? text = null, string[]? depart = null, string[]? near = null) =>
        Travel(body, place, text, depart, near, within: null);

    /// <summary>T works only at the controls; whoever does not fly reads what they are waiting for.</summary>
    /// <param name="depart">Said when the cruise begins.</param>
    /// <param name="near">Said shortly before the arrival.</param>
    /// <param name="within"><paramref name="near"/> by distance instead of time: said as soon as less than First m are left and nobody speaks; with less than Last it stays unsaid.</param>
    /// <param name="close">Begins with <paramref name="near"/>.</param>
    /// <param name="trip">Own length of the cruise in s.</param>
    /// <param name="stop">Ends the travelling early.</param>
    /// <param name="find">Something to find on this cruise.</param>
    /// <param name="talk">Further lines that have to fit in.</param>
    /// <param name="after">The find waits for this too.</param>
    public async GameTask Travel(string body, string? place = null, string? text = null, string[]? depart = null, string[]? near = null,
        (double First, double Last)? within = null, Action? close = null, Func<double>? trip = null, Func<bool>? stop = null,
        FindId? find = null, string[]? talk = null, Func<bool>? after = null)
    {
        if (At(body, place)) return;
        var c = Crew;
        S.Nav = new TravelTarget(body, place);
        if (depart is not null || find is not null)
        {
            string[] lines = [.. depart ?? [], .. near ?? [], .. talk ?? []];
            S.Trip = trip ?? (() => Math.Min(LongestTrip, c.Finds.CruiseSeconds(lines, find is null ? 0 : 1) + (S.Radio.Busy ? 7 : 0)));
            AtEnd(() => S.Trip = null);
        }
        bool said = false, isNear = false;
        if (find is { } id) Jobs.Find(this, id, () => (said || depart is null) && (after is null || after()));
        Goal(new Goal { Kind = "travel", Body = body, Place = place });
        Objective(text ?? Loc.L($"Kurs auf {Bodies.Get(body).Name}", $"Course for {StorySystem.InText(body)}"), Txt.Live(TravelHint));
        var caught = Caught();
        await Until(() =>
        {
            if (G.Get<Cruise>("cruise") is { Active: true } cruise && cruise.Target?.Body == body)
            {
                caught();
                if (!said && depart is not null)
                {
                    said = true;
                    S.Radio.Say(depart);
                }
                if (!isNear && near is not null && (within is { } w ? cruise.Remaining < w.First && (!S.Radio.Busy || cruise.Remaining < w.Last) : cruise.Progress > 0.74))
                {
                    isNear = true;
                    if (within is { } late && cruise.Remaining < late.Last) foreach (var line in near) S.Radio.Heard.Add(line);
                    else S.Radio.Say(near);
                    close?.Invoke();
                }
            }
            return At(body, place) || stop?.Invoke() == true;
        });
        S.Nav = null;
        S.Trip = null;
        Goal(new Goal { Kind = "wait" });
        Objective();
        // Joined late: the cruise is over, the lines count as heard.
        if (!said && depart is not null) foreach (var line in depart) if (!Extra.Contains(line)) S.Radio.Heard.Add(line);
    }

    private string? TravelHint()
    {
        if (G.Mode == "eva") return Loc.L("Zurück an Bord, dann Reiseflug", "Back on board, then cruise");
        if (G.Mode == "cruise") return null;
        if (!Crew.Pilot) return Loc.L("Der Pilotensitz startet den Reiseflug", "The pilot starts the cruise");
        var launch = S.CanLaunch();
        if (G.Ship.Landed) return Loc.L("LEER  Abheben, danach T  Reiseflug", "LEER  lift off, then T  cruise");
        return launch.Ok ? Loc.L("T  Reiseflug starten   ·   M  Systemkarte", "T  start cruise   ·   M  system map") : launch.Reason;
    }

    /// <summary>The ship stands within walking distance of the place.</summary>
    private bool There(string place, Func<DVec3?> pad, double max = 450) => At(Places.Get(place).Body) && G.Ship.Landed && Dist(pad) < max;

    public override GameTask Land(string place, double max = 450, string? low = null, string? text = null) => Land(place, max, low, text, stop: null);

    /// <summary>As in solo play, seen from the ship for all; the mark of a head counts as the landing place (CREW.md 5.5).</summary>
    public async GameTask Land(string place, double max = 450, string? low = null, string? text = null, Func<bool>? stop = null)
    {
        var s = G.Ship;
        var c = Crew;
        var p = Places.Get(place);
        var pad = Pad(place);
        Func<DVec3?> target = () => c.Mark.Landing()?.Invoke() ?? pad();
        var isLow = false;
        while (true)
        {
            if (!At(p.Body)) await Travel(p.Body, place, stop: stop);
            if (stop?.Invoke() == true || There(place, pad, max))
            {
                S.LandTarget = null;
                S.LandPlace = null;
                c.Mark.Clear();
                return;
            }
            Marker("goal", target, p.Name);
            if (s.Landed)
            {
                Goal(new Goal { Kind = "liftoff" });
                Objective(
                    Txt.Live(() => Loc.L($"Zu weit entfernt: {MathX.FormatDistance(Dist(pad))} bis {p.Name}", $"Too far away: {MathX.FormatDistance(Dist(pad))} to {p.Name}")),
                    Txt.Live(() => c.Pilot ? Loc.L("LEER  Abheben   ·   B  Landeautomatik zum Ziel", "LEER  lift off   ·   B  autoland at the target") : null));
                await Until(() => !s.Landed || !At(p.Body) || stop?.Invoke() == true);
            }
            else
            {
                Goal(new Goal { Kind = "land", Place = place, Pos = target });
                Objective(text ?? Loc.L($"Landen: {p.Name}", $"Land: {p.Name}"), Txt.Live(LandHint));
                var caught = Caught();
                await Until(() =>
                {
                    caught();
                    S.LandTarget = target;
                    S.LandPlace = place;
                    // The autopilot was already on before there was a target.
                    if (c.Pilot && s.RadarAlt > 700 && G.Get<Flight>("flight")?.Auto is { Target: null, Remote: false } auto) auto.Target = target();
                    if (!isLow && s.Alt < 7000 && low is not null)
                    {
                        isLow = true;
                        S.Radio.Say(low);
                    }
                    return s.Landed || !At(p.Body) || stop?.Invoke() == true;
                });
            }
            Marker("goal", null);
            S.LandTarget = null;
            S.LandPlace = null;
        }
    }

    private string LandHint()
    {
        var s = G.Ship;
        if (!Crew.Pilot) return Loc.L("3  Bauchkopf: Landeplatz suchen   ·   K  markieren", "3  belly head: find a landing spot   ·   K  mark");
        if (G.Terrain is null) return Loc.L("W  Zum Marker fliegen   ·   X  Bremse", "W  fly to the marker   ·   X  brake");
        if (s.Alt > 9000) return Loc.L("Zum Marker sinken   ·   B  Landeautomatik", "Descend to the marker   ·   B  autoland");
        return s.GearTarget < 0.5
            ? Loc.L("G  Fahrwerk ausfahren   ·   B  Landeautomatik", "G  lower landing gear   ·   B  autoland")
            : Loc.L("C  sinken   ·   LEER  steigen   ·   B  Automatik", "C  descend   ·   LEER  climb   ·   B  autoland");
    }

    /// <summary>Task for all who still sit inside.</summary>
    private void ExitGoal()
    {
        Goal(new Goal { Kind = "exit" });
        Objective(Loc.L("Aussteigen", "Step outside"), Loc.L("F  Schleuse öffnen", "F  open the airlock"));
    }

    /// <summary>
    /// Task on foot without its own <see cref="Track"/>: call the result in every frame. Whoever sits on board (again) is
    /// sent outside first; outside <paramref name="set"/> sets goal and objective. True forces that once more.
    /// </summary>
    public Action<bool> Outdoors(Action set)
    {
        bool? was = null;
        return redo =>
        {
            var outside = Eva?.Active == true;
            if (outside == was && !redo) return;
            was = outside;
            if (outside || !G.Ship.Landed) set();
            else ExitGoal();
        };
    }

    public override GameTask OnFoot(string place) => OnFoot(place, 450);

    /// <summary>Done as soon as anybody is outside.</summary>
    public async GameTask OnFoot(string place, double max = 450)
    {
        var body = Places.Get(place).Body;
        var pad = Pad(place);
        Func<bool> outside = () => Crew.AnyOut() && G.World.Ref.Id == body;
        while (!outside())
        {
            await Land(place, max, stop: outside);
            if (outside()) break;
            ExitGoal();
            await Until(() => outside() || !There(place, pad, max));
            Objective();
        }
    }

    private enum Where { Outside, Aboard, Away }

    /// <summary>
    /// Shows a goal until <paramref name="done"/> holds: outside the task, on board the way out. If nobody is outside and
    /// the ship is not there, it has to land first.
    /// </summary>
    /// <param name="goal">May change, but has to return the same object as long as it holds.</param>
    public async GameTask Track(Func<bool> done, string place, Func<Goal> goal, Txt text, Txt hint = default, TrackMark? mark = null)
    {
        var pad = Pad(place);
        while (!done())
        {
            var where = Now();
            if (where == Where.Away)
            {
                await Land(place, stop: () => done() || Now() != Where.Away);
                await Until(() => true);
                continue;
            }
            Goal? shown = null;
            if (where == Where.Outside)
            {
                Objective(text, hint);
                if (mark is not null) Marker(mark.Id, mark.Pos, mark.Label, mark.Kind, mark.Min, mark.Edge);
            }
            else
            {
                ExitGoal();
            }
            await Until(() =>
            {
                if (done()) return true;
                if (where == Where.Outside && goal() is var next && next != shown) Goal(shown = next);
                return Now() != where;
            });
            if (mark is not null) Marker(mark.Id, null);
        }

        Where Now() => Eva?.Active == true ? Where.Outside : Crew.AnyOut() || There(place, pad) ? Where.Aboard : Where.Away;
    }

    /// <summary>Walking there: the first one counts, then up to 3 s of waiting for the others, 8 s if somebody is closer than 40 m.</summary>
    public async GameTask<Rec> Go(string key, string place, Func<DVec3?> pos, double r, string text, string label = "", Txt hint = default)
    {
        var c = Crew;
        var had = c.Rec(key) is not null;
        var walk = new Goal { Kind = "walk", Pos = pos, R = r };
        var said = false;
        double t = 0;
        await Track(() =>
        {
            if (had) return true;
            if (Due(key) is not null) return All();
            if (!said && Reach(pos, r))
            {
                said = true;
                c.Claim(key);
            }
            return false;
        }, place, () => walk, text, hint, new TrackMark(pos, label.Length > 0 ? label : text));
        Objective();
        return c.Rec(key) ?? new Rec(c.Me, []);

        bool All()
        {
            if (pos() is not { } p || c.Fast) return true;
            bool late = false, close = false;
            foreach (var m in c.Active)
            {
                if (m.Body is not { Dive: false } body) continue;
                var d = body.Pos.DistanceTo(p);
                if (d < r + 2) continue;
                late = true;
                close |= d < 40 + r;
            }
            return !late || (t += S.Dt) > (close ? 8 : 3);
        }
    }

    public override GameTask Aboard(string? text = null, Func<string?>? hint = null) => Aboard(text, hint, "an_bord");

    /// <summary>Done when all active players are on board and somebody sits at the controls (CREW.md 7.3). The launch fetches those who are away.</summary>
    /// <param name="most">A way back on which nothing is left to do takes at most so many seconds: then it goes on for all on board.</param>
    public async GameTask Aboard(string? text = null, Func<string?>? hint = null, string key = "an_bord", double most = double.PositiveInfinity)
    {
        var c = Crew;
        var eva = Eva;
        bool? was = null;
        double gone = 0;
        await Until(() =>
        {
            if (c.Rec(key) is not null) return true;
            if (!Fast) gone += S.Dt;
            if (c.Host && (Ready() || gone > most))
            {
                c.Settle(key, new Rec(c.Me, []));
                return true;
            }
            var outside = eva?.Active == true;
            if (outside == was) return false;
            was = outside;
            if (outside) Outside(eva!);
            else Inside();
            return false;
        });
        Marker("goal", null);
        Objective();
        Goal(new Goal { Kind = "wait" });
        if (eva is { Active: true, Busy: false }) _ = eva.Enter();
        await Until(() => eva?.Active != true && G.Mode != "eva", 12);

        bool Ready()
        {
            var pilot = false;
            foreach (var m in c.Members) pilot |= m.Station == Station.Pilot && !m.Lost;
            return pilot && !Waiting();
        }

        bool Waiting()
        {
            foreach (var m in c.Active) if (m.Body is { Dive: false }) return true;
            return false;
        }

        void Outside(IEva e)
        {
            Goal(new Goal { Kind = "enter" });
            Marker("goal", () => e.HatchPos(), "Kormoran", "ship");
            Objective(text ?? Loc.L("Zurück zur Kormoran", "Back to the Kormoran"), Txt.Live(() => hint?.Invoke() ?? (e.Pos.DistanceTo(e.HatchPos()) < 8
                ? Loc.L("F  Einsteigen an der Leiter", "F  climb aboard at the ladder")
                : Loc.L("Die Leiter ist links am Bug", "The ladder is on the left, by the bow"))));
        }

        void Inside()
        {
            Goal(new Goal { Kind = "wait" });
            Marker("goal", null);
            Objective(Txt.Live(() =>
            {
                if (!Waiting()) return c.Pilot ? null : Loc.L("Der Pilotensitz ist frei", "The pilot's seat is free");
                var names = Names(c.Active.Where(m => m.Body is { Dive: false }));
                return Loc.L($"Noch draußen: {names}", $"Still outside: {names}");
            }), Txt.Live(() => Waiting()
                ? c.Pilot ? Loc.L("LEER  Start in 10 Sekunden", "LEER  launch in 10 seconds") : null
                : c.Pilot ? null : Loc.L("1  Platz nehmen", "1  take the seat")));
        }
    }

    public override GameTask Later(string text, double hours) => Later(text, hours, "spaeter");

    /// <summary>Jump in time while the picture is black: the host sets the clock, all see the same sentence.</summary>
    public async GameTask Later(string text, double hours, string key = "spaeter")
    {
        var w = G.World;
        Func<double[], bool> fits = v => v.Length == 1 && v[0] >= w.Jd - 1 && v[0] <= w.Jd + hours / 24 + 1;
        var v = await Decide(key, () => [w.Jd + hours / 24], fits);
        var to = fits(v) ? v[0] : w.Jd + hours / 24;
        if (Fast)
        {
            Set();
            return;
        }
        await Ext(S.Fade(0, 1.4), 4);
        Set();
        base.Title(text, null, 3.2);
        await Delay(3.6);
        await Ext(S.Fade(1, 1.6), 4);

        void Set()
        {
            if (to <= w.Jd) return;
            w.Jd = to;
            w.Update(0);
        }
    }

    /// <summary>Discoveries belong to all: goes on as soon as more than half of those outside are closer than r, after <paramref name="max"/> s at the latest.</summary>
    public async GameTask Gather(string key, Func<DVec3?> pos, double r = 25, double max = 25)
    {
        await Once(key, () =>
        {
            var outside = 0;
            foreach (var m in Crew.Active) if (m.Body is { Dive: false }) outside++;
            return outside > 0 && CountNear(pos, r) > outside / 2.0;
        }, timeout: max);
    }

    private int CountNear(Func<DVec3?> pos, double r)
    {
        if (pos() is not { } p) return 0;
        var n = 0;
        foreach (var m in Crew.Active) if (m.Body is { Dive: false } body && body.Pos.DistanceTo(p) < r) n++;
        return n;
    }

    /// <summary>Slots of the active players whose figure is closer to a place than r.</summary>
    public IReadOnlyList<int> Near(Func<DVec3?> pos, double r) =>
        pos() is { } p ? [.. Crew.Active.Where(m => m.Body is { Dive: false } body && body.Pos.DistanceTo(p) < r).Select(m => m.Slot)] : [];
}
