using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story.Missions;
using Echolot.Core.World;

namespace Echolot.Core.Story.Coop;

/// <summary>Port of src/story/crew/m10.ts: the flight home with several players (CREW.md 6.2).</summary>
internal static class M10
{
    /// <summary>In the order of the mission.</summary>
    public static readonly (string Stage, Func<CrewCtx, GameTask> Run)[] Stages = [("aufbruch", Departure), ("erde", Earth)];

    /// <summary>The Earth is a blue dot beside the Sun: from here on the line about it is true, and up to here, m.</summary>
    private const double DotFrom = 2.2e9, DotTo = 3e8;

    /// <summary>
    /// On the way home everybody takes the beat back to the listening posts: look there, F. Everybody greets every post, the first
    /// greeting counts for all: it answers, and with each one the chorus in the background gets fuller.
    /// </summary>
    private static List<Job> Greetings(CrewCtx c)
    {
        var g = c.G;
        var crew = c.Crew;
        var w = g.World;
        var posts = Neben.Posts(c).TakeLast(9).ToList();
        var lit = new HashSet<string>();
        var jobs = new List<Job>();
        if (posts.Count == 0) return jobs;
        c.After(() =>
        {
            if (c.Listener is { } listener) listener.Ambient = null;
        });
        for (var i = 0; i < posts.Count; i++) Greet(posts[i].Id, posts[i].Body, i % 3);

        // Once all are greeted, whoever likes taps along with the beat; the others hear it.
        var hit = 0;
        c.After(crew.OnEvent((from, kind, _) =>
        {
            if (kind == EventKind.Pulse && from != crew.Me && !c.Fast) crew.Sound.Crew("tap", null, from);
        }));
        jobs.Add(Tap("takt_head", JobAt.Head));
        jobs.Add(Tap("takt_pilot", JobAt.Pilot));
        return jobs;

        void Greet(string id, string body, int head)
        {
            Func<DVec3?> pos = () => w.Ref.Id == body ? null : w.BodyPos(body);
            var name = Bodies.Get(body).Name;
            var key = "gruss_" + id;
            var sent = false;
            c.Aside(key.Length > 20 ? key[..20] : key, () => sent, _ =>
            {
                lit.Add(id);
                Sing();
                if (c.Fast) return;
                crew.Sound.Crew("pulse");
                if (lit.Count == posts.Count) c.Notify(Loc.L("Alle Posten geben den Schlag weiter.", "Every post is passing the beat on."));
            });
            jobs.Add(Make($"gruss_{id}_head") with { Nr = [head] });
            jobs.Add(Make($"gruss_{id}_pilot") with { At = JobAt.Pilot });

            Job Make(string job) => new()
            {
                Id = job,
                Text = Txt.Live(() => Loc.L($"Den Schlag weitergeben: Posten {name} ({lit.Count + 1} von {posts.Count})",
                    $"Pass the beat on: post {name} ({lit.Count + 1} of {posts.Count})")),
                Hint = Loc.L("Zum Posten sehen   ·   F  senden", "Look towards the post   ·   F  send"),
                Goal = new Goal { Kind = "key", Id = "interact", Pos = pos, R = 0.14 }, Mark = new JobMark(pos, name),
                // Somebody else may have reached it already.
                When = () => g.Mode == "cruise" && pos() is { } p && !sent && !lit.Contains(id) && !Jobs.Hidden(c, p),
                Step = _ => c.Ui?.MenuOpen != true && Jobs.Off(c, pos()) < 0.14 && g.Input.Pressed("interact") ? 1 : 0,
                Done = () =>
                {
                    sent = true;
                    crew.Sound.Crew("tap");
                },
                Word = () => Loc.L($"{name} antwortet.", $"{name} answers."),
            };
        }

        void Sing()
        {
            if (c.Listener is not { } listener) return;
            var share = (double)lit.Count / posts.Count;
            listener.Ambient = new SoundSource { Pos = () => DVec3.Zero, Voices = Math.Min(5, 1 + 4 * lit.Count / posts.Count), Strength = 0.1 + 0.22 * share, Omni = true };
        }

        Job Tap(string id, JobAt at) => new()
        {
            Id = id, At = at, Text = Loc.L("Den Takt mitklopfen: zwei Schläge, eine Pause", "Tap along: two beats, a pause"), Hint = Loc.L("F  im Takt", "F  in time"),
            Goal = new Goal { Kind = "tap", Id = "interact" }, Bar = Loc.L("Mitklopfen", "Tap along"), When = () => g.Mode == "cruise" && !Waiting(),
            Begin = () => hit = 0,
            Step = _ =>
            {
                if (c.Ui?.MenuOpen != true && g.Input.Pressed("interact"))
                {
                    hit++;
                    crew.Event(EventKind.Pulse, 1);
                    crew.Sound.Crew("pulse");
                }
                return hit / 12.0;
            },
            Again = 30,
        };

        // A post that can be seen has not been greeted yet.
        bool Waiting()
        {
            foreach (var (id, body) in posts) if (!lit.Contains(id) && body != w.Ref.Id && !Jobs.Hidden(c, w.BodyPos(body))) return true;
            return false;
        }
    }

