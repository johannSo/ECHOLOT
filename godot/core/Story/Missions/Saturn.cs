using System.Text.Json.Nodes;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story.Missions;

/// <summary>Port of src/story/missions/saturn.ts: Saturn, Enceladus and Titan.</summary>
public static class Saturn
{
    /// <summary>Saturn and Enceladus: rings, plumes, fan colony, the third beat.</summary>
    public static readonly Mission M6 = new("m6", new LText("Der dritte Schlag", "The Third Beat"),
        new Stage("ringe", Rings), new Stage("fontaene", Plume) { At = new TravelTarget("enceladus", "damascus") },
        new Stage("spalte", Crack), new Stage("zurueck", async c => await c.Aboard()))
    {
        Place = "damascus",
    };

    /// <summary>Titan: slow descent, methane shore, and the message.</summary>
    public static readonly Mission M7 = new("m7", new LText("Elf Stunden", "Eleven Hours"),
        new Stage("anflug", Approach), new Stage("ufer", Shore), new Stage("mast", Mast) { Built = "titan" }, new Stage("nachricht", Message))
    {
        Place = "ligeia",
    };

    // ---------- m6 ----------

    private static async GameTask Rings(Ctx c)
    {
        await c.Travel("saturn", null, Loc.L("Kurs auf den Saturn", "Course for Saturn"));
        c.Title(Loc.L("Der dritte Schlag", "The Third Beat"), "Saturn");
        c.Cue("m6_rings");
        await c.Cine(() => c.G.World.Ref.Id == "saturn" ? DVec3.Zero : null, async () =>
        {
            await c.Delay(3);
            await c.Say("m6_01");
            await c.Delay(7);
        }, 0.25, 0.95);
    }

