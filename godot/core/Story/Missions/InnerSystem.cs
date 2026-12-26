using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story.Missions;

/// <summary>Port of src/story/missions/inneres.ts: Venus and Mars.</summary>
public static class InnerSystem
{
    /// <summary>Venus: holding height, through the dark streaks, the first life.</summary>
    public static readonly Mission M2 = new("m2", new LText("Fäden", "Threads"),
        new Stage("anflug", VenusApproach),
        new Stage("wolken", Clouds) { At = new TravelTarget("venus") },
        new Stage("probe", Sample) { At = new TravelTarget("venus"), Save = "wolken" });

    /// <summary>Mars: overhang in Candor Chasma, rust veil, the prospector, second bearing.</summary>
    public static readonly Mission M3 = new("m3", new LText("Rost", "Rust"),
        new Stage("anflug", MarsApproach), new Stage("hoehle", Cave), new Stage("schuerfer", Prospector),
        new Stage("posten", Post) { Built = "mars" }, new Stage("peilung", Bearing))
    {
        Place = "candor",
    };

    /// <summary>Target in the clouds: the scene supplies it, otherwise a point ahead that moves on after it has been passed.</summary>
    public static Func<DVec3?> Drifting(Ctx c, Func<DVec3?> anchor, string body, double ahead, double alt)
    {
        var g = c.G;
        var p = DVec3.Zero;
        var set = false;
        return () =>
        {
            if (g.World.Ref.Id != body)
            {
                set = false;
                return null;
            }
            if (anchor() is { } a) return a;
            var s = g.Ship;
            if (set && p.DistanceTo(s.Pos) <= ahead * 2.2) return p;
            set = true;
            var u = s.Pos.Normalized();
            var v = new DVec3(0, 0, -1).Rotate(s.Quat);
            // Twice, as in the browser version: after the first time a rest of the vertical is left.
            v = v.AddScaled(u, -v.Dot(u));
            v = v.AddScaled(u, -v.Dot(u));
            if (v.LengthSq < 0.01) v = new DVec3(u.Z, 0, -u.X);
            p = s.Pos.AddScaled(v.Normalized(), ahead).Normalized();
            p *= g.EllipsoidRadius(p) + alt;
            return p;
        };
    }

    // ---------- m2 ----------

    private static async GameTask VenusApproach(Ctx c)
    {
        await c.Travel("venus", null, Loc.L("Vergleichsmessung 1: Kurs auf die Venus", "Comparison reading 1: course for Venus"));
        c.Title(Loc.L("Fäden", "Threads"), Loc.L("Venus · Wolkenschicht", "Venus · Cloud layer"));
        await c.Say("m2_01");
    }

    private static async GameTask Clouds(Ctx c)
    {
        var g = c.G;
        var s = g.Ship;
        await c.Travel("venus");
        c.Goal(new Goal { Kind = "alt", Min = 52000, Max = 54000 });
        Func<string?> dip = () => Loc.L($"{Height()}   ·   Nase nach unten, W  Schub   ·   C  sinken", $"{Height()}   ·   Nose down, W  thrust   ·   C  descend");
        c.Objective(Loc.L("In die Wolken tauchen: 53 km Höhe", "Dip into the clouds: altitude 53 km"), dip);
        await c.Until(() => Here() && s.Alt < 110000);
        c.Cue("m2_descent");
        _ = c.Talk("m2_02");
        await c.Until(Band);
        Func<string?> stay = () => Loc.L($"{Height()}   ·   LEER  oder C  steigen, sinken", $"{Height()}   ·   LEER  or C  climb, descend");
        c.Objective(Loc.L("Höhe halten: 51 bis 55 km", "Hold altitude: 51 to 55 km"), stay);
        await c.Hold(Band, 8, Loc.L("Höhe halten", "Hold altitude"));
        await c.Spoken();

        bool Here() => g.World.Ref.Id == "venus";
        bool Band() => Here() && s.Alt is > 51000 and < 55000;
        string Height() => Loc.L($"Höhe {MathX.FormatDistance(s.Alt)}", $"Altitude {MathX.FormatDistance(s.Alt)}");
    }

