using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story.Coop;

/// <summary>Port of src/story/crew/m6.ts: Saturn and Enceladus with several players (CREW.md 6.2).</summary>
internal static class M6
{
    /// <summary>In the order of the mission.</summary>
    public static readonly (string Stage, Func<CrewCtx, GameTask> Run)[] Stages =
        [("ringe", Rings), ("fontaene", Plume), ("spalte", Crack), ("zurueck", Back)];

    // ---------- Shared with the other missions ----------

    /// <summary>What everybody measures for themselves (<see cref="EachScan"/>).</summary>
    internal sealed record OwnScan(Func<DVec3?> Pos, double Radius, double Range, string Label, string Text, string Log)
    {
        public bool Life { get; init; }
    }

    /// <summary>
    /// Everybody does it themselves; goes on once all have, after <paramref name="limit"/> s at the latest. The measurement does
    /// not stand in the logbook.
    /// </summary>
    internal static async GameTask EachScan(CrewCtx c, string key, string place, double limit, OwnScan p)
    {
        var id = "eigen_" + key;
        var crew = c.Crew;
        var scanGoal = new Goal { Kind = "scan", Id = id, Pos = p.Pos, R = p.Range };
        var wait = new Goal { Kind = "wait" };
        if (c.G.Get<Scan>("scan") is not { } scan || crew.Rec(key) is not null) return;
        scan.Add(new ScanPoint { Id = id, Pos = p.Pos, Radius = p.Radius, Range = () => p.Range, Label = () => p.Label, Life = p.Life, Log = p.Log });
        c.After(Away);
        double t = 0;
        await c.Track(() =>
        {
            if (c.Due(key, By.All) is not null) return true;
            if (scan.Has(id) && !Did())
            {
                crew.Claim(key);
                // Only for me: the others do not know this measurement.
                Away();
            }
            if ((t += c.S.Dt) > limit && crew.Host) crew.Settle(key, new Rec(crew.Me, []));
            return crew.Rec(key) is not null;
        }, place, () => Did() ? wait : scanGoal, Txt.Live(() =>
        {
            if (!Did()) return p.Text;
            var left = crew.Active.Where(m => !CrewCtx.Has(crew.Claims(key), m.Slot)).ToList();
            return left.Count > 0 ? Loc.L($"Warten auf {CrewCtx.Names(left)}", $"Waiting for {CrewCtx.Names(left)}") : null;
        }), Txt.Live(() => Did() ? null : Loc.L("R  halten und Ziel in der Bildmitte behalten", "R  hold and keep the target centred")),
        new TrackMark(() => Did() ? null : p.Pos(), p.Label, p.Life ? "life" : "poi", "scan", true));
        Away();
        c.Objective();
        c.Goal(wait);

        bool Did() => CrewCtx.Has(crew.Claims(key), crew.Me);

        void Away()
        {
            scan.Remove(id);
            scan.Done.Remove(id);
        }
    }

    /// <summary>Who looks after which part of the sky.</summary>
    /// <param name="front">For whoever is at the controls; null = the one in the plume.</param>
    internal static string Sector(CrewCtx c, string? front = null)
    {
        var job = c.Job;
        if (c.Crew.Pilot || job == 0) return front ?? Loc.L("Dein Himmel: vorn. Im dichten Teil bleiben.", "Your sky: ahead. Stay in the dense part.");
        // The head one is really sitting at.
        if (c.Crew.IceCrew.Sky() is { Length: > 0 } own) return own;
        if (c.Crew.N < 3) return Loc.L("Dein Himmel: oben und an den Seiten", "Your sky: above and to the sides");
        return job switch
        {
            1 => Loc.L("Dein Himmel: alles oben", "Your sky: everything above"),
            2 => Loc.L("Dein Himmel: alles unten", "Your sky: everything below"),
            _ => Loc.L("Dein Himmel: alles hinten", "Your sky: everything behind"),
        };
    }

    // ---------- Stages ----------

