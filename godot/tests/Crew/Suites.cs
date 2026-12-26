using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Xunit.Abstractions;

namespace Echolot.Tests.Crew;

/// <summary>What the suites of tests/crewsim.mjs have in common: a crew at a certain place, keys pressed by hand, things that happen on the way.</summary>
internal static partial class Suites
{
    public static readonly DVec3 Ahead = new(0, 0, -1);

    public static void Must(this Round r, bool ok, string text)
    {
        if (!ok) r.Bad("case", text);
    }

    /// <summary>Writes down how the round went and fails the test if something was wrong.</summary>
    public static void Close(this Round r, ITestOutputHelper output, string extra = "")
    {
        output.WriteLine($"{r.Path.Count} stages up to {r.Stage}, {r.T / 60:F1} min, {r.Hub.Sent} packets (at most {r.Hub.Max} bytes) {extra}");
        output.WriteLine(r.Cause());
        output.WriteLine(string.Join("\n", r.Notes));
        r.AssertClean();
    }

    public static IReadOnlyList<Who> People(int n) => [.. CrewTables.Everybody.Take(n)];

    // ---------- Around the table ----------

    /// <summary>A storage with the solo journey at this stage.</summary>
    public static MemoryStorage Solo(string stage)
    {
        var storage = new MemoryStorage();
        storage.Set(SaveGame.Key, Round.SaveAt(stage, "answer"));
        return storage;
    }

    /// <summary>n people in the lobby, all ready, not cast off yet. seats = who is not as usual.</summary>
    public static Round Gather(int n, params Player?[] seats)
    {
        var r = new Round(new RoundOptions { Crew = People(n) }) { Trouble = true };
        for (var i = 0; i < n; i++)
        {
            var c = r.Add((seats.ElementAtOrDefault(i) ?? new Player()) with { Who = (Who)i, Name = Table.Names[i], Open = i == 0 });
            r.Until(() => !c.Crew.Lobby.Waiting, 15, c.Describe());
        }
        r.Until(() => r.Here.TrueForAll(c => c.Crew.Members.Count == n), 15, "The players do not see each other");
        foreach (var c in r.Here)
        {
            c.C.Run(() =>
            {
                c.Crew.Lobby.Pick(c.Who);
                c.Crew.Lobby.Ready(true);
            });
        }
        r.Run(2);
        return r;
    }

    public static bool SetSail(this Round r, CastOff how = CastOff.New, string? id = null)
    {
        var host = r.Host!;
        host.C.Run(() => host.Crew.Lobby.CastOff(how, id));
        return r.Until(() => r.Here.TrueForAll(c => c.Story.Running || c.Story.Done), 60, "The story does not run everywhere");
    }

    /// <summary>A crew with a save game; slot 0 is host and pilot, nobody does anything by themself.</summary>
    public static Round Deck(int n, string stage = "free/")
    {
        var r = Gather(n, [.. Enumerable.Range(0, n).Select(i => new Player { Style = Style.Hand, Storage = i == 0 ? Solo(stage) : null })]);
        r.SetSail(CastOff.Solo);
        r.Run(3);
        return r;
    }

    // ---------- Doing something by hand ----------

    public static void Press(this Mate c, string action) => c.C.Run(() => c.G.Input.Press(action));

    /// <summary>Holds these actions from now on, and no others.</summary>
    public static void Hold(this Mate c, params (string Action, double Value)[] keys) => c.Hand.Keys = keys.ToDictionary(k => k.Action, k => k.Value);

    public static void Hold(this Mate c, string action) => c.Hold((action, 1));

    public static string Seats(this Round r) => string.Join(' ', r.Here.Select(c => c.Crew.My.Station.ToString().ToLowerInvariant()));

    public static Heads Heads(this Mate c) => (Heads)c.Crew.Heads;
    public static Core.Game.Eva Eva(this Mate c) => c.C.Bench.Eva;
    public static T Part<T>(this Mate c, string name) where T : class => c.G.Get<T>(name)!;

    public static bool Flown(this Round r, Mate c) =>
        r.Until(() => r.Here.TrueForAll(x => x.Crew.Session.Roster.Pilot == c.Crew.Me) && c.Crew.Pilot, 6, $"{c.Describe()} does not get the seat");

    /// <summary>Has this player read that, as a note or a title?</summary>
    public static bool Read(this Mate c, string text)
    {
        foreach (var call in c.C.Bench.UiCalls)
        {
            if (call.Name is not ("notify" or "title") || call.Data is not JsonArray words) continue;
            for (var i = 0; i < 2; i++) if (words[i] is JsonValue v && v.TryGetValue<string>(out var word) && word.Contains(text)) return true;
        }
        return false;
    }

    /// <summary>The last notes, for messages.</summary>
    public static string Notes(this Mate c) =>
        string.Join(" / ", c.C.Bench.UiCalls.Where(x => x.Name == "notify").TakeLast(4).Select(x => x.Data![0]!.GetValue<string>()));

    public static void Forget(this Mate c) => c.C.Bench.UiCalls.Clear();

    /// <summary>Puts the pilot's ship somewhere in free flight.</summary>
    public static void Put(this Round r, string body, double alt, double lat = 5)
    {
        var c = r.Pilot!;
        c.C.Run(() =>
        {
            if (c.G.World.Ref.Id != body) c.G.SetRef(body);
            c.G.World.Update(0);
            c.Part<Flight>("flight").Place(new DVec3(Math.Cos(lat / 57.3), Math.Sin(lat / 57.3), 0.2).Normalized(), alt);
        });
    }