    private static async GameTask Plume(Ctx c)
    {
        var g = c.G;
        var s = g.Ship;
        await c.Travel("enceladus", "damascus", Loc.L("Weiter zum Mond Enceladus", "On to the moon Enceladus"));
        _ = c.Talk("m6_02");
        var plumes = g.Get<IPlumes>("plumes");
        var ground = c.Site("damascus").At("landing");
        var r = g.World.Ref.R;
        DVec3? jet = null;
        var peak = 0.24;
        // Middle of the nearest strong jet, 14 km above the crack.
        Func<DVec3?> pos = () =>
        {
            if (g.World.Ref.Id != "enceladus") return null;
            if (plumes is null) return ground()?.WithLength(r + 24000);
            if (jet is null || (jet.Value.DistanceTo(s.Pos) > 9e4 && s.Alt < 6e4)) jet = Densest(plumes.NearestJet(ground() ?? s.Pos).WithLength(r + 14000));
            return jet;
        };
        var name = Loc.L("Fontäne", "Plume");
        var back = new Goal { Kind = "fly", Pos = pos, R = 900 };
        c.Goal(back);
        c.Marker("goal", pos, name);
        c.Cue("m6_plume");
        c.Objective(Loc.L("Durch die Fontänen fliegen", "Fly through the plumes"),
            Loc.L("Der Fänger ist offen. Im hellsten Teil abbremsen.", "The collector is open. Slow down in the brightest part."));
        await c.Until(() => (Density() > Math.Min(0.12, peak * 0.5) || Near() < 1200) && s.Speed < 420);

        // The collector fills up, the plume throws ice. Whoever drifts out gets the place to fly to back and the fight waits
        // for so long; it always ends by itself.
        if (g.Get<IIce>("ice") is { } ice)
        {
            await c.Spoken();
            _ = c.Talk("m6_f1");
            if (Near() > 2400) jet = s.Pos;
            ice.Begin(pos);
            var aim = new Goal { Kind = "scan", Id = "eis", Pos = () => ice.Target, R = 1e5 };
            Goal? now = null;
            Func<string?> text = () => ice.State == "pause" ? Loc.L("Zurück in die Fontäne", "Back into the plume")
                : ice.Tail ? Loc.L("Der Fänger füllt sich", "The collector is filling up")
                : Loc.L("Den Fänger vor dem Eis schützen", "Protect the collector from the ice");
            Func<string?> keys = () => ice.State == "pause" ? Loc.L("W  Schub   ·   X  Bremse", "W  thrust   ·   X  brake") : ice.Hint;
            c.Objective(text, keys);
            await c.Until(() =>
            {
                var wanted = ice.State == "pause" ? back : aim;
                if (wanted != now)
                {
                    c.Goal(now = wanted);
                    c.Marker("goal", wanted == back ? pos : null, name);
                }
                return ice.State == "fertig";
            });
            var full = MathX.Round(ice.Sample * 100);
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

        double Near() => pos()?.DistanceTo(s.Pos) ?? 1e9;

        double Density()
        {
            if (g.World.Ref.Id != "enceladus") return 0;
            if (plumes is not null) return plumes.Density(s.Pos);
            if (ground() is not { } b) return 0;
            var a = s.Pos.AngleTo(b) * r;
            return Math.Exp(-Math.Pow(a / 26000, 2)) * MathX.Smoothstep(1500, 6000, s.Alt) * MathX.Smoothstep(90000, 40000, s.Alt);
        }

        // The jets stand at an angle: looks for the densest place 14 km up around the vent.
        DVec3 Densest(DVec3 center)
        {
            var u = center.Normalized();
            var e = DVec3.UnitY.Cross(u).Normalized();
            var n = u.Cross(e);
            var best = center;
            var max = plumes!.Density(center);
            foreach (var step in new[] { 1500, 400 })
            {
                var from = step == 1500 ? center : best;
                for (var i = -8; i <= 8; i++)
                {
                    for (var k = -8; k <= 8; k++)
                    {
                        var q = from.AddScaled(e, i * step).AddScaled(n, k * step).WithLength(r + 14000);
                        var d = plumes.Density(q);
                        if (d <= max) continue;
                        max = d;
                        best = q;
                    }
                }
            }
            peak = Math.Max(0.02, max);
            return best;
        }
    }

    private static async GameTask Crack(Ctx c)
    {
        var site = c.Site("damascus");
        var fans = site.At("fans", 70, 60, 1.4);
        await c.Land("damascus", text: Loc.L("Am Damaskus-Sulcus landen", "Land at Damascus Sulcus"));
        c.Unlock("ort_damascus");
        await c.OnFoot("damascus");
        _ = c.Talk("m6_04");
        await c.GoTo("damascus", site.At("crack", 45, 40), 9, Loc.L("Zur warmen Spalte gehen", "Walk to the warm crack"), Loc.L("Spalte", "Crack"),
            Loc.L("Kurze Schritte. Jeder Sprung dauert.", "Short steps. Every jump takes its time."));
        await c.GoTo("damascus", fans, 7, Loc.L("In die Spalte hinein", "Go into the crack"), Loc.L("Wärme", "Warmth"));
        await c.ReceiverOn();
        var source = new SoundSource { Pos = fans, Voices = 2, Strength = 1, Range = 60 };
        c.Source(source);
        site.Api("pulse", 2);
        c.Cue("m6_fans");
        await c.Spoken();
        await c.Say("m6_05");
        await c.Scan(new ScanTask("faecher", fans, 2, 14, Loc.L("Fächerkolonie", "Fan colony"), "leben_faecher")
        {
            Life = true, Text = Loc.L("Die Kolonie vermessen", "Scan the colony"),
        }, place: "damascus");
        await c.Listen(source, 6, Loc.L("Den Horcher auf die Fächer richten", "Point the Listener at the fans"),
            cone: 0.35, label: Loc.L("Aufnahme", "Recording"), timeout: 60, mark: Loc.L("Fächer", "Fans"));
        await c.Say("m6_06");
        await c.Delay(4);
        await c.Say("m6_07");
        c.S.Flags["voices"] = 2;
    }

    // ---------- m7 ----------

    private static async GameTask Approach(Ctx c)
    {
        var g = c.G;
        await c.Travel("titan", "ligeia", Loc.L("Kurs auf Titan", "Course for Titan"));
        c.Title(Loc.L("Elf Stunden", "Eleven Hours"), "Titan · Ligeia Mare");
        _ = c.Talk("m7_01");
        _ = c.Until(() =>
        {
            if (g.World.Ref.Id != "titan" || g.Ship.Alt >= 160000) return false;
            _ = c.Talk("m7_02");
            return true;
        });
        await c.Land("ligeia", text: Loc.L("Am Ufer des Ligeia Mare landen", "Land on the shore of Ligeia Mare"));
        c.Unlock("ort_ligeia");
    }

    private static async GameTask Shore(Ctx c)
    {
        var g = c.G;
        var site = c.Site("ligeia");
        var film = site.At("film", 85, 60, 0.3);
        var shore = site.At("shore", 60, 40);
        var carry = c.S.Carry;
        var dry = new DryGround(c);
        c.Dark(() => dry.Put());
        await c.OnFoot("ligeia");
        await c.Spoken();
        _ = c.Talk("m7_03");
        c.Cue("m7_shore");
        if (!carry.Has("quelle"))
        {
            // The power source for the long recording stands outside already, far enough from the ladder that F does not mean
            // climbing aboard.
            Func<DVec3?> box = () =>
            {
                var s = g.Ship;
                if (g.World.Ref.Id != "titan" || g.Ground is not { } ground || !s.Landed) return null;
                var p = new DVec3(-7.4, -2.95, 1).Rotate(s.Quat) + s.Pos;
                return p.WithLength(g.World.Ref.R + ground.HeightAt(p));
            };
            if (carry.Held != "quelle")
            {
                var there = c.Prop("quelle", box, new PropPose(2.4));
                await c.Use("ligeia", "post_quelle", box, Loc.L("Stromquelle aufnehmen", "Pick up the power source"), hold: 0.6, radius: 2.8,
                    text: Loc.L("Die Stromquelle für die Langzeitmessung aufnehmen", "Pick up the power source for the long recording"), mark: Loc.L("Stromquelle", "Power source"));
                there.Shown = false;
                carry.Take("quelle");
            }
            await c.Use("ligeia", "post_quelle", dry.Put, Loc.L("Stromquelle abstellen", "Set down the power source"), hold: 0.6, radius: 3,
                text: Loc.L("Die Stromquelle bis kurz vor das Ufer tragen", "Carry the power source to just short of the shore"), mark: Loc.L("Trockener Grund", "Dry ground"));
            dry.Stand();
        }
        await c.GoTo("ligeia", shore, 6, Loc.L("Zum Methanufer gehen", "Walk to the methane shore"), Loc.L("Ufer", "Shore"));
        await c.Scan(new ScanTask("filmtreiber", film, 4, 60, Loc.L("Schimmernde Haut", "Shimmering skin"), "leben_filmtreiber")
        {
            Life = true, Text = Loc.L("Die Haut auf dem Methan vermessen", "Scan the skin on the methane"),
        }, place: "ligeia");
        await c.Say("m7_04");
    }

    private static async GameTask Mast(Ctx c)
    {
        var g = c.G;
        var site = c.Site("ligeia");
        var film = site.At("film", 85, 60, 0.3);
        var dry = new DryGround(c);
        var posts = g.Get<IPosts>("posts");
        c.Dark(() => dry.Best());
        await c.OnFoot("ligeia");
        if (!c.S.Carry.Has("quelle"))
        {
            await c.Until(() => dry.Put() is not null, 20);
            dry.Stand();
        }
        if (posts?.Has("titan") == false)
        {
            _ = c.Talk("m7_b1");
            await c.PlaceByEar("ligeia", new PostOrder("titan", "titan", "mast", dry.Best, new PostSound(2)),
                Loc.L("Den Mast für die Langzeitmessung aufstellen", "Set up the mast for the long recording"), Loc.L("Mast", "Mast"));
        }
        var survived = (c.S.Flags["storm"] as JsonObject)?["o"].Number() == 1;
        if (posts is not null && !survived && g.Get<IStorm>("storm") is { } storm) await Storm(c, storm, () => posts.At("titan"));
        await c.Spoken();
        await c.Later(Loc.L("Nach einer Nacht an Bord, zweiundzwanzig Stunden später", "After a night on board, twenty-two hours later"), 22);
        if (c.Eva is Eva eva) eva.O2 = 1;
        await c.ReceiverOn();
        site.Api("measure", true);
        c.Source(new SoundSource { Pos = film, Voices = 3, Strength = 0.95, Omni = true });
        await c.Delay(3);
        await c.Say("m7_05");
        await c.Delay(6);
        site.Api("measure", false);
        c.S.Flags["voices"] = 3;
    }

    private static async GameTask Message(Ctx c)
    {
        await c.Delay(4);
        c.Cue("m7_silence");
        await c.Cine(null, async () =>
        {
            await c.Say("m7_06");
            await c.Delay(4.5);
            await c.Say("m7_07");
            await c.Delay(1.5);
        });
        c.S.Flags["silent"] = 1;
        c.Notify(Loc.L("Uranus ist freigegeben.", "You are cleared for Uranus."));
        await c.Aboard();
    }

    /// <summary>Place for mast and power source: about 24 m inland from the shore, so that no anchor stands in the methane.</summary>
    private sealed class DryGround(Ctx c)
    {
        private readonly GameCore g = c.G;
        private readonly Func<DVec3?> _shore = c.Site("ligeia").At("shore", 60, 40);
        private DVec3 _from, _middle, _box;
        private DVec3? _of;

        private DVec3 Down(in DVec3 p) => p.WithLength(g.World.Ref.R + g.Ground!.HeightAt(p));

        // Until the system "storm" is there (C1), which has the same method.
        private static DVec3 WindFrom(GameCore g, in DVec3 mast)
        {
            var up = mast.Normalized();
            var o = g.Ship.Pos - mast;
            o = o.AddScaled(up, -o.Dot(up));
            return (o.LengthSq is < 1 or > 1e6 ? -MathX.EastNorth(up).North : o).Normalized();
        }

        /// <summary>Where the mast stands best.</summary>
        public DVec3? Best()
        {
            if (_shore() is not { } p || g.Ground is null || g.Get<IPosts>("posts") is not { } posts) return null;
            if (_from.DistanceToSq(p) > 1)
            {
                _from = p;
                _middle = Down(p.AddScaled(WindFrom(g, p), 24));
            }
            return posts.Spot(_middle, 7, 0.5, 9) ?? posts.Spot(p, 7);
        }

        /// <summary>Place of the source, two and a half metres beside that of the mast: the most level one of eight.</summary>
        public DVec3? Put()
        {
            if (Best() is not { } b) return null;
            if (_of == b) return _box;
            var up = b.Normalized();
            var site = g.Get<ISites>("sites")?.Site("ligeia");
            var side = _from - b;
            side = side.AddScaled(up, -side.Dot(up)).Normalized();
            var least = 1e9;
            for (var i = 0; i < 8; i++)
            {
                var q = Down(b.AddScaled(side, 2.6));
                var cost = Math.Abs(q.Length - b.Length) + (site?.Call("free", q, 0.45) is false ? 9 : 0) + i * 0.01;
                if (cost < least)
                {
                    least = cost;
                    _box = q;
                }
                side = side.RotateAxisAngle(up, Math.PI / 4);
            }
            _of = b;
            return _box;
        }

        /// <summary>The source stands there from now on, with a cable to the mast.</summary>
        public void Stand()
        {
            if ((Put() ?? c.Eva?.Pos) is { } p) c.S.Carry.Stand("quelle", "quelle", p, Best(), "titan");
        }
    }

    /// <summary>
    /// The mast stands: three anchors before the gust front arrives. Too late: wait until it has passed, raise the mast, set
    /// the loose anchor again. Climbing aboard stops the clock.
    /// </summary>
    private static async GameTask Storm(Ctx c, IStorm storm, Func<DVec3?> mast)
    {
        var g = c.G;
        if (c.Eva is not { } eva || g.Get<Interact>("interact") is not { } interact) return;
        Func<DVec3?> foot = () => mast()?.AddScaled(eva.Pos.Normalized(), 0.5);
        var anchors = new Goal[3];
        for (var n = 0; n < 3; n++)
        {
            var i = n;
            anchors[i] = new Goal { Kind = "use", Id = "anker_" + i, Pos = () => i < storm.Anchors.Count ? storm.Anchors[i] : null, R = 2.4, Close = true };
            interact.Add(new Interactable(anchors[i].Id!, anchors[i].Pos!, 2.6, () => Loc.L("Anker setzen", "Set the anchor"), () => storm.Set(i))
            {
                Hold = 0.8, Enabled = () => !eva.Locked && Open(i),
            });
        }
        var raise = new Goal { Kind = "use", Id = "mast_auf", Pos = foot, R = 3, Close = true };
        var rest = new Goal { Kind = "wait" };
        interact.Add(new Interactable("mast_auf", foot, 3.4, () => Loc.L("Mast aufrichten", "Raise the mast"), () => storm.Raise())
        {
            Hold = 2, Anywhere = true, Enabled = () => !eva.Locked && storm.Fallen && Over(),
        });
        try
        {
            var pick = -1;
            bool held = false, fell = false;
            while (!storm.Done)
            {
                await c.OnFoot("ligeia");
                if (storm.Phase == "aus")
                {
                    // Beginning, loaded save game or back from a detour: the clock runs only once the player is at the mast, and
                    // then from the start.
                    if (mast() is not { } m || eva.Pos.DistanceTo(m) > 20)
                    {
                        await c.GoTo("ligeia", mast, 12, Loc.L("Zurück zum Mast", "Back to the mast"), Loc.L("Mast", "Mast"));
                    }
                    if (mast() is not { } at || !eva.Active) continue;
                    // Nothing but noise now, and its display would lie over the markers of the anchors.
                    g.Get<Receiver>("receiver")?.Toggle(false);
                    storm.Begin(at);
                }
                Goal? now = null;
                int shown = -1, clock = -1;
                Func<string?> text = () => storm.Fallen
                    ? Over() ? Loc.L("Den Mast aufrichten", "Raise the mast") : Loc.L("Der Mast liegt: warten, bis die Front durch ist", "The mast is down: wait until the front has passed")
                    : Fixed() < 3 ? Loc.L($"Den Mast verankern: {Fixed()} von 3", $"Anchor the mast: {Fixed()} of 3")
                    : Loc.L("Die Böenfront abwarten", "Wait for the gust front to pass");
                Func<string?> keys = () => storm.Fallen
                    ? Over() ? Loc.L("F  zwei Sekunden halten", "F  hold for two seconds") : null
                    : Fixed() < 3 ? Loc.L("SHIFT  laufen   ·   F  Anker setzen", "SHIFT  run   ·   F  set the anchor") : null;
                c.Objective(text, keys);
                await c.Until(() =>
                {
                    if (Fixed() == 3 && !held && !fell && !Over())
                    {
                        held = true;
                        _ = c.Talk("m7_b2");
                    }
                    if (storm.Fallen && Over() && !fell)
                    {
                        fell = true;
                        _ = c.Talk("m7_b3");
                    }
                    if (pick < 0 || !Open(pick)) pick = Nearest();
                    var wanted = storm.Fallen ? Over() ? raise : rest : pick < 0 ? rest : anchors[pick];
                    if (wanted != now) c.Goal(now = wanted);
                    ShowMarkers(ref shown);
                    ShowClock(ref clock);
                    return storm.Done || !eva.Active;
                });
                g.Ui?.Prompt("mission", null);
                for (var i = 0; i < 3; i++) c.Marker("anker_" + i, null);
                c.Marker("goal", null);
            }
            c.Objective();
            c.Goal(rest);
            storm.End();
        }
        finally
        {
            for (var i = 0; i < 3; i++) interact.Remove("anker_" + i);
            interact.Remove("mast_auf");
        }

        bool Open(int i) => !storm.Fixed[i] && !storm.Fallen;
        bool Over() => storm.Phase == "vorbei";
        int Fixed() => (storm.Fixed[0] ? 1 : 0) + (storm.Fixed[1] ? 1 : 0) + (storm.Fixed[2] ? 1 : 0);

        // −1 if none is open.
        int Nearest()
        {
            var nearest = -1;
            var least = 1e9;
            for (var i = 0; i < storm.Anchors.Count; i++)
            {
                var d = storm.Anchors[i].DistanceTo(eva.Pos);
                if (!Open(i) || d >= least) continue;
                least = d;
                nearest = i;
            }
            return nearest;
        }

        // What is marked: one bit per open anchor, 8 = the foot of the fallen mast, 16 = nothing until the front has passed.
        void ShowMarkers(ref int shown)
        {
            var open = storm.Fallen ? Over() ? 8 : 16 : (Open(0) ? 1 : 0) + (Open(1) ? 2 : 0) + (Open(2) ? 4 : 0);
            if (open == shown) return;
            shown = open;
            for (var i = 0; i < 3; i++) c.Marker("anker_" + i, Open(i) ? anchors[i].Pos : null, Loc.L("Anker", "Anchor"), "goal", 1.5);
            c.Marker("goal", open == 8 ? foot : null, Loc.L("Mast", "Mast"));
        }

        void ShowClock(ref int shown)
        {
            var seconds = storm.Phase == "zieht auf" && eva.Active && Fixed() < 3 ? (int)Math.Ceiling(storm.Left) : 0;
            if (seconds == shown) return;
            shown = seconds;
            g.Ui?.Prompt("mission", seconds > 0 ? Loc.L($"Böenfront in {seconds} s", $"Gust front in {seconds} s") : null, new PromptOpts(null, 1 - storm.Left / 40));
        }
    }
}
