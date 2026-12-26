using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story.Coop;

// The radiation belt of Jupiter, on the way to Europa.
internal static partial class M5
{
    /// <summary>
    /// Europa lies in the middle of the radiation belt: LOT warns ten seconds ahead. A head finds out where the stream comes from,
    /// the pilot rolls the hull in between. If that works, one picture flickers, otherwise all.
    /// </summary>
    /// <remarks>
    /// The stream goes round with Jupiter and hits the ship across its path; the angle comes from the host and stands two radians
    /// beside the attitude the hull has just then.
    /// </remarks>
    private static IEnumerable<Job> Belt(CrewCtx c)
    {
        const string key = "guertel";
        const int lead = 10;
        var g = c.G;
        var crew = c.Crew;
        var s = g.Ship;
        bool saw = false, shut = false;
        double p = 0;
        c.Aside("strom", () => saw, _ => { });
        c.Aside("schild", () => shut, _ =>
        {
            if (Soon()) c.Notify(Loc.L("Der Rumpf liegt im Strom. Gut so.", "The hull is in the stream. Good."));
        });
        c.Bg(Pass());

        var radiation = Loc.L("Strahlung", "Radiation");
        return
        [
            Jobs.Look(c, "strom", From, Loc.L("Strahlung: Woher kommt der Strom?", "Radiation: where is the stream coming from?"), sec: 1.2, r: 0.25) with
            {
                First = true, Mark = new JobMark(From, radiation, Bare: true), Bar = radiation,
                Hint = Txt.Live(() => Loc.L($"Noch {Left()} s   ·   MAUS  hinsehen, dann sieht es der Pilot", $"{Left()} s left   ·   MOUSE  look at it, then the pilot can see it")),
                When = () => Soon() && crew.Rec("strom") is null && Jobs.Sees(c, From()), Done = () => saw = true,
            },
            new Job
            {
                Id = "schild", At = JobAt.Pilot, First = true,
                Text = Txt.Live(() => Known()
                    ? Loc.L("Den Bauch in den Strom rollen: Er schirmt die Köpfe ab", "Roll the belly into the stream: it shields the heads")
                    : Loc.L("Strahlungsgürtel voraus: Die Köpfe suchen den Strom", "Radiation belt ahead: the heads are looking for the stream")),
                Hint = Txt.Live(() => Known()
                    ? Loc.L($"Noch {Left()} s   ·   Q  oder E  halten, bis die Marke unten liegt", $"{Left()} s left   ·   Q  or E  hold until the marker is at the bottom")
                    : Loc.L($"Noch {Left()} s", $"{Left()} s left")),
                Goal = new Goal { Kind = "key", LiveId = () => Math.Sin(Miss()) > 0 ? "rollLeft" : "rollRight", Min = 1 },
                Mark = new JobMark(() => Known() ? From() : null, radiation, Bare: true), Bar = Loc.L("Abschirmung", "Shielding"),
                When = () => Soon() && crew.Rec("schild") is null, Begin = () => p = 0,
                Step = dt => p = MathX.Clamp(p + (Math.Abs(Miss()) < 0.6 ? dt : -dt), 0, 1), Done = () => shut = true,
            },
            // And stay like this, otherwise the pilot rolls it out again at once.
            new Job
            {
                Id = "liegen", At = JobAt.Pilot, First = true, Text = Loc.L("So liegen bleiben, gleich ist der Strom da", "Keep her like this, the stream is almost here"),
                Hint = Txt.Live(() => Loc.L($"Noch {Left()} s", $"{Left()} s left")), Goal = new Goal { Kind = "still" },
                When = () => Soon() && crew.Rec("schild") is not null, Step = _ => 0,
            },
        ];

        Cruise? Trip() => g.Mode == "cruise" && g.Get<Cruise>("cruise") is { Target.Body: "europa" } cruise ? cruise : null;

        // Moment, and roll angle of the stream; zeros = no room for it on this trip.
        double[]? Plan() => c.Fast ? null : crew.Rec(key)?.V is { Length: >= 2 } v ? v : null;
        bool Soon() => Plan() is { } v && v[0] > 0 && crew.Now() < v[0] && Trip() is not null;
        int Left() => Plan() is { } v ? (int)MathX.Clamp(Math.Ceiling(v[0] - crew.Now()), 0, 99) : 0;
        double Miss() => Plan() is { } v && Trip() is { } cruise ? MathX.WrapPi(v[1] - cruise.Roll) : 0;
        DVec3? From() => Soon() ? new DVec3(0, -1, 0).Rotate(DQuat.FromAxisAngle(DVec3.UnitZ, Miss())).Rotate(s.Quat) * 1e9 + s.Pos : null;
        bool Known() => crew.Rec("strom") is not null || Left() <= 5;

        async GameTask Pass()
        {
            double calm = 0;
            await c.Until(() =>
            {
                if (c.Fast) return false;
                if (crew.Rec(key) is not null) return true;
                if (!crew.Host) return false;
                if (Trip() is not { } cruise)
                {
                    calm = 0;
                    if (g.World.Ref.Id == "europa" && g.Mode == "flight") crew.Settle(key, new Rec(crew.Me, [0, 0]));
                    return crew.Rec(key) is not null;
                }
                calm = c.S.Radio.Busy || cruise.Progress <= 0 ? 0 : calm + c.S.Dt;
                // Only if there is still room for it before the ship swings in.
                if (calm > 0.4 && cruise.Duration * (0.9 - cruise.Progress) > lead + 1)
                    crew.Settle(key, new Rec(crew.Me, [crew.Now() + lead, MathX.WrapPi(cruise.Roll + (g.Rng.Next() < 0.5 ? -2 : 2))]));
                return crew.Rec(key) is not null;
            });
            var at = Plan()?[0] ?? 0;
            if (!(at > 0) || !Soon() || crew.Active.Count < 2) return;
            c.Notify(Loc.L($"Strahlungsgürtel in {lead} Sekunden. Der Rumpf hält ihn ab, die Sensorköpfe nicht.",
                $"Radiation belt in {lead} seconds. The hull stops it, the sensor heads don't."));
            await c.Until(() => crew.Now() >= at);
            if (c.Fast || crew.Now() > at + 2) return;
            var ok = crew.Rec("schild") is not null;
            int[] heads = [.. crew.Active.Where(m => m.Station != Station.Pilot && m.Body is null).Select(m => m.Slot)];
            g.Get<Flight>("flight")?.AddShake(ok ? 0.25 : 0.7);
            crew.Repair.Offer(RepairKind.Blitz, ok ? [.. heads.Take(1)] : heads);
            await c.Delay(2.5);
            c.Notify(ok
                ? Loc.L("Das meiste hat der Rumpf abgefangen. Nur ein Bild flackert.", "The hull caught most of it. Only one picture is flickering.")
                : Loc.L("Das ging durch die Sensorköpfe. Alle Bilder flackern.", "That went right through the sensor heads. Every picture is flickering."));
        }
    }
}