    private static bool Listened(CrewCtx c) => c.S.Flags["branch"].Text() == "listen";

    private static async GameTask Departure(CrewCtx c)
    {
        var g = c.G;
        var crew = c.Crew;
        var flight = g.Get<Flight>("flight");
        var interact = g.Get<Interact>("interact");
        Outer.Chorus(c, true);

        // On the way back: looking there once more, everybody somewhere else.
        var ice = c.Site("triton_feld").At("klareis", 20, 40, 0.1);
        var eva = c.Eva;
        Func<bool> walk = () => eva is { Active: true } && eva.HatchPos().DistanceTo(eva.Pos) > 14;
        var last = Jobs.Start(c,
        [
            Jobs.Look(c, "eis_zurueck", ice, Loc.L("Noch einmal zurücksehen: zum klaren Eis", "Look back once more: at the clear ice"), sec: 3, r: 0.3) with
            {
                At = JobAt.Foot, Nr = [0, 3], Over = true, When = () => walk() && ice() is { } p && eva!.Pos.DistanceTo(p) > 12,
                Word = () => Listened(c) ? Loc.L("Sie leuchten weiter. Auch ohne uns.", "They go on glowing. Even without us.")
                    : Loc.L("Sie leuchten im Takt. In unserem und in ihrem.", "They glow in time. In ours and in theirs."),
            },
            Jobs.Look(c, "heim", () => g.World.BodyPos("sun"), Loc.L("Zur Sonne sehen: Dorthin geht es jetzt", "Look at the Sun: that is where we are going"),
                sec: 3, r: 0.15, label: Loc.L("Nach Hause", "Home")) with
            {
                At = JobAt.Foot, Nr = [1], Over = true, When = () => walk() && !Jobs.Hidden(c, g.World.BodyPos("sun")),
                Word = () => Loc.L("Von hier aus steht die Erde immer dicht neben der Sonne. Mit bloßem Auge sieht man sie kaum noch.",
                    "From here Earth is always close beside the Sun. You can hardly see it with the naked eye."),
            },
            Sterne.Neighbour(c, JobAt.Foot, [2, 0], walk,
                (name, m) => Loc.L($"{name} geht {MathX.Round(m)} Meter neben dir.", $"{name} is walking {MathX.Round(m)} metres from you.")),
            .. Sterne.LookOut(c), Jobs.Sights(c),
        ]);
        // The farewell is no march: after so many seconds everything goes on aboard for all.
        await c.Aboard(Loc.L("Zurück an Bord", "Back on board"), most: CrewCtx.Back);
        last.Stop();
        Outer.Chorus(c, false);
        await c.Delay(1);
        await c.Later(Loc.L("Acht Stunden später", "Eight hours later"), 8.4);
        c.Cue("m10_home");

        // Ignition as the first time, only that nobody counts now.
        await c.Say("m10_c1");
        if (crew.Rec("ignite2") is null)
        {
            // F means ignition here, not climbing out.
            Lock(true);
            try
            {
                c.Objective(Loc.L("Gemeinsam zünden", "Ignite together"), Loc.L("F  halten", "F  hold"));
                await c.Together("ignite2", Loc.L("Zündung", "Ignition"), 1, 8, modes: ["flight"]);
            }
            finally
            {
                Lock(false);
            }
            c.Objective();
            if (!c.Fast)
            {
                crew.Sound.Ignition(c.N);
                flight?.AddShake(0.8);
            }
        }
        var on = await c.Cast();
        await c.Say("m10_01");
        var own = Jobs.Start(c, [.. Greetings(c), .. Jobs.Voyage(c, ["sun", "neptune", "saturn", "jupiter", "earth"])]);
        string[] talk = ["m10_02", .. Of(Who.Sascha, "m10_s"), .. Of(Who.Kim, "m10_k"), .. Of(Who.Robin, "m10_r1", "m10_r2")];

        // The line about the dot beside the Sun is true only as long as the Earth is one: the cruise takes as long as the
        // conversations before it, and from that line on everybody only looks.
        c.After(() => crew.Quiet = false);
        await c.Travel("earth", text: Loc.L("Nach Hause: Kurs auf die Erde", "Home: course for Earth"), depart: talk, near: ["m10_03"], within: (DotFrom, DotTo),
            trip: () =>
            {
                double length = 3;
                foreach (var line in talk) length += c.S.Radio.Length(line) + 0.75;
                return Math.Min(110, 3.2 + (length + (c.S.Radio.Busy ? 7 : 0)) / 0.7);
            },
            close: () =>
            {
                own.Stop();
                crew.Quiet = !c.Fast;
                // Otherwise the view would still be on the last star, and the Earth would come unseen.
                if (crew.Pilot) flight?.ResetHead();
            });
        own.Stop();
        crew.Quiet = false;

        string[] Of(Who who, params string[] lines) => on(who) ? lines : [];

        void Lock(bool locked)
        {
            if (flight is not null) flight.Locked = locked;
            if (interact is not null) interact.Locked = locked;
        }
    }

