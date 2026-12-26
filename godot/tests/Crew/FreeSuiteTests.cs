using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Xunit.Abstractions;
using static Echolot.Tests.Crew.Suites;

namespace Echolot.Tests.Crew;

/// <summary>Third part of the suite "faelle" of tests/crewsim.mjs: free exploring, who comes and who goes (CREW.md 7, 9).</summary>
[Trait("Suite", "faelle")]
[Trait("Category", "Long")]
public sealed class FreeSuiteTests(ITestOutputHelper output)
{
    private static readonly Player Silent = new() { Style = Style.Stumm };

    // ---------- Who comes ----------

    [Fact]
    public void Guest_keeps_the_own_journey_with_another_crew()
    {
        var save = JsonNode.Parse(Round.SaveAt("m8/brief", "answer"))!.AsObject();
        save["crew"] = new JsonObject
        {
            ["who"] = "kim", ["names"] = new JsonObject { ["mika"] = "Tom", ["kim"] = "Gast" }, ["hands"] = new JsonObject(), ["shared"] = new JsonArray(),
        };
        var storage = new MemoryStorage();
        storage.Set(CoopSaves.NewestKey, new JsonObject { ["v"] = 1, ["id"] = "aaaabbbb", ["at"] = 1, ["key"] = "x", ["save"] = save }.ToJsonString());
        var r = Gather(2);
        r.SetSail();
        r.Run(20);
        var c = r.Late(new Player { Name = "Gast", Who = Who.Kim, Storage = storage });
        r.Run(30);
        var files = new CoopSaves(storage).All();
        r.Must(files.Count == 2 && files.FirstOrDefault(f => f.Id == "aaaabbbb")?.Save.Step == "m8", "saved: " + string.Join(", ", files.Select(f => $"{f.Id} {f.Save.Step}")));
        var journeys = c.Crew.Lobby.Journeys();
        r.Must(
            journeys.Count == 2 && journeys[1].Id == "aaaabbbb" && journeys[1].Names.Contains("Tom"),
            "the lobby does not offer it: " + string.Join(" | ", journeys.Select(j => $"{j.Id} {string.Join(' ', j.Names)}")));
        r.Drop(c);
        r.Close(output);

        // And casts off with it.
        var t = Gather(2, new Player { Storage = storage });
        t.SetSail(CastOff.Crew, "aaaabbbb");
        t.Must(
            t.Here.TrueForAll(x => x.Story.Step == "m8") && t.Host!.C.Session.Id == "aaaabbbb",
            "casts off with the wrong journey: " + string.Join(' ', t.Here.Select(x => x.Story.Step)));
        t.Close(output);
    }

    [Fact]
    public void Guest_knocks_while_the_host_sleeps()
    {
        var r = Gather(2);
        r.SetSail();
        r.Run(5);
        var h = r.Host!;
        h.Frozen = true;
        r.Run(1);
        var c = r.Add(new Player { Name = "Gast", Who = Who.Kim });
        r.Run(13);
        r.Must(c.Crew.Lobby.Refused == Refusal.Asleep, "reads " + c.Crew.Lobby.Refused);
        h.Frozen = false;
        r.Until(() => !c.Crew.Lobby.Waiting, 15, "the guest does not come aboard afterwards");
        r.Must(c.Crew.Lobby.Refused is null, "reads afterwards " + c.Crew.Lobby.Refused);
        r.Close(output);
    }

    [Fact]
    public void Whoever_was_removed_stays_outside_after_a_change_of_host()
    {
        var r = Gather(4);
        r.SetSail();
        r.Run(10);
        var (h, k) = (r.Host!, r.Here[3]);
        h.C.Run(() => h.Crew.Lobby.Kick(k.Crew.Me));
        r.Run(15);
        r.Must(k.C.Session.Out, "still there");
        r.Drop(k, Going.Close);
        var a = r.Add(new Player { Who = Who.Sascha, Name = k.Player.Name, Key = k.Key, Storage = k.C.Storage });
        r.Run(12);
        r.Must(a.Crew.Lobby is { Waiting: true, Refused: Refusal.Removed }, $"at the old host: {a.Crew.Lobby.Refused}");
        r.Drop(h);
        r.Run(25);
        r.Must(a.Crew.Lobby is { Waiting: true, Refused: Refusal.Removed }, $"at the new host: waits {a.Crew.Lobby.Waiting}, {a.Crew.Lobby.Refused}");
        r.Drop(a);
        r.Close(output);
    }

