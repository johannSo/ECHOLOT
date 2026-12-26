using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story.Coop;

/// <summary>Work with the hands on Titan: tapping the ground, listening at the ropes.</summary>
internal static partial class M7
{
    /// <summary>In which order the places are tried: the one that holds comes last.</summary>
    private static readonly int[] TapOrder = [0, 2, 1];

    /// <summary>Tapping three places: only the middle one holds (tapGround). Done as soon as it is found or the source stands already.</summary>
    private static async GameTask TapGround(CrewCtx c, Func<DVec3?> dry, Func<DVec3?> shore, Func<bool> found)
    {
        var g = c.G;
        var crew = c.Crew;
        if (g.Get<Interact>("interact") is not { } interact || c.Eva is not { } eva) return;
        var places = new Func<DVec3?>[3];
        var goals = new Goal[3];
        var soft = new bool[3];
        var pick = 0;
        for (var n = 0; n < 3; n++)
        {
            var i = n;
            var key = "klopf_" + i;
            places[i] = () => At(i);
            goals[i] = new Goal { Kind = "use", Id = key, Pos = places[i], R = 2.2 };
            interact.Add(new Interactable(key, places[i], 2.4, () => Loc.L("Den Boden abklopfen", "Tap the ground"), () =>
            {
                crew.Sound.Crew("tap", At(i));
                crew.Claim(key);
            })
            {
                Hold = 0.7, Enabled = () => !eva.Locked && !soft[i] && !CrewCtx.Has(crew.Claims(key), crew.Me),
            });
        }
        try
        {
            await c.Track(() =>
            {
                Sinks(0);
                Sinks(2);
                if (found()) return true;
                if (soft[pick] || places[pick]() is null) pick = Next();
                return false;
            }, "ligeia", () => goals[pick], Loc.L("Trockenen Grund suchen: den Boden abklopfen", "Look for dry ground: tap the ground"),
            Loc.L("F  halten   ·   nah am Ufer gibt er nach", "F  hold   ·   it's soft near the shore"),
            new TrackMark(() => places[pick](), Loc.L("Abklopfen", "Tap here")));
            if (crew.Rec("klopf_1") is not null) c.Notify(Loc.L("Fest und trocken. Hierher damit.", "Firm and dry. Bring it here."));
        }
        finally
        {
            foreach (var goal in goals) interact.Remove(goal.Id!);
        }

        void Sinks(int i)
        {
            if (soft[i] || c.Due(goals[i].Id!) is null) return;
            soft[i] = true;
            c.Notify(Loc.L("Weich. Hier sackt alles ein.", "Soft. Anything would sink in here."));
        }

        int Next()
        {
            foreach (var i in TapOrder) if (!soft[i]) return i;
            return 1;
        }

        // Closer to the sea the ground gives way.
        DVec3? At(int i)
        {
            if (dry() is not { } d || shore() is not { } s || g.Terrain is not { } terrain) return null;
            if (i == 1) return d;
            var up = d.Normalized();
            var to = s - d;
            to = to.AddScaled(up, -to.Dot(up)).Normalized();
            var side = up.Cross(to);
            var p = (to * 8).AddScaled(side, i == 0 ? -7 : 7) + d;
            return p.WithLength(g.World.Ref.R + terrain.HeightAt(p));
        }
    }

    /// <summary>
    /// In the morning at the mast (ropes3): the three ropes hum, each carries one of the three voices. Everybody puts a hand on one and
    /// hears only this one at first; only together it is the whole.
    /// </summary>
    private static async GameTask HummingRopes(CrewCtx c, Func<DVec3?> mast)
    {
        const string key = "seile";
        var g = c.G;
        var crew = c.Crew;
        var storm = g.Get<IStorm>("storm");
        if (g.Get<Interact>("interact") is not { } interact || crew.Rec(key) is not null) return;
        var places = new Func<DVec3?>[3];
        var goals = new Goal[3];
        var rest = new Goal { Kind = "wait" };
        int on = -1, said = -1;
        double t = 0, heard = 0;
        var pick = c.Rank % 3;
        var source = new SoundSource { Pos = () => At(on < 0 ? pick : on), Voices = -7, Strength = 0.12, Omni = true };
        c.Source(source);
        for (var n = 0; n < 3; n++)
        {
            var i = n;
            places[i] = () => At(i);
            goals[i] = new Goal { Kind = "use", Id = "seil_ohr_" + i, Pos = places[i], R = 2.4, Close = true };
            interact.Add(new Interactable(goals[i].Id!, places[i], 2.8, () => Loc.L("Hand an das Seil legen", "Put a hand on the rope"), () =>
            {
                Touch(i);
                if (!CrewCtx.Has(crew.Claims(key), crew.Me)) crew.Claim(key);
            })
            {
                Hold = 0.8, Enabled = () => c.Eva?.Locked != true && on != i,
            });
        }
        try
        {
            await c.Track(() =>
            {
                if (on != said)
                {
                    said = on;
                    if (on >= 0) c.Role(Word());
                }
                if (c.Due(key, By.All) is not null) return true;
                if ((t += c.S.Dt) > 40 && crew.Host) crew.Settle(key, new Rec(crew.Me, []));
                return crew.Rec(key) is not null;
            }, "ligeia", () => on < 0 ? goals[pick] : rest,
            Txt.Live(() => on < 0 ? Loc.L("Die Seile summen: an deinem hinhören", "The ropes are humming: listen at yours")
                : Loc.L("Hinhören, bis alle eines haben", "Listen until everyone has one")),
            Txt.Live(() => on < 0 ? Loc.L("F  halten: Hand an das Seil", "F  hold: hand on the rope") : null),
            new TrackMark(() => on < 0 ? At(pick) : null, Loc.L("Dein Seil", "Your rope")));
            if (on < 0) Touch(pick);
            c.Goal(rest);
            await c.Until(() => (heard += c.S.Dt) > 7);
        }
        finally
        {
            foreach (var goal in goals) interact.Remove(goal.Id!);
            if (!c.Ended) c.Role(null);
        }

        void Touch(int i)
        {
            on = i;
            source.Voices = -(1 << i);
            source.Strength = 0.85;
        }

        string Word() => on switch
        {
            0 => Loc.L("Dein Seil trägt den Herzschlag.", "Your rope carries the heartbeat."),
            1 => Loc.L("Dein Seil trägt den leisen Schlag von Enceladus.", "Your rope carries the soft beat from Enceladus."),
            _ => Loc.L("Dein Seil trägt etwas sehr Tiefes.", "Your rope carries something very deep."),
        };

        // Where the rope hangs at chest height.
        DVec3? At(int i)
        {
            if (mast() is not { } m || g.Terrain is not { } terrain) return null;
            DVec3 p;
            if (i < storm?.Anchors.Count)
            {
                p = (storm.Anchors[i] - m) * 0.62 + m;
            }
            else
            {
                var (east, north) = MathX.EastNorth(m.Normalized());
                var a = i * 2 * Math.PI / 3;
                p = m.AddScaled(east, 7 * Math.Cos(a)).AddScaled(north, 7 * Math.Sin(a));
            }
            return p.WithLength(g.World.Ref.R + terrain.HeightAt(p) + 1.1);
        }
    }
}