    private static async GameTask Earth(CrewCtx c)
    {
        var g = c.G;
        var crew = c.Crew;
        await c.Travel("earth");
        Jobs.Start(c, Jobs.Survey(c), Jobs.Survey(c) with { Id = "messen_p", At = JobAt.Pilot }, Jobs.Sights(c));
        c.Cue("m10_earth");
        // At the end all sit together in the cabin: at the mast the hull would stand in front of the Earth.
        crew.Heads.Locked = true;
        crew.Heads.Seat(true);
        c.After(() => crew.Heads.Locked = false);
        c.Title(Loc.L("Heimkehr", "Homecoming"), Loc.L("Erde", "Earth"));
        await c.Spoken();
        await c.Quiet(() => c.Cine(() => g.World.Ref.Id == "earth" ? DVec3.Zero : null, async () =>
        {
            await c.Delay(4);
            await c.Say(Listened(c) ? "m10_b" : "m10_a");
            await c.Delay(4);
            await c.Say("m10_04");
            await c.Delay(5);
            await c.Say("m10_05");
            c.Cue("m10_end");
            await c.Delay(3);
            await c.Ext(c.S.Fade(0, 3), 6);
        }, 0.4, 0.9));
        crew.Heads.Locked = false;
        crew.Heads.Seat(false);

        // Everybody reads the credits as long as they like. All fly freely once more than half have finished, a minute after the
        // first one at the latest.
        bool shut = false, said = false;
        double t = 0;
        if (!c.Fast && c.Ui is { } ui) ui.Credits().Finally(() => shut = true);
        else shut = true;
        await c.Until(() =>
        {
            if (c.Due("abspann", By.Most) is not null) return true;
            if (shut && !said)
            {
                said = true;
                crew.Claim("abspann");
            }
            if (crew.Claims("abspann").Count == 0) return false;
            t += c.S.Dt;
            if (t > 60 && crew.Host) crew.Settle("abspann", new Rec(crew.Me, []));
            return crew.Rec("abspann") is not null;
        });
        await c.Ext(c.S.Fade(1, 2), 5);
        c.Unlock("wis_danach");
        c.Notify(Loc.L("Freies Erkunden: Alle Welten stehen offen.", "Free exploration: all worlds are open."));
    }
}