    /// <summary>In the middle of nowhere above the moon, where LOT has nothing to say.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Somebody_goes_and_the_others_hear_it_once(bool host)
    {
        var r = Gather(3, Silent with { Storage = Solo("free/") }, Silent, Silent);
        r.SetSail(CastOff.Solo);
        r.Run(30);
        var c = host ? r.Host! : r.Passenger();
        var rest = r.Here.FindAll(x => x != c);
        var before = rest.ConvertAll(x => x.Watch.Spoken.Count);
        r.Drop(c);
        r.Run(45);
        Once("bark_c_leave", "that somebody goes");
        r.Late(c.Again());
        r.Run(40);
        Once("bark_c_back", "that somebody is back");
        r.Close(output);

        void Once(string id, string what)
        {
            for (var i = 0; i < rest.Count; i++)
            {
                var n = rest[i].Watch.Spoken.Skip(before[i]).Count(s => s.Id == id);
                r.Must(n == 1, $"{rest[i].Describe()} hears {n} times {what}");
            }
        }
    }

    [Fact]
    public void Host_flies_off_alone_while_cut_off_and_sits_in_the_same_ship_again_afterwards()
    {
        var r = Gather(3, new Player { Storage = Solo("m7/anflug") }, Silent, Silent);
        r.SetSail(CastOff.Solo);
        r.Run(2);
        var c = r.Host!;
        var alone = false;
        r.Cut(c, 26);
        for (var i = 0; i < 26; i++)
        {
            r.Run(1);
            alone |= c.G.Mode == "cruise";
        }
        r.Must(alone, "they did not fly off while cut off, the case did not come up");
        r.Run(9);
        r.Must(r.Pilot is not null && r.Pilot != c, "they still sit at the controls");
        r.Must(r.Pilot is { } p && At(c) == At(p), $"9 s after coming back: they are at {At(c)}, the pilot at {(r.Pilot is { } q ? At(q) : "-")}");
        r.Close(output);

        static string At(Mate x) => $"{x.G.Mode}/{x.G.World.Ref.Id}";
    }

    // ---------- Free exploring ----------

    [Fact]
    public void Everybody_has_a_suggestion_of_their_own_and_missed_finds_come_on_the_way()
    {
        var r = Deck(3);
        var (a, b, c) = (r.Here[0], r.Here[1], r.Here[2]);
        r.Run(4);
        r.Must(b.It().Has("vorschlag") && c.It().Has("vorschlag"), "no suggestion on F");
        a.Forget();
        r.Must(
            b.Offered() == "vorschlag" && c.Offered() == "vorschlag" && a.Offered() != "vorschlag",
            $"F: {a.Offered()} {b.Offered()} {c.Offered()}");
        r.Must(Label(b) != Label(c), "both see the same suggestion: " + Label(b));
        b.Hold("interact");
        r.Run(1.2);
        b.Hold();
        r.Run(2);
        r.Must(a.Read(b.Crew.My.Name), "the pilot does not see the suggestion: " + a.Notes());
        r.Run(25);
        r.Must(c.Offered() != "vorschlag", "the suggestion is still there after 25 s");
        a.C.Run(() => a.Part<Cruise>("cruise").Start(new TravelTarget("jupiter")));
        r.Until(() => r.Here.Exists(x => x.Crew.Finds.Current is not null), 60, "no missed find on the cruise");
        r.Run(5);
        r.Close(output);

        // Without the language of the player: only whether it is the same place.
        static string? Label(Mate x) => x.C.Run(() => x.It().Current?.Label());
    }