    private static async GameTask Rings(CrewCtx c)
    {
        var own = Jobs.Start(c,
        [
            .. Neben.ListenTo(c, "saenger", "europa", new Listening(
                Loc.L("Zurückhören: die Sänger, solange sie zu hören sind", "Listen back: the singers, for as long as we can hear them"), "Europa",
                () => Loc.L("Die Sänger sind bis hier draußen zu hören.", "You can hear the singers all the way out here."), 1, k => 0.7 - 0.4 * k) { Nr = [0], Sec = 9 }),
            .. Neben.Send(c, Loc.L("der Speicher von Nereus", "Nereus's memory")), .. Neben.Net(c),
            .. Jobs.Voyage(c, ["sun", "saturn", "jupiter", "earth", "mars"]),
        ]);
        await c.Travel("saturn", text: Loc.L("Kurs auf den Saturn", "Course for Saturn"), find: FindId.FindSaturn);
        own.Stop();
        c.Title(Loc.L("Der dritte Schlag", "The Third Beat"), "Saturn");
        c.Cue("m6_rings");
        await c.Cine(() => c.G.World.Ref.Id == "saturn" ? DVec3.Zero : null, async () =>
        {
            await c.Delay(3);
            await c.Say("m6_01");
            await c.Delay(6);
        }, 0.25, 0.95);
    }

    private static async GameTask Plume(CrewCtx c)
    {
        var g = c.G;
        var s = g.Ship;
        var crew = c.Crew;
        Func<DVec3?> ahead = () => g.World.BodyPos("enceladus");
        var way = Jobs.Start(c,
        [
            Trail("fahnen", JobAt.Head), Trail("fahnen_p", JobAt.Pilot), Jobs.Survey(c),
            Jobs.Survey(c) with { Id = "messen_p", At = JobAt.Pilot, When = () => g.Mode == "cruise" },
            .. Neben.ListenTo(c, "saturntakt", "saturn", new Listening(Loc.L("Zurückhören: der Takt des Saturns", "Listen back: Saturn's pulse"), "Saturn",
                () => Loc.L("Ein Schlag alle zehneinhalb Stunden. Für einen zweiten bleiben wir nicht lange genug.",
                    "One beat every ten and a half hours. We won't be around long enough for a second."), 1, k => 0.2 + 0.4 * k) { Nr = [0], Sec = 11 }),
            Jobs.Sights(c),
        ]);
        await c.Travel("enceladus", "damascus", Loc.L("Weiter zum Mond Enceladus", "On to the moon Enceladus"));
        way.Stop();
        _ = c.Talk("m6_02");
        var jet = new Jet(c);

        var back = new Goal { Kind = "fly", Pos = jet.Pos, R = 900 };
        Func<string?> fly = () => crew.Pilot ? Loc.L("W  Schub   ·   X  Bremse", "W  thrust   ·   X  brake") : null;
        bool inside = false, mine = false;
        double t = 0;
        c.Aside("strahl", () => mine, _ =>
        {
            jet.Seen = true;
            if (!inside) c.Marker("goal", jet.Pos, Loc.L("Dichteste Stelle", "Densest part"));
        });
        var search = Jobs.Start(c,
            Jobs.Look(c, "suedpol", jet.Pos, Loc.L("Die Fontänen über dem Südpol suchen", "Find the plumes above the south pole"), sec: 2, r: 0.16) with
            {
                Over = true, When = () => !inside && crew.Rec("strahl") is null,
                Word = () => Loc.L("Da sind sie: feine weiße Fahnen über dem Südpol.", "There they are: thin white trails above the south pole."),
            },
            Jobs.Look(c, "strahl", jet.Dense, Loc.L("Den hellsten Strahl suchen: Dort füllt sich der Fänger", "Find the brightest jet: that's where the collector fills up"),
                sec: 4, r: 0.1, label: Loc.L("Hellster Strahl", "Brightest jet")) with
            {
                Over = true, When = () => !inside && crew.Rec("strahl") is null, Done = () => mine = true,
                Word = () => Loc.L("Dichteste Stelle gefunden. Der Pilot sieht sie jetzt auch.", "Densest part found. The pilot can see it now too."),
            },
            Jobs.Survey(c) with { Over = true }, Jobs.Sights(c) with { Over = true });
        c.Goal(back);
        c.Marker("goal", jet.Pos, Loc.L("Fontäne", "Plume"));
        c.Cue("m6_plume");
        c.Objective(Loc.L("Durch die Fontänen fliegen", "Fly through the plumes"),
            Txt.Live(() => crew.Pilot ? Loc.L("Der Fänger ist offen. Im hellsten Teil abbremsen.", "The collector is open. Slow down in the brightest part.") : null));
        await c.Once("drin", () =>
        {
            if (!jet.Seen && ((t += c.S.Dt) > 45 || jet.Near < 25000)) jet.Seen = true;
            return (jet.Density() > Math.Min(0.12, jet.Peak * 0.5) || jet.Near < 1200) && s.Speed < 420;
        });
        inside = jet.Seen = true;
        search.Stop();

        // The collector fills up, the plume throws ice. The sky is shared out, but nobody is forbidden anything. The fight always ends by
        // itself; how full the sample is, the host says.
        if (g.Get<IIce>("ice") is { } ice)
        {
            await c.Spoken();
            _ = c.Talk("m6_f1");
            if (jet.Near > 2400) jet.Hold(s.Pos);
            double[]? v = null;
            var over = c.Bg(c.Decide("probe", () => ice.State == "fertig" ? [MathX.Round(ice.Sample * 100)] : null, v => v.Length == 1 && v[0] >= 0 && v[0] <= 100));
            over.Finally(() =>
            {
                if (!over.IsFailed) v = over.Value;
            });
            if (!c.Fast || crew.Rec("probe") is null) ice.Begin(jet.Pos);
            var aim = new Goal { Kind = "scan", Id = "eis", Pos = () => ice.Target, R = 1e5 };
            Goal? now = null;
            var part = "";
            c.Objective(Txt.Live(() => ice.State == "pause" ? Loc.L("Zurück in die Fontäne", "Back into the plume")
                : Loc.L("Den Fänger vor dem Eis schützen", "Protect the collector from the ice")), Txt.Live(() => ice.State == "pause" ? fly() : ice.Hint));
            await c.Until(() =>
            {
                var wanted = ice.State == "pause" ? back : aim;
                var sky = Sector(c);
                if (wanted != now)
                {
                    c.Goal(now = wanted);
                    c.Marker("goal", wanted == back ? jet.Pos : null, Loc.L("Fontäne", "Plume"));
                }
                if (sky != part) c.Role(part = sky);
                return v is not null;
            });
            c.Role(null);
            var full = (await over) is { Length: > 0 } sample ? sample[0] : 0;
            c.S.Flags["probe"] = full;
            ice.End();
            c.Notify(Loc.L($"Fänger geschlossen: Eisprobe zu {full} % gefüllt.", $"Collector closed: ice sample {full}% full."));
        }
        c.Marker("goal", null);
        c.Objective();
        c.Goal(new Goal { Kind = "wait" });
        await c.Spoken();
        await c.Say("m6_03");
        c.Unlock("wis_fontaenen");

        Job Trail(string id, JobAt at) =>
            Jobs.Look(c, id, ahead, Loc.L("Voraus sehen: den Mond Enceladus suchen", "Look ahead: find the moon Enceladus"), sec: 4, r: 0.1, label: "Enceladus") with
            {
                At = at, When = () => g.Mode == "cruise" && Jobs.Sees(c, ahead()),
                Word = () => Loc.L("Von der Tagseite sieht man die Fontänen nicht. Wir fliegen auf die Nachtseite: Dort stehen sie hell vor dem Schwarz.",
                    "You can't see the plumes from the day side. We are flying round to the night side: there they stand bright against the black."),
            };
    }

