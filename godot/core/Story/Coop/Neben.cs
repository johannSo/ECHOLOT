using System.Text.Json.Nodes;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Story.Coop;

/// <summary>What there is to hear (<see cref="Neben.Hear"/>).</summary>
/// <param name="Word">Sentence about it afterwards.</param>
/// <param name="Voices">As in <see cref="SoundSource.Voices"/>.</param>
/// <param name="Strength">By progress, 0…1.</param>
public sealed record Listening(string Text, string Label, Func<string> Word, int Voices, Func<double, double> Strength)
{
    /// <summary>Seconds of listening.</summary>
    public double Sec { get; init; } = 8;
    public IReadOnlyList<int>? Nr { get; init; }
    public bool Over { get; init; }
    public Func<bool>? When { get; init; }
}

/// <summary>
/// Port of src/story/crew/neben.ts: own work for the stages from Saturn on (CREW.md 6.2), built on <see cref="Jobs"/>: listening
/// back, checking the own posts, sending home.
/// </summary>
public static class Neben
{
    /// <summary>Light minutes in m.</summary>
    private const double LightMinute = 1.79875e10;

    /// <summary>The same work at the controls too, on a cruise, if the place can be seen through the window.</summary>
    private static Job Helm(CrewCtx c, Job j, Func<DVec3?> pos)
    {
        var gate = j.Gate;
        return j with { Id = j.Id + "_p", At = JobAt.Pilot, Nr = null, Gate = () => c.G.Mode == "cruise" && gate?.Invoke() != false && Jobs.Sees(c, pos()) };
    }

    /// <summary>Keeping the Listener on something and hearing what sounds there.</summary>
    public static Job Hear(CrewCtx c, string id, Func<DVec3?> pos, Listening o)
    {
        double p = 0;
        var source = new SoundSource { Pos = pos, Voices = o.Voices, Strength = o.Strength(0) };
        return new Job
        {
            Id = id, Text = o.Text, Nr = o.Nr, Over = o.Over, When = o.When,
            Hint = Loc.L("Den Horcher auf den stärksten Ausschlag halten", "Keep the Listener on the strongest reading"),
            Goal = new Goal { Kind = "aim", Id = id, Pos = pos, R = 0.13 },
            Bar = Loc.L("Horchen", "Listening"), Mark = new JobMark(pos, o.Label), Word = o.Word,
            Gate = () => pos() is not null,
            OnBegin = () =>
            {
                if (c.Listener is { On: false } listener) listener.Toggle(true);
                source.Strength = o.Strength(p);
                c.Source(source);
            },
            OnEnd = () =>
            {
                if (c.Listener?.Source == source) c.Source(null);
            },
            Step = dt =>
            {
                p = MathX.Clamp(p + (Jobs.Off(c, pos()) < 0.2 ? dt : -dt * 0.3) / o.Sec, 0, 1);
                source.Strength = o.Strength(p);
                return p;
            },
        };
    }

    /// <summary>Listening to a world (lausche), at the heads and on a cruise at the controls too.</summary>
    /// <param name="near">Place as long as one is still there.</param>
    public static IEnumerable<Job> ListenTo(CrewCtx c, string id, string body, Listening o, Func<DVec3?>? near = null)
    {
        var w = c.G.World;
        return [Hear(c, id, Pos, o), Helm(c, Hear(c, id, Pos, o), Pos)];

        DVec3? Pos()
        {
            if (w.Ref.Id == body) return c.G.Mode == "cruise" ? DVec3.Zero : near?.Invoke();
            var p = w.BodyPos(body);
            return Jobs.Hidden(c, p) ? null : p;
        }
    }

    /// <summary>
    /// Sending something to Darmstadt (senden): on a cruise keeping the Earth in the middle. It is astern almost always, so it
    /// is the work of a head; the controls get it only if it stands in front of the window. Once is enough for all.
    /// </summary>
    public static IEnumerable<Job> Send(CrewCtx c, string what)
    {
        var w = c.G.World;
        var sent = false;
        Func<DVec3?> pos = () => w.Ref.Id == "earth" ? null : w.BodyPos("earth");
        c.Aside("gesendet", () => sent, _ => { sent = true; });
        return [Make("senden") with { Nr = [1] }, Make("senden_p") with { At = JobAt.Pilot }];

        Job Make(string id) =>
            Jobs.Look(c, id, pos, Loc.L($"Nach Darmstadt senden: {what}", $"Send to Darmstadt: {what}"), sec: 7, r: 0.12, label: Loc.L("Erde", "Earth")) with
            {
                Hint = Loc.L("Die Erde in der Mitte halten", "Keep Earth centred"), Bar = Loc.L("Senden", "Sending"),
                When = () => c.G.Mode == "cruise" && !sent && Jobs.Sees(c, pos()), Done = () => sent = true,
                Word = () =>
                {
                    var m = Math.Max(1, MathX.Round((pos()?.DistanceTo(c.G.View.Pos) ?? 0) / LightMinute));
                    return Loc.L($"Gesendet. In {m} Minuten ist es in Darmstadt.", $"Sent. It will reach Darmstadt in {m} minutes.");
                },
            };
    }

    /// <summary>Posts that have been set up (posten), except on Earth, the oldest first: id and body.</summary>
    public static IReadOnlyList<(string Id, string Body)> Posts(CrewCtx c)
    {
        var list = new List<(string, string)>();
        if (c.S.Flags["posts"] is not JsonObject posts) return list;
        foreach (var (id, post) in posts) if ((post as JsonObject)?["body"].Text() is { } body && body != "earth" && Bodies.Find(body) is not null) list.Add((id, body));
        return list;
    }

    /// <summary>The listening posts this crew has set up (netz): checking whether they transmit. On the way home they carry the beat on.</summary>
    public static IEnumerable<Job> Net(CrewCtx c, int max = 3)
    {
        var posts = Posts(c);
        return
        [
            .. posts.Skip(Math.Max(0, posts.Count - max)).SelectMany((post, i) =>
            {
                var name = Bodies.Get(post.Body).Name;
                return ListenTo(c, "netz_" + post.Id, post.Body, new Listening(
                    Loc.L($"Den Horchposten prüfen: {name}", $"Check the listening post: {name}"), name,
                    () => Loc.L($"{name}: Der Posten sendet.", $"{name}: the post is transmitting."), 1, k => 0.12 + 0.25 * k) { Nr = [i % 3], Sec = 6 });
            }),
        ];
    }
}
