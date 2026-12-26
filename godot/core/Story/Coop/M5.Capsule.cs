using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World.Sites;

namespace Echolot.Core.Story.Coop;

// Boarding the diving capsules.
internal static partial class M5
{
    /// <summary>Eye above the root of the sitting figure, m.</summary>
    private const double SeatHeight = 1.2;

    /// <summary>
    /// Whoever boards then sits in it as well: the view from the seat, and for the others the figure below the dome. Afterwards
    /// everybody stands again where they climbed in.
    /// </summary>
    private sealed class Seat(CrewCtx c, SiteRef site, int no)
    {
        private readonly Eva? _eva = c.G.Get<Eva>("eva");
        /// <summary>Asked for every frame until the place answers.</summary>
        private readonly object?[] _no = [no];
        private DVec3 _stand;

        public bool Taken { get; private set; }
        /// <summary>The picture is just going dark or coming back.</summary>
        public bool Busy { get; private set; }
        /// <summary>Where the player stands after the dive; null = where they are.</summary>
        public DVec3? Stand => Taken ? _stand : null;

        /// <summary>Sits down as soon as that is possible; without the place in the scene the figure stays where it is.</summary>
        public void Wish()
        {
            if (Busy || Taken || c.Fast || _eva is not { Active: true } eva || site.Site is null) return;
            if (site.Api("seat", _no) is not CapsuleSeat place) return;
            c.Bg(Sit(eva, place));
        }

        private async GameTask Sit(Eva eva, CapsuleSeat place)
        {
            Busy = true;
            await c.Ext(c.S.Fade(0, 0.5), 2);
            if (eva.Active && c.Crew.Rec("drin") is null)
            {
                Taken = true;
                _stand = eva.Pos;
                eva.Locked = true;
                eva.Vel = DVec3.Zero;
                eva.State = EvaState.Ladder;
                eva.Clip = "sit";
                var up = place.Pos.Normalized();
                eva.Pos = place.Pos.AddScaled(up, -SeatHeight);
                eva.Fwd = eva.Face = (place.Look - place.Pos).Normalized();
                eva.Pitch = 0;
                eva.Quat = MathX.LookQuat(eva.Face, up);
            }
            Busy = false;
            // Otherwise the dive fades in anyway.
            if (c.Crew.Rec("drin") is null) await c.Ext(c.S.Fade(1, 0.6), 2);
        }

        /// <summary>Back on the ice, without a dive.</summary>
        public void Out()
        {
            if (!Taken) return;
            Taken = false;
            if (_eva is not { Active: true } eva) return;
            eva.Clip = null;
            eva.Locked = false;
            eva.SetPose(_stand);
        }

        /// <summary>The dive is on its way.</summary>
        public void Leave()
        {
            if (!Taken || _eva is not { } eva) return;
            Taken = false;
            eva.Clip = null;
            eva.Locked = false;
            eva.State = EvaState.Ground;
            eva.Pos = _stand;
        }
    }

    private static async GameTask Capsule(CrewCtx c)
    {
        // Johanna ordered more capsules than she needed: one for everybody. The one at the frame is for the first in the row, the
        // others stand beside it on the ice.
        var site = c.Site("conamara");
        var crew = c.Crew;
        var dive = c.Dive;
        var first = site.At("capsule", 55, 25);
        var my = Number(crew.Me);
        var mine = my > 0 ? site.At("capsule_" + my, 55 + 4 * my, 27) : first;
        site.Api("capsuleGone", false);
        site.Api("spare", c.N - 1);
        await c.OnFoot("conamara");
        _ = c.Talk("m5_03");
        if (c.N > 1) c.Aside("bei_kapsel", () => c.Out && FromMe(c, first) < 34, r => { _ = c.Talk("m5_c1"); });
        await c.Go("go_kapsel", "conamara", first, 9, Loc.L("Zu den Tauchkapseln am Spalt gehen", "Walk to the diving capsules by the crack"),
            Loc.L("Tauchkapseln", "Diving capsules"));
        c.Unlock("tech_lot_kapsel");
        site.Api("openCapsule");

        var seat = new Seat(c, site, my);
        c.After(seat.Out);
        var shut = new HashSet<int>();
        _ = c.Bg(c.Until(() =>
        {
            var inside = crew.Claims("drin");
            for (var i = 0; i < inside.Count; i++)
            {
                var no = Number(inside[i]);
                if (shut.Add(no)) site.Api("shut", no);
                if (inside[i] == crew.Me) seat.Wish();
            }
            return dive?.Active == true;
        }));

        // Whoever sits already checks the seals of the others from there.
        var tight = 0;
        var check = Jobs.Start(c,
        [
            Valve(c),
            .. Enumerable.Range(0, c.N - 1).Select(i => Seal((my + 1 + i) % c.N)),
            Sterne.Missing(c, JobAt.Foot, "drin"),
        ]);

        // Everybody climbs into their own; 15 s after the first one LOT puts the rest in.
        await c.Each("drin", Loc.L("In die Kapsel steigen", "Climb into the capsule"), after: 15, hold: 1, modes: ["eva"], pos: mine, radius: 3.5,
            text: Loc.L("In deine Tauchkapsel steigen", "Climb into your diving capsule"));
        c.Cue("m5_descent");
        c.Goal(new Goal { Kind = "wait" });
        if (dive is not null)
        {
            var descent = dive.Active ? null : dive.Begin(seat.Stand);
            _ = c.Talk("m5_04");
            if (descent is not null) await c.Ext(descent, 150);
            seat.Leave();
            site.Api("capsuleGone", true);
        }
        else
        {
            seat.Out();
            await c.Say("m5_04");
        }
        check.Stop();
        await c.Spoken();

        // Whose capsule it is: the order of the seats, without the empty ones.
        int Number(int slot)
        {
            var k = 0;
            for (var i = 0; i < slot; i++) k += (crew.At.Mask >> i) & 1;
            return Math.Min(k, c.N - 1);
        }

        bool Sits() => CrewCtx.Has(crew.Claims("drin"), crew.Me) && dive?.Active != true && !seat.Busy;

        Job Seal(int i)
        {
            var pos = site.At("dicht_" + i, 55 + 4 * i, 25, 1.5);
            var label = Loc.L("Dichtung", "Seal");
            return Jobs.Key(c, "dichtung_" + i, "scan", Loc.L("Die Dichtungen der anderen Kapseln prüfen", "Check the seals of the other capsules"), Loc.L("R  halten", "R  hold"),
                held: 2, pos: pos, r: 0.25) with
            {
                At = JobAt.Foot, When = Sits, Mark = new JobMark(pos, label), Bar = label,
                Word = () => ++tight == 1 ? Loc.L("Dicht. Das hält noch zehnmal so tief.", "Tight. That would hold ten times as deep.") : null,
            };
        }
    }

    /// <summary>Distance of the own figure to a place; infinite while one of the two is not there.</summary>
    private static double FromMe(CrewCtx c, Func<DVec3?> pos) => c.Eva is { } eva && pos() is { } p ? p.DistanceTo(eva.Pos) : double.PositiveInfinity;

    /// <summary>Whoever is not in the water yet (came aboard later) goes down here.</summary>
    private static async GameTask Under(CrewCtx c)
    {
        if (c.Dive is not { } dive) return;
        if (!dive.Active) await c.Until(() => dive.Active, 8);
        if (dive.Active) return;
        await c.Ext(dive.Begin(), 150);
        if (c.G.Get<Eva>("eva") is { } eva) eva.Locked = false;
    }
}