    [Fact]
    public void Landing_on_Callisto_with_the_prospector_at_the_same_place_for_all()
    {
        var r = Deck(3);
        var (a, b) = (r.Here[0], r.Here[1]);
        var at = new DVec3(1, 0.2, 0.3).Normalized();
        a.C.Run(() =>
        {
            a.G.SetRef("callisto");
            a.G.World.Update(0);
            a.Part<Flight>("flight").Place(at, 4000);
        });
        r.Until(() => a.G.SurfaceReady, 20, "no ground");
        a.C.Run(() =>
        {
            a.Part<Flight>("flight").Place(at, 9);
            a.G.Ship.Gear = a.G.Ship.GearTarget = 1;
        });
        a.Hold("down");
        r.Until(() => a.G.Ship.Landed, 30, "does not land");
        a.Hold();
        r.Until(() => r.Here.TrueForAll(c => c.G.Ship.Landed && Pos(c) is not null), 60, "not landed or no machine");
        r.Run(4);
        r.Must(r.Here.TrueForAll(Same), "the prospector stands differently: " + string.Join(' ', r.Here.Select(Off)));
        var d = r.Late(new Player { Who = Who.Sascha, Name = "Ann", Style = Style.Hand });
        r.Run(15);
        r.Must(Same(d), $"differently for the late one: {Off(d):F1}");
        b.C.Run(() => { _ = b.Eva().Exit(); });
        r.Until(() => b.Crew.My.Body is not null, 15, "does not step out");
        r.Run(12);
        r.Must(r.Here.TrueForAll(c => c.Story.Radio.Heard.Contains("free_b1")), "not everybody has heard free_b1");
        r.Close(output);

        static DVec3? Pos(Mate c) => c.Part<Machines>("machines").Get("callisto")?.Pos;
        double Off(Mate c) => Pos(c) is { } p && Pos(a) is { } q ? p.DistanceTo(q) : double.PositiveInfinity;
        bool Same(Mate c) => c.G.Ship.Landed && Off(c) < 1;
    }

    [Fact]
    public void Posts_of_a_member_late_player_taking_down_and_change_of_host()
    {
        var r = Gather(3, new Player { Storage = Solo("free/") });
        r.SetSail(CastOff.Solo);
        r.Run(5);
        var m = r.Passenger();
        Put(m, "io", 10);
        r.Run(3);
        r.Must(r.Here.TrueForAll(c => Has(c, "io")), "after 3 s it is there for " + Who("io"));
        r.Run(20);
        var n = r.Late(new Player { Name = "Ann", Who = Core.Crew.Who.Sascha, Style = Style.Stumm });
        r.Run(6);
        r.Must(!n.Crew.Fast, "the late one is still catching up in free exploring");
        r.Must(Has(n, "io"), "the late one does not know the post");

        // Two at the same time at the same place: one counts.
        var two = r.Here.FindAll(c => c != n);
        Put(two[0], "mars", 5);
        Put(two[1], "mars", -5);
        r.Run(4);
        r.Must(r.Here.Select(c => Lat(c, "mars")).Distinct().Count() == 1, "two places for one post: " + string.Join(' ', r.Here.Select(c => Lat(c, "mars"))));
        n.C.Run(() => n.Part<Posts>("posts").Take("io"));
        r.Run(3);
        r.Must(!r.Here.Exists(c => Has(c, "io")), "taken down, but still there for " + Who("io"));
        Put(m, "callisto", 12);
        r.Run(1);
        r.Drop(r.Host!);
        r.Run(30);
        r.Must(r.Here.TrueForAll(c => Has(c, "callisto") && !Has(c, "io")), $"after the change of host: callisto {Who("callisto")}, io {Who("io")}");
        Put(r.Here[0], "io", 11);
        r.Run(15);
        r.Must(r.Here.TrueForAll(c => Has(c, "io")), "put up again, but only there for " + Who("io"));
        r.Close(output);

        static double? Lat(Mate c, string id) => (c.Story.Flags["posts"] as JsonObject)?[id]?["lat"].Number();
        static bool Has(Mate c, string id) => Lat(c, id) is not null;
        string Who(string id) => string.Join(' ', r.Here.Where(c => Has(c, id)).Select(c => c.I));

        static void Put(Mate c, string id, double lat) => c.C.Run(() =>
        {
            if (c.Story.Flags["posts"] is not JsonObject posts) c.Story.Flags["posts"] = posts = [];
            posts[id] = new JsonObject { ["body"] = id, ["lat"] = lat, ["lon"] = 20.0, ["h"] = 0.0, ["k"] = "posten" };
            c.G.Events.Emit("post", new PostEvent(id, "placed", null));
            c.Story.Autosave();
        });
    }
}
