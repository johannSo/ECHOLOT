using System.Text.Json.Nodes;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story.Coop;
using Echolot.Core.Story.Missions;
using Echolot.Core.World;

namespace Echolot.Core.Story;

// Navigation, accidents, and what the display shows of the story.
public sealed partial class StorySystem
{
    // ---------- Navigation ----------

    /// <summary>Is the course cleared? The outer system opens with the story.</summary>
    public Permission CanTravel(string body, string? place = null)
    {
        if (Bodies.Find(body) is not { } b) return new Permission(false, Loc.L("Unbekanntes Ziel", "Unknown destination"));
        if (Done || Nav?.Body == body) return new Permission(true);
        var n = Index;
        var need = Opens.TryGetValue(body, out var own) ? own : b.Parent is not (null or "sun") && Opens.TryGetValue(b.Parent, out var parent) ? parent : 2;
        if (n == 0 && body != "moon") need = Math.Max(need, 1);
        if (place is not null && Places.Find(place)?.Mission is { } mission) need = Math.Max(need, MissionList.IndexOf(mission));
        if (n >= need) return new Permission(true);
        return new Permission(false, need switch
        {
            >= 99 => Loc.L("So weit reicht unser Treibstoff erst nach Abschluss der Mission.", "Our fuel won't stretch that far until the mission is complete."),
            <= 3 when need <= 2 || n < 2 => Loc.L("Erst der Speicherkern vom Mond. Darmstadt wartet.", "First the memory core from the Moon. Darmstadt is waiting."),
            3 => Loc.L("Candor Chasma kommt nach der Venus. Erst die Vergleichsmessung dort.", "Candor Chasma comes after Venus. First the comparison reading at Venus."),
            5 when n == 4 => Loc.L("Erst unter Jupiters Wolken. Danach ist Europa dran.", "Below Jupiter's clouds first. Europa comes after that."),
            <= 5 => Loc.L("Darmstadt gibt Jupiter erst frei, wenn die Peilung steht.", "Darmstadt won't clear us for Jupiter until we have the bearing."),
            <= 7 => Loc.L("Dorthin haben wir noch keinen Grund. Folge zuerst dem Signal.", "We have no reason to go there yet. Follow the signal first."),
            _ => Loc.L("Zu weit draußen. Folge zuerst dem Echo.", "Too far out. Follow the echo first."),
        });
    }

    /// <summary>Ready for the cruise?</summary>
    public Permission CanLaunch()
    {
        var s = G.Ship;
        if (G.Crew is { } crew && G.Mode != "eva")
        {
            foreach (var m in crew.Active) if (m.Body is { Dive: false }) return new Permission(false, Loc.L("Erst müssen alle an Bord sein.", "Everyone has to be on board first."));
        }
        if (G.Mode == "eva") return new Permission(false, Loc.L("Erst zurück an Bord.", "Back on board first."));
        if (Step == "m0" && Stage is { Id: not "kurs" })
        {
            return new Permission(false, Stage.Id == "boot"
                ? Loc.L("Erst die Bordsysteme hochfahren.", "Power up the ship's systems first.")
                : Loc.L("Erst die Einweisung abschließen.", "Finish the briefing first."));
        }
        if (s.Landed) return new Permission(false, Loc.L("LEER  Abheben, danach T  Reiseflug", "LEER  lift off, then T  cruise"));
        if (G.World.Ref.Landable && s.Alt < 4000)
        {
            var km = Loc.Dec(s.Alt / 1000);
            return new Permission(false, Loc.L($"Auf 4 km steigen, dann T  Reiseflug ({km} km)", $"Climb to 4 km, then T  cruise ({km} km)"));
        }
        return new Permission(G.Mode == "flight");
    }

    /// <summary>Starts a cruise; says why not if that is impossible.</summary>
    public bool Travel(TravelTarget t)
    {
        if (G.Mode == "cruise") return false;
        if (G.Crew is { Pilot: false }) return Bord.Suggest(t);
        var allowed = CanTravel(t.Body, t.Place);
        if (allowed.Ok) allowed = CanLaunch();
        if (!allowed.Ok)
        {
            if (allowed.Reason is not null) Note(allowed.Reason);
            return false;
        }
        if (t.Place is null && Nav?.Body == t.Body) t = Nav;
        if (t.Body == G.World.Ref.Id && t.Place is null)
        {
            Note(Loc.L($"Wir sind schon bei {Bodies.Get(t.Body).Name}.", $"We're already at {InText(t.Body)}."));
            return false;
        }
        Autosave();
        G.Get<Flight>("flight")?.CancelAuto();
        return G.Get<Cruise>("cruise") is { } cruise && cruise.Start(t, TripSeconds(cruise, t.Body));
    }

    /// <summary>Crew: the cruise of the story lasts as long as its conversation; null = as always.</summary>
    private double? TripSeconds(Cruise cruise, string body) =>
        G.Crew is not null && Trip is { } trip && Nav?.Body == body && body != G.World.Ref.Id ? Math.Max(cruise.Estimate(body).Dist < 3e9 ? 22 : 36, trip()) : null;

    // ---------- Accident ----------

