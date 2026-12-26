using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story.Coop;

// Own work under water.
internal static partial class M5
{
    /// <summary>Which of the three long ways is just being swum: "decke" (ceiling), "tiefe" (deep), "zug" (procession), or "" for none.</summary>
    private sealed class Leg
    {
        public string At { get; set; } = "";
    }

    /// <summary>
    /// The three long ways under water: everybody follows the marker and now and then has something of their own, never all the
    /// same. The marker stays.
    /// </summary>
    /// <param name="far">Distance to a place of the dive, m.</param>
    private static void OnTheWay(CrewCtx c, Leg leg, Func<DVec3?> singer, Func<string, double> far)
    {
        var g = c.G;
        var d = c.Dive;
        var crew = c.Crew;
        Func<DVec3?> below = () => d is { Active: true } ? d.Pos - new DVec3(0, 40, 0) : null;
        Func<DVec3?> last = () => d?.SingerAt(4), third = () => d?.SingerAt(2);
        var hit = 0;
        var told = false;
        c.After(crew.OnEvent((from, kind, _) =>
        {
            if (kind == EventKind.Pulse && from != crew.Me && d is { Active: true } && leg.At.Length > 0) crew.Sound.Crew("tap", null, from);
        }));
        c.Aside("mitgeklopft", () => told, _ =>
        {
            d?.Answer(0.4);
            c.Notify(Loc.L("Sie antworten mit Licht. Sie haben den Takt gehört.", "They answer with light. They heard the beat."));
        });
        Jobs.Start(c,
        [
            Jobs.Look(c, "grund", below, Loc.L("Nach unten leuchten: Wie tief geht es noch?", "Shine a light downwards: how much further does it go?"), sec: 2.5, r: 0.45) with
            {
                At = JobAt.Dive, Nr = [0], Over = true, Bar = Loc.L("Lot", "Sounding"), When = On("decke", 95),
                Word = () => d?.FloorDistance > 1
                    ? Loc.L($"Bis zum Grund sind es noch {MathX.Round(d.FloorDistance)} Meter.", $"It is another {MathX.Round(d.FloorDistance)} metres to the bottom.")
                    : null,
            },
            LampOff(),
            Sterne.Neighbour(c, JobAt.Dive, [2, 3], On("decke", 95),
                (n, m) => Loc.L($"{n} ist {MathX.Round(m)} Meter neben dir. An der Kapsel ist alles dicht.", $"{n} is {MathX.Round(m)} metres from you. The capsule is tight.")),
            Jobs.Key(c, "rufen", "rollRight", Loc.L("Einmal pingen und warten, ob etwas antwortet", "Ping once and wait for an answer"), Loc.L("E  Ping", "E  ping")) with
            {
                At = JobAt.Dive, Nr = [0], Over = true, When = On("tiefe", 160), Word = () => Loc.L("Unten antworten Lichter.", "Lights answer from below."),
            },
            Jobs.Look(c, "zaehlen", singer, Loc.L("Die Lichter in der Tiefe zählen", "Count the lights in the deep"), sec: 5, r: 0.3) with
            {
                At = JobAt.Dive, Nr = [1, 3], Over = true, Bar = Loc.L("Zählen", "Counting"), When = On("tiefe", 130),
                Word = () => Loc.L("Fünf. Sie ziehen in einem weiten Kreis.", "Five. They are moving in a wide circle."),
            },
            Tap(),
            Jobs.Key(c, "laenge", "scan", Loc.L("Einen der Sänger der Länge nach messen", "Measure one of the singers from end to end"), Loc.L("R  halten", "R  hold"),
                held: 3, pos: third, r: 0.3) with
            {
                At = JobAt.Dive, Nr = [1], Over = true, Bar = Loc.L("Länge", "Length"), Mark = new JobMark(third, Loc.L("Sänger", "Singer"), "life"),
                When = () => Is("zug", 400) && Close(third, 70), Word = () => Loc.L("Vierzehn Meter. Etwas länger als ein Bus.", "Fourteen metres. A little longer than a bus."),
            },
            Jobs.Look(c, "nachhut", last, Loc.L("Dem letzten der Sänger folgen: Bleibt er dran?", "Keep an eye on the last singer: is it keeping up?"), sec: 6, r: 0.3,
                label: Loc.L("Der letzte", "The last one")) with
            {
                At = JobAt.Dive, Nr = [0, 3], Over = true, Bar = Loc.L("Im Blick behalten", "Keep in view"), When = () => Is("zug", 400) && Close(last, 80),
                Word = () => Loc.L("Er bleibt dran. Keiner von ihnen schwimmt allein.", "It is keeping up. None of them swims alone."),
            },
            Sterne.Neighbour(c, JobAt.Dive, [2], On("zug", 260),
                (n, m) => Loc.L($"{n} ist noch da, {MathX.Round(m)} Meter neben dir.", $"{n} is still there, {MathX.Round(m)} metres from you."), "nachbar_2"),
            Jobs.Look(c, "tiefer", below, Loc.L("Nach unten leuchten: Kommt der Grund?", "Shine a light downwards: is the bottom coming up?"), sec: 2.5, r: 0.45) with
            {
                At = JobAt.Dive, Nr = [1, 3], Over = true, Bar = Loc.L("Lot", "Sounding"), When = On("zug", 180),
                Word = () => d?.FloorDistance > 1
                    ? Loc.L($"Der Grund kommt näher: noch {MathX.Round(d.FloorDistance)} Meter.", $"The bottom is getting closer: {MathX.Round(d.FloorDistance)} metres to go.")
                    : null,
            },
        ]);

        Func<bool> On(string at, double from) => () => Is(at, from);

        // On this way, and so far from its end; the last 45 m belong to the story.
        bool Is(string at, double from)
        {
            if (leg.At != at) return false;
            var x = far(at switch { "decke" => "graze", "tiefe" => "singer", _ => "nereus" });
            return x < from && x > 45;
        }

        bool Close(Func<DVec3?> pos, double r) => d is not null && pos() is { } q && q.DistanceTo(d.Pos) < r;

        Job LampOff() => Jobs.Key(c, "finster", "lights", Loc.L("Kurz die Lampe aus: Leuchtet hier etwas von selbst?", "Lamp off for a moment: does anything glow on its own?"),
            Loc.L("L  Lampe", "L  lamp"), ok: () => d?.Lamp != true) with
        {
            At = JobAt.Dive, Nr = [1], Over = true, When = () => Is("decke", 80) && d?.Lamp == true, Done = () => c.Bg(Bright()),
            Word = () => Loc.L("Ja. Oben am Eis glimmt etwas, immer im selben Takt. Die Lampe geht gleich wieder an.",
                "Yes. Something is glimmering up by the ice, always in the same rhythm. The lamp will be back on in a moment."),
        };

        // Otherwise whoever forgets it would sit in the dark in the great scene later.
        async GameTask Bright()
        {
            await c.Delay(9);
            if (d is not { Active: true, Lamp: false }) return;
            d.Lamp = true;
            g.Events.Emit("lights", true);
        }

        Job Tap() => new()
        {
            Id = "klopfen", At = JobAt.Dive, Nr = [2, 0, 1], Over = true, Text = Loc.L("Im Takt gegen die Kapsel klopfen", "Tap on the capsule in time"),
            Hint = Loc.L("F  zwei Schläge, eine Pause", "F  two beats, a pause"), Goal = new Goal { Kind = "tap", Id = "interact" }, Bar = Loc.L("Mitklopfen", "Tap along"),
            When = () => Is("tiefe", 110) || Is("zug", 330), Begin = () => hit = 0, Done = () => told = true,
            Step = _ =>
            {
                if (c.Ui?.MenuOpen != true && g.Input.Pressed("interact"))
                {
                    hit++;
                    crew.Event(EventKind.Pulse, 1);
                    crew.Sound.Crew("pulse");
                }
                return hit / 6.0;
            },
        };
    }