    private static async GameTask Sample(Ctx c)
    {
        var g = c.G;
        var streaks = g.Get<IClouds>("clouds")?.Streaks;
        var spare = Drifting(c, () => null, "venus", 3200, 53200);
        DVec3? target = null;
        // The target wanders along the streak as soon as it is reached.
        Func<DVec3?> pos = () =>
        {
            if (g.World.Ref.Id != "venus") return null;
            if (streaks is null) return spare();
            var p = g.Ship.Pos;
            if (target is null || target.Value.DistanceTo(p) > 14000) target = streaks.Nearest(p);
            if (target is { } t && t.DistanceTo(p) < 320)
            {
                DVec3 a = streaks.Along(t, 1400), b = streaks.Along(t, -1400);
                var ahead = new DVec3(0, 0, -1).Rotate(g.Ship.Quat);
                target = (a - p).Dot(ahead) > (b - p).Dot(ahead) ? a : b;
            }
            return target ?? spare();
        };
        // LOT speaks of streaks ahead when they can be seen (after 20 s at the latest).
        var since = g.Time;
        var told = false;
        c.Goal(new Goal { Kind = "fly", Pos = pos, R = 120 });
        c.Marker("goal", pos, Loc.L("Dunkle Schliere", "Dark streak"));
        c.Objective(Loc.L("Durch die dunklen Schlieren fliegen", "Fly through the dark streaks"), Loc.L("Der Sammler ist offen", "The collector is open"));
        await c.Hold(() =>
        {
            Tell(false);
            return Density() > 0.22;
        }, 7, Loc.L("Sammler", "Collector"), decay: 0);
        Tell(true);
        c.Marker("goal", null);
        c.Objective();
        c.Goal(new Goal { Kind = "wait" });
        await c.Spoken();
        await c.Say("m2_04");
        c.Cue("life_first");
        await c.Delay(1.8);
        await c.Say("m2_05");
        c.Unlock("leben_schwebfaden", "wis_uv");
        g.Events.Emit("scanned", new Scanned("schwebfaden", true));
        await c.Delay(3);
        await c.Say("m2_07");

        double Density()
        {
            if (g.World.Ref.Id != "venus") return 0;
            if (streaks is not null) return streaks.Strength(g.Ship.Pos);
            return pos() is { } p ? Math.Exp(-Math.Pow(p.DistanceTo(g.Ship.Pos) / 700, 2)) : 0;
        }

        void Tell(bool now)
        {
            if (told) return;
            var p = pos();
            if (!now && g.Time - since < 20)
            {
                if (p is not { } q || q.DistanceTo(g.Ship.Pos) > 6000) return;
                if (new DVec3(0, 0, -1).Rotate(g.View.Quat).AngleTo(q - g.View.Pos) > 0.61) return;
            }
            told = true;
            _ = c.Talk("m2_03");
        }
    }

    // ---------- m3 ----------

    /// <summary>Place of the machine six metres beside the way from the ship to the overhang; the listening post comes between it and the ship.</summary>
    internal static (Func<DVec3?> Stand, Func<DVec3?> Best) Mars(Ctx c)
    {
        var site = c.Site("candor");
        var field = site.At("posten_feld", -24, 14, 0);
        return (site.At("schuerfer", -40, 25, 0), () => field() is { } m ? c.G.Get<IPosts>("posts")?.Spot(m, 4) : null);
    }

    private static async GameTask MarsApproach(Ctx c)
    {
        await c.Travel("mars", "candor", Loc.L("Vergleichsmessung 2: Kurs auf den Mars", "Comparison reading 2: course for Mars"), depart: ["m2_06"]);
        c.Title(Loc.L("Rost", "Rust"), "Mars · Candor Chasma");
        _ = c.Talk("m3_01");
        await c.Land("candor", low: "m3_02", text: Loc.L("Im Candor Chasma landen", "Land in Candor Chasma"));
        c.Unlock("ort_candor");
    }

    private static async GameTask Cave(Ctx c)
    {
        var site = c.Site("candor");
        var film = site.At("biofilm", -85, 70, 1.5);
        var (stand, best) = Mars(c);
        // Stands motionless beside the way there, until steps wake it.
        Schuerfer.Order(c.G, "mars", stand);
        c.Dark(() => best());
        await c.OnFoot("candor");
        _ = c.Talk("m3_03");
        c.Cue("m3_cave");
        await c.GoTo("candor", site.At("overhang", -70, 60), 8, Loc.L("Zum Überhang im Schatten gehen", "Walk to the overhang in the shadow"), Loc.L("Überhang", "Overhang"));
        if (c.Eva is { Lamp: false } eva)
        {
            c.Objective(Loc.L("Lampe einschalten", "Switch on the lamp"), Loc.L("L  Helmlampe", "L  helmet lamp"));
            c.Goal(new Goal { Kind = "lampOff", Min = 1 });
            await c.Until(() => eva.Lamp || !eva.Active, 40);
        }
        await c.GoTo("candor", film, 5, Loc.L("Die Wand im Lampenlicht ansehen", "Look at the wall by lamplight"), Loc.L("Dunkle Schicht", "Dark layer"));
        site.Api("react");
        c.Cue("life_mars");
        await c.Say("m3_04");
        await c.Scan(new ScanTask("rostschleier", film, 1.6, 9, Loc.L("Belag an der Wand", "Coating on the wall"), "leben_rostschleier")
        {
            Life = true, Text = Loc.L("Den Belag vermessen", "Scan the coating"),
        }, place: "candor");
        await c.Say("m3_05");
        c.Unlock("wis_perchlorat");
    }