    private async GameTask Crash()
    {
        if (Recovering || G.Crew is { Pilot: false }) return;
        Recovering = true;
        var s = G.Ship;
        var flight = G.Get<Flight>("flight");
        if (flight is not null) flight.Locked = true;
        G.Pipeline.Hurt = 1;
        flight?.AddShake(1.6);
        Cue("crash");
        await Fade(0, 0.35);
        await SysDelay(1.5);
        s.Landed = false;
        flight?.Place(s.Pos.Normalized(), Math.Min(3500, G.World.Ref.R * 0.02 + 600));
        s.Gear = s.GearTarget = 1;
        s.Fuel = Math.Max(0.45, s.Fuel);
        flight?.CancelAuto();
        await SysDelay(0.3);
        G.Pipeline.Hurt = 0;
        if (flight is not null) flight.Locked = false;
        Recovering = false;
        _ = Fade(1, 1.2);
        if (G.Crew is not { } crew) _ = Radio.Say("bark_crash");
        else if (crew.Host) Radio.Shout("bark_crash");
    }

    // ---------- Display ----------

    public void SetObjective(Txt text = default, Txt hint = default)
    {
        _text = text;
        _hint = hint;
        ShowObjective();
    }

    /// <summary>The player has left the place of the stage: where to go back to.</summary>
    public TravelTarget? Away => _away;

    public Goal ActiveGoal => _wayBack ?? Goal;

    private void SetAway(TravelTarget? target)
    {
        _away = target;
        // One object as long as the player is away: the guide takes another one for a new goal.
        _wayBack = target is null ? null : new Goal { Kind = "travel", Body = target.Body, Place = target.Place };
    }

    /// <summary>Briefing, taking a bearing, silence: no side tasks (measuring bodies) are offered.</summary>
    public bool Lesson => (Step == "m0" && Stage?.Id != "kurs") || Goal.Kind is "quiet" or "still" or "aim";

    private void CheckAway()
    {
        var at = Stage?.At;
        var off = at is not null && Running && G.World.Ref.Id != at.Body && G.Mode is ("flight" or "cruise" or "eva")
            && (Nav is null || ReferenceEquals(Nav, _away));
        if (off && _away is null)
        {
            Nav = at;
            SetAway(at);
        }
        else if (!off && _away is not null)
        {
            if (ReferenceEquals(Nav, _away)) Nav = null;
            SetAway(null);
        }
    }

    private void ShowObjective()
    {
        if (_away is not null)
        {
            ShowWayBack(_away);
            return;
        }
        var text = _text.Now;
        var hint = _hint.Now;
        if (!string.IsNullOrEmpty(text)) hint = G.Get<Guide>("guide")?.Hint(hint) ?? hint;
        var now = new Display("goal", text, hint);
        if (now == _shown) return;
        _shown = now;
        G.Ui?.Objective(text, hint);
        G.Events.Emit("objective", new ObjectiveChange(text, hint));
    }

    private void ShowWayBack(TravelTarget away)
    {
        var name = (string)Bodies.Get(away.Body).Name;
        var now = new Display("away", name, null, G.Ship.Landed, G.Mode == "eva");
        if (now == _shown) return;
        _shown = now;
        G.Ui?.Objective(Loc.L($"Zurück: {name}", $"Back to {InText(away.Body)}"),
            now.OnFoot ? Loc.L("Zurück an Bord, dann Reiseflug", "Back on board, then cruise")
            : now.Landed ? Loc.L("LEER  Abheben, danach T  Reiseflug", "LEER  lift off, then T  cruise")
            : Loc.L("T  Reiseflug   ·   M  Systemkarte", "T  cruise   ·   M  system map"));
    }

    /// <summary>Gentle lead of the view in wide pictures. With a weight below 1 the player keeps control.</summary>
    public void Look(Func<DVec3?>? at, double weight = 0.6, double fov = 0.86)
    {
        _look = at;
        _lookWant = at is null ? 0 : weight;
        if (at is not null) _lookFov = fov;
    }

    public DVec3? LookAt => _look?.Invoke();

    private void LeadView(double dt)
    {
        var v = G.View;
        _lookNow = MathX.Damp(_lookNow, _lookWant, 0.9, dt);
        if (_lookNow < 0.003) return;
        if (_look?.Invoke() is { } p)
        {
            var d = p - v.Pos;
            if (d.LengthSq > 0.01) _lastDir = d.Normalized();
        }
        var up = G.Mode is "eva" or "dive" ? v.Pos.Normalized() : DVec3.UnitY.Rotate(v.Quat);
        v.Quat = TurnView(v.Quat, _lastDir, up, MathX.Saturate(_lookNow));
        v.Fov *= 1 + (_lookFov - 1) * Math.Min(1, _lookNow / 0.6);
    }

    /// <summary>
    /// Turns the view by the share w towards a direction. Side and height turn separately around the vertical, so that the
    /// horizon never tilts (slerp would roll).
    /// </summary>
    public static DQuat TurnView(in DQuat q, in DVec3 to, in DVec3 up, double w)
    {
        var f = new DVec3(0, 0, -1).Rotate(q);
        var e0 = Math.Asin(MathX.Clamp(f.Dot(up), -1, 1));
        var e1 = MathX.Clamp(Math.Asin(MathX.Clamp(to.Dot(up), -1, 1)), -1.35, 1.35);
        var h0 = f.AddScaled(up, -f.Dot(up));
        var h1 = to.AddScaled(up, -to.Dot(up));
        if (h0.LengthSq < 1e-4) return q;
        h0 = h0.Normalized();
        h1 = h1.LengthSq < 1e-4 ? h0 : h1.Normalized();
        // What is left is swaying and rolling of the camera; it is kept.
        var rest = MathX.LookQuat(f, up).Inverse() * q;
        var turn = Math.Atan2(h0.Cross(h1).Dot(up), h0.Dot(h1)) * w;
        var height = e0 + (e1 - e0) * w;
        var dir = (h0.RotateAxisAngle(up, turn) * Math.Cos(height)).AddScaled(up, Math.Sin(height));
        return MathX.LookQuat(dir, up) * rest;
    }
}