    /// <summary>The automatic lands the pilot's ship right here.</summary>
    public static void Land(this Round r, double limit = 90)
    {
        var c = r.Pilot!;
        c.C.Run(() => c.Part<Flight>("flight").StartAuto(null));
        r.Until(() => r.Here.TrueForAll(x => x.G.Ship.Landed), limit, "does not land");
    }

    /// <summary>Everybody looks for the head that sees the place, and brings it into the middle.</summary>
    public static bool Onto(this Round r, IReadOnlyList<Mate> all, Func<Mate, DVec3> place, double limit = 9)
    {
        foreach (var c in all) c.Hand.Look = () => place(c);
        return r.Until(() =>
        {
            var ok = true;
            foreach (var c in all)
            {
                var head = c.Heads().Seer(place(c));
                if (head is { } h && h != c.Heads().Head) c.Press("seat" + (2 + (int)h));
                ok &= head is not null && c.Heads().Head == head && c.Hand.Off < 0.04;
            }
            return ok;
        }, limit, "nobody gets the target into the middle");
    }

    public static double Degrees(double radians) => radians * 180 / Math.PI;

    // ---------- Things that happen ----------

    /// <summary>Somebody who is neither host nor pilot, if there is one.</summary>
    public static Mate Passenger(this Round r) => r.Here.Find(c => !c.Crew.Host && !c.Crew.Pilot) ?? r.Here.Find(c => !c.Crew.Host)!;

    public static bool Flying(this Round r) => r.Pilot is { } p && p.G.Mode == "flight" && !p.G.Ship.Landed;

    /// <summary>The pilot starts their game again, without the game having said goodbye.</summary>
    public static void Reload(this Round r)
    {
        var c = r.Pilot!;
        r.Drop(c, Going.Cut);
        r.Plan.Add((r.T + 4, () => r.Late(c.Again() with { Style = Style.Normal })));
    }

    /// <summary>
    /// Hostile from now on: change gets a copy of what this player sends and returns what is sent instead.
    /// </summary>
    public static void Turn(this Mate c, Func<JsonObject, JsonObject> change) => c.C.Link.Forge = p => change((JsonObject)p.DeepClone());

    // ---------- What everybody hears ----------

    /// <summary>
    /// No line about somebody who is not here, every line of the crew that replaces another one once, personal ones only at whom they are for
    /// (voices() in tests/crewsim.mjs, CREW.md 13.5).
    /// </summary>
    public static void Voices(this Round r, string choice)
    {
        var there = r.All.Select(c => c.Who).ToHashSet();
        var crew = Lines.OfCrew.Select(l => l.Id).ToHashSet();
        string[] other = choice == "answer" ? ["m10_b"] : ["m10_a", "m9_a1"];
        // A crew that disagrees may end otherwise than the wish of the first.
        var split = r.O.Choices.Count > 0;
        var once = Lines.OfCrew.Select(l => l.For).OfType<string>().Distinct().Where(id => (split || !other.Contains(id)) && id != "m8_06").ToList();
        var whole = r.O.From is null && r.O.Until is null;
        string[] shared = ["m8_r2", "m8_k2", "m8_s2", "m8_05"];
        foreach (var c in r.All)
        {
            var p = c.Describe();
            if (c.Who != Who.Mika && !c.Crew.Book.Shared.Contains("m8_05") && c.G.Get<Logbook>("log")!.Has("pers_johanna_brief"))
                r.Bad("lines", $"{p} has Johanna's letter in the logbook, Mika has kept it");
            foreach (var s in c.Watch.Spoken)
            {
                var about = crew.Contains(s.Id) ? PersonOf(s.Id) : null;
                if (about is not null && !there.Contains(about)) r.Bad("lines", $"{p} hears {s.Id}, {about} is not on board");
                if (about is not null && Watch.Private.Contains(s.Id) && c.Who != about && !shared.Contains(s.Id)) r.Bad("lines", $"{p} hears the personal line {s.Id}");
                if (s.Base is "m8_04" or "m8_06" && c.Who != Who.Mika) r.Bad("lines", $"{p} hears {s.Id}, that is only for Mika");
                // An own calculation, not Radio.Pick: that is what shall be checked.
                var want = Lines.OfCrew.FirstOrDefault(l => l.For == s.Base && (l.To is null || l.To == c.Who) && l.Not != c.Who)
                    ?? Lines.FindCrew(s.Base) ?? Lines.Find(s.Base);
                var text = c.Player.Lang == Lang.En ? want?.Text.En : want?.Text.De;
                if (s.Text is null) r.Bad("lines", $"{p}: event say without text ({s.Id})");
                else if (want is not null && s.Text != text) r.Bad("lines", $"{p}: {s.Id} in the wrong wording");
            }
            foreach (var id in once)
            {
                var n = c.Watch.Spoken.Count(s => s.Base == id);
                if (n > 1 || (whole && n == 0)) r.Bad("lines", $"{p}: {id} {n} times");
            }
        }
    }

    [GeneratedRegex(@"_([rks])\d?$")]
    private static partial Regex PersonPattern();

    private static Who? PersonOf(string id) => PersonPattern().Match(id).Groups[1].Value switch
    {
        "r" => Who.Robin,
        "k" => Who.Kim,
        "s" => Who.Sascha,
        _ => null,
    };
}