    /// <summary>
    /// During the descent: hold F and let go with the beat. A valve that is closed at the wrong moment only hisses.
    /// </summary>
    private static Job Valve(CrewCtx c)
    {
        var g = c.G;
        var sound = c.Crew.Sound;
        double held = 0, beat = 0;
        var good = 0;
        return new Job
        {
            Id = "druck", At = JobAt.Dive, Over = true, Again = 5, Text = Loc.L("Den Druck in der Kapsel ausgleichen", "Equalise the pressure in the capsule"),
            // The beat to be seen as well: a little before, as long as a finger needs.
            Hint = Txt.Live(() => held > 0.3 && OffBeat(Rhythm.BeatCount(g.Time)) < 0.28
                ? Loc.L("Jetzt loslassen", "Let go now")
                : Loc.L("F  halten, beim Schlag loslassen", "F  hold, let go on the beat")),
            Goal = new Goal { Kind = "tap", Id = "interact", Min = 1 }, Bar = Loc.L("Druck", "Pressure"), When = () => c.Dive?.Descends == true,
            Begin = () =>
            {
                held = good = 0;
                beat = Math.Floor(Rhythm.BeatCount(g.Time));
            },
            Word = () => Loc.L("Der Druck stimmt. Die Kapsel knackt, das darf sie.", "The pressure is right. The capsule is creaking, and that's fine."),
            Step = dt =>
            {
                var b = Rhythm.BeatCount(g.Time);
                if (Math.Floor(b) != beat)
                {
                    beat = Math.Floor(b);
                    sound.Crew("pulse");
                }
                if (c.Ui?.MenuOpen != true && g.Input.Held("interact") > 0.5)
                {
                    held += dt;
                }
                else
                {
                    if (held > 0.3 && OffBeat(b) < 0.3)
                    {
                        good++;
                        sound.Crew("tap");
                    }
                    held = 0;
                }
                return good / 4.0;
            },
        };

        // Seconds to the nearest beat.
        static double OffBeat(double b) => Math.Abs(b - MathX.Round(b)) * Rhythm.Period;
    }
}