    private static async GameTask Prospector(Ctx c)
    {
        var g = c.G;
        var heard = c.S.Radio.Heard;
        var talks = false;
        var (stand, best) = Mars(c);
        // Wakes up and listens in our direction, but strikes only when LOT has explained the rule.
        var m = Schuerfer.Order(g, "mars", stand, () => talks);
        c.Dark(() => best());
        if (m is null) return;
        c.On<IdEvent>("say:end", p =>
        {
            if (p.Id == "m3_f1") c.Unlock("tech_schuerfer");
        });
        if (!m.Off)
        {
            await c.OnFoot("candor");
            if (!heard.Contains("m3_f1"))
            {
                await c.Until(() => m.Placed, 5);
                await c.Delay(1.4);
                g.Get<ISound>("sound")?.Knocks(m.Pos);
                // First hear it, then call it by its name.
                await c.Delay(1.6);
                Func<DVec3?> there = () => m.Pos;
                c.Goal(new Goal { Kind = "walk", Id = m.Id, Pos = there, R = 9 });
                c.Objective(Loc.L("Dem Klopfen nachgehen", "Follow the knocking"));
                c.Marker("goal", there, Loc.L("Klopfen", "Knocking"));
                await c.Say("m3_f1");
            }
            if (!heard.Contains("m3_f2"))
            {
                talks = true;
                c.Talk("m3_f2").Finally(() => talks = false);
            }
            await c.Fight("candor", m);
            c.Unlock("tech_schuerfer");
            await c.Delay(0.8);
        }
        if (!m.Battery) return;
        if (!heard.Contains("m3_f3")) _ = c.Talk("m3_f3");
        // It sits at the back of the hull.
        await c.Use("candor", "batterie", () => m.Placed ? m.Pos.AddScaled(m.Nrm, 0.6).AddScaled(m.Fwd, -0.8) : null, Loc.L("Batterie entnehmen", "Take out the battery"),
            hold: 1.2, radius: 2.4, text: Loc.L("Die Batterie des Schürfers entnehmen", "Take out the prospector's battery"), mark: Loc.L("Batterie", "Battery"), clip: "interact");
        m.Battery = false;
        c.S.Carry.Take("batterie");
    }

    private static async GameTask Post(Ctx c)
    {
        var (stand, best) = Mars(c);
        Schuerfer.Order(c.G, "mars", stand);
        c.Dark(() => best());
        if (c.G.Get<IPosts>("posts")?.Has("mars") != true) c.S.Carry.Take("batterie");
        c.On<PostEvent>("post", p =>
        {
            if (p.Kind == "placed") c.S.Carry.Drop();
        });
        await c.PlaceByEar("candor", new PostOrder("mars", "mars", "posten", best, new PostSound(1)),
            Loc.L("Den Horchposten aufstellen", "Set up the listening post"), Loc.L("Klarer Empfang", "Clear reception"));
        c.Unlock("tech_horchposten");
        _ = c.Talk("m3_b1");
    }

    private static async GameTask Bearing(Ctx c)
    {
        var g = c.G;
        var w = g.World;
        await c.Aboard();
        c.Goal(new Goal { Kind = "alt", Min = 42000 });
        Func<string?> height = () => g.Ship.Landed
            ? Loc.L("LEER  Abheben und steigen", "LEER  lift off and climb")
            : Loc.L($"Höhe {Loc.Dec(g.Ship.Alt / 1000)} von 40 km", $"Altitude {Loc.Dec(g.Ship.Alt / 1000)} of 40 km");
        c.Objective(Loc.L("Für die Peilung über den Staub steigen", "Climb above the dust to take the bearing"), height);
        await c.Until(() => g.Ship.Alt > 40000 || w.Ref.Id != "mars");
        // Jupiter has to stand above the horizon: otherwise wait until Mars has turned far enough.
        if (w.Ref.Id == "mars" && Elevation() < 0.2)
        {
            var start = w.Jd;
            double hours = 0, last = Elevation();
            for (; hours < 25; hours += 0.25)
            {
                w.Jd = start + hours / 24;
                var e = Elevation();
                if (e > 0.3 && e >= last) break;
                last = e;
            }
            w.Jd = start;
            w.Update(0);
            var n = Math.Max(1, MathX.Round(hours));
            if (hours < 25)
            {
                await c.Later(Loc.L($"{n} {(hours < 1.5 ? "Stunde" : "Stunden")} später: Jupiter geht auf",
                    $"{n} {(hours < 1.5 ? "hour" : "hours")} later: Jupiter rises"), hours);
            }
        }
        c.Cue("bearing");
        await c.Listen(new SoundSource { Pos = () => w.BodyPos("jupiter"), Voices = 1, Strength = 0.7 }, 4,
            Loc.L("Den Horcher auf Jupiter richten", "Point the Listener at Jupiter"), cone: 0.16, label: Loc.L("Peilung", "Bearing"), timeout: 240, mark: "Jupiter");
        await c.Say("m3_07");
        c.S.Flags["bearing"] = 1;

        double Elevation()
        {
            w.Update(0);
            var p = g.Ship.Pos;
            return Math.Asin((w.BodyPos("jupiter") - p).Normalized().Dot(p.Normalized()));
        }
    }
}