    /// <summary>
    /// The jet the collector is filled in. The pilot sees only the vent on the ground at first. Where it is densest a head finds
    /// out; otherwise it shows from close by.
    /// </summary>
    private sealed class Jet(CrewCtx c)
    {
        private readonly GameCore g = c.G;
        private readonly IPlumes? _plumes = c.G.Get<IPlumes>("plumes");
        private readonly Func<DVec3?> _ground = c.Site("damascus").At("landing");
        private readonly double _r = c.G.World.Ref.R;
        private DVec3? _jet, _raw;

        /// <summary>The pilot knows where it is densest.</summary>
        public bool Seen { get; set; }
        public double Peak { get; private set; } = 0.24;
        public double Near => Pos()?.DistanceTo(g.Ship.Pos) ?? 1e9;

        /// <summary>What the pilot is shown.</summary>
        public DVec3? Pos()
        {
            var s = g.Ship;
            if (g.World.Ref.Id != "enceladus") return null;
            if (_plumes is null) return _ground()?.WithLength(_r + 24000);
            if (_jet is null || (_jet.Value.DistanceTo(s.Pos) > 9e4 && s.Alt < 6e4))
            {
                _raw = _plumes.NearestJet(_ground() ?? s.Pos).WithLength(_r + 14000);
                _jet = Densest(_raw.Value);
            }
            return Seen ? _jet : _raw;
        }

        public DVec3? Dense()
        {
            var shown = Pos();
            return _jet ?? shown;
        }

        /// <summary>The collector fills up here.</summary>
        public void Hold(in DVec3 at) => _jet = at;

        public double Density()
        {
            var s = g.Ship;
            if (g.World.Ref.Id != "enceladus") return 0;
            if (_plumes is not null) return _plumes.Density(s.Pos);
            if (_ground() is not { } b) return 0;
            var a = s.Pos.AngleTo(b) * _r;
            return Math.Exp(-Math.Pow(a / 26000, 2)) * MathX.Smoothstep(1500, 6000, s.Alt) * MathX.Smoothstep(90000, 40000, s.Alt);
        }

        /// <summary>The jets stand at an angle: looks for the densest place 14 km up around the vent.</summary>
        private DVec3 Densest(in DVec3 center)
        {
            var u = center.Normalized();
            var e = DVec3.UnitY.Cross(u).Normalized();
            var n = u.Cross(e);
            var best = center;
            var max = _plumes!.Density(center);
            Search(center, 1500);
            Search(best, 400);
            Peak = Math.Max(0.02, max);
            return best;

            void Search(DVec3 from, double step)
            {
                for (var i = -8; i <= 8; i++)
                {
                    for (var k = -8; k <= 8; k++)
                    {
                        var q = from.AddScaled(e, i * step).AddScaled(n, k * step).WithLength(_r + 14000);
                        var d = _plumes.Density(q);
                        if (d <= max) continue;
                        max = d;
                        best = q;
                    }
                }
            }
        }
    }

    private static async GameTask Crack(CrewCtx c)
    {
        var g = c.G;
        var site = c.Site("damascus");
        var fans = site.At("fans", 70, 60, 1.4);
        var crew = c.Crew;
        var own = Fan(() => c.Rank, fans);
        var down = Jobs.Start(c, [.. Jobs.Landing(c, "damascus"), Jobs.Survey(c), Jobs.Sights(c)]);
        await c.Land("damascus", text: Loc.L("Am Damaskus-Sulcus landen", "Land at Damascus Sulcus"), stop: crew.AnyOut);
        down.Stop();
        c.Unlock("ort_damascus");
        var eva = c.Eva;
        Func<bool> walk = () => eva is not null && c.Out && crew.Rec("go_waerme") is null && !(fans()?.DistanceTo(eva.Pos) <= 16);
        Func<DVec3?> high = () =>
        {
            var p = g.World.BodyPos("saturn");
            return Jobs.Hidden(c, p) ? null : p;
        };
        Func<DVec3?> last = () => g.Ship.Landed ? g.Ship.Pos : null;
        Jobs.Start(c,
            Jobs.Look(c, "saturn_oben", high, Loc.L("Den Saturn am Himmel suchen", "Find Saturn in the sky"), sec: 2.5, r: 0.25, label: "Saturn") with
            {
                At = JobAt.Foot, Nr = [0, 2], Over = true, When = () => walk() && high() is not null,
                Word = () => Loc.L("Er steht hier immer an derselben Stelle. Enceladus zeigt ihm stets dieselbe Seite.",
                    "It always hangs in the same place here. Enceladus always turns the same side to it."),
            },
            Jobs.Look(c, "schiff_ence", last, Loc.L("Zur Kormoran zurücksehen", "Look back at the Kormoran"), sec: 2, r: 0.25) with
            {
                At = JobAt.Foot, Nr = [1], Over = true, When = () => walk() && last() is { } p && eva!.Pos.DistanceTo(p) > 25,
                Word = () => Loc.L("Auf ihrem Dach liegt schon frischer Schnee aus den Fontänen.", "There is already fresh snow from the plumes on her roof."),
            },
            Sterne.Neighbour(c, JobAt.Foot, [2, 3], walk, (name, m) => Loc.L(
                $"{name} ist {MathX.Round(m)} Meter weiter. Zehn Kilo wiegen hier so viel wie zu Hause eine Tafel Schokolade.",
                $"{name} is {MathX.Round(m)} metres off. Ten kilos here weigh about as much as a bar of chocolate at home.")));
        await c.OnFoot("damascus");
        _ = c.Talk("m6_04");
        await c.Go("go_spalte", "damascus", site.At("crack", 45, 40), 9, Loc.L("Zur warmen Spalte gehen", "Walk to the warm crack"), Loc.L("Spalte", "Crack"),
            Loc.L("Kurze Schritte. Jeder Sprung dauert.", "Short steps. Every jump takes its time."));
        await c.Go("go_waerme", "damascus", fans, 7, Loc.L("In die Spalte hinein", "Go into the crack"), Loc.L("Wärme", "Warmth"));

        // The third beat is heard first by whoever keeps the Listener steady on a fan; LOT says it only afterwards.
        await c.ReceiverOn();
        var third = false;
        var source = new SoundSource { Pos = own, Voices = 1, Strength = 1, Range = 60 };
        c.Source(source);
        site.Api("pulse", 2);
        c.Cue("m6_fans");
        await c.Spoken();
        _ = c.Talk("m6_05");
        await c.Scan(new ScanTask("faecher", own, 2, 14, Loc.L("Fächerkolonie", "Fan colony"), "leben_faecher")
        {
            Life = true, Text = Loc.L("Die Kolonie vermessen", "Scan the colony"),
        }, place: "damascus");
        if (c.N > 1)
        {
            await EachScan(c, "mess", "damascus", 25, new OwnScan(Fan(() => (c.Rank + 1) % 6, own), 1.2, 14, Loc.L("Dein Fächer", "Your fan"),
                Loc.L("Jeder misst einen eigenen Fächer", "Everyone scans a fan of their own"), "leben_faecher") { Life = true });
            c.Notify(Loc.L("Alle Knospen öffnen sich im selben Takt.", "All the buds open in the same rhythm."));
        }
        await c.Spoken();
        double t = 0;
        Func<bool> still = () => crew.My.Body is not { } body || body.Vel.Length < 0.35;
        c.Goal(new Goal { Kind = "aim", Pos = own, R = 0.17 });
        c.Marker("aim", own, Loc.L("Fächer", "Fans"), "target");
        c.Objective(c.N > 1 ? Loc.L("Alle still: LOT nimmt auf", "Everyone still: LOT is recording")
            : Loc.L("Den Horcher auf die Fächer richten", "Point the Listener at the fans"),
            Txt.Live(() => still() ? Loc.L("Den Horcher auf den Fächer halten und hinhören", "Keep the Listener on the fan, and listen")
                : Loc.L("Stehen bleiben", "Stand still")));
        await c.Hush(() => c.Keep("aufnahme", () =>
        {
            var on = still() && !(c.Listener?.Angle >= 0.35);
            if (on && !third && (t += c.S.Dt) > 4)
            {
                Third();
                c.Role(Loc.L("Da ist noch etwas. Leise, nach der Pause.", "There's something else. Soft, after the pause."));
            }
            return on;
        }, 10, Loc.L("Aufnahme", "Recording"), By.All, timeout: 45, decay: 0));
        Third();
        c.Marker("aim", null);
        c.Objective();
        c.Goal(new Goal { Kind = "wait" });
        await c.Say("m6_06");
        c.Role(null);
        await c.Delay(3);
        await c.Say("m6_07");
        c.S.Flags["voices"] = 2;

        void Third()
        {
            third = true;
            source.Voices = 2;
        }

        // A large fan by its number; the place answers only once it is loaded. They do not move, so each is asked for once.
        Func<DVec3?> Fan(Func<int> number, Func<DVec3?> otherwise)
        {
            var at = -1;
            DVec3? found = null;
            return () =>
            {
                var i = number();
                if (found is null || at != i)
                {
                    at = i;
                    found = site.Site?.Call("fan", i) as DVec3?;
                }
                return found ?? otherwise();
            };
        }
    }

    private static async GameTask Back(CrewCtx c)
    {
        var fans = c.Site("damascus").At("fans", 70, 60, 1.4);
        Jobs.Start(c,
        [
            Neben.Hear(c, "nachklang", fans, new Listening(Loc.L("Vom Schiff aus weiter aufnehmen, bis alle da sind", "Keep recording from the ship until everyone is here"),
                Loc.L("Fächer", "Fans"),
                () => Loc.L("Die Aufnahme ist jetzt doppelt so lang. Der dritte Schlag bleibt.",
                    "The recording is twice as long now. The third beat is still there."), 2, _ => 0.45)
            {
                Over = true, Sec = 10,
            }),
            .. Sterne.LookOut(c), Jobs.Survey(c), Jobs.Sights(c),
        ]);
        await c.Aboard(most: CrewCtx.Back);
    }
}
