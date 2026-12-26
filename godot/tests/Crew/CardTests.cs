using System.Text.Json;
using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Tests.Crew;

public class CardTests
{
    private static CoopFile Journey(string id, double at, double playTime) => new(id, at, "", new SaveFile
    {
        Step = "m3", Title = "x", Flags = [], Jd = 2461000, PlayTime = playTime, Ship = new SavedShip("moon", new DVec3(1e7, 0, 0), DQuat.Identity, 1, 1, false, false),
        Crew = new CrewSave { Names = { [Who.Mika] = id[..3] } },
    });

    private static string Ids(CoopSaves saves) => string.Join(",", saves.All().Select(f => f.Id));

    /// <summary>"mehrere Reisen mit verschiedenen Mannschaften" in tests/crewunit.mjs.</summary>
    [Fact]
    public void CoopSaves_KeepJourneysWithSeveralCrews()
    {
        var storage = new MemoryStorage();
        var saves = new CoopSaves(storage);
        void Put(string id, double at, double playTime) => Assert.True(saves.Store(Journey(id, at, playTime)));
        Assert.Equal("", Ids(saves));
        Put("aaaaaaaa", 1, 9000);
        Put("bbbbbbbb", 2, 60);
        Assert.Equal("bbbbbbbb,aaaaaaaa", Ids(saves));
        Put("aaaaaaaa", 3, 9100);
        Assert.Equal("aaaaaaaa,bbbbbbbb", Ids(saves));
        Put("cccccccc", 4, 500);
        Put("dddddddd", 5, 600);
        Put("eeeeeeee", 6, 700);
        // The shortest one goes first.
        Assert.Equal("eeeeeeee,dddddddd,cccccccc,aaaaaaaa", Ids(saves));
        Assert.Equal(9100, saves.Load("aaaaaaaa")!.Save.PlayTime);
        Assert.Equal("aaa", saves.Load("aaaaaaaa")!.Save.Crew!.Names[Who.Mika]);
        Assert.Equal("eeeeeeee", saves.Load()!.Id);
        Assert.Null(saves.Load("zzzzzzzz"));
        storage.Set(CoopSaves.OthersKey, "{\"x\":");
        Assert.Equal("eeeeeeee", Ids(saves));
        var newest = storage.Get(CoopSaves.NewestKey)!;
        string With(string id) => newest.Replace("eeeeeeee", id);
        storage.Set(CoopSaves.OthersKey, $"[5,null,{With("ffffffff")},{With("../x")},{{\"v\":1,\"v\":1}},{{\"v\":1,\"id\":\"\\ud800\"}}]");
        Assert.Equal("eeeeeeee,ffffffff", Ids(saves));
    }

    /// <summary>The file of the browser version can be read and is written in the same form.</summary>
    [Fact]
    public void CoopSaves_HaveTheFormOfTheWeb()
    {
        var text = """
            {"v":1,"id":"abcd2345","at":1700000000000,"key":"k","save":{"v":1,"step":"m8","stage":"brief","title":"Stille","date":"","done":false,
            "flags":{"x":1.5},"log":["a"],"scanned":[],"heard":[],"jd":2461000.5,"playTime":12.25,"receiver":true,
            "ship":{"ref":"moon","pos":[10000000,0,0],"quat":[0,0,0,1],"fuel":1,"gear":1,"landed":false,"lights":false},
            "crew":{"who":"robin","names":{"mika":"Lea","robin":"Jo"},"hands":{"robin":"listen"},"shared":["m8_05","m8_k2"]}}}
            """.ReplaceLineEndings("");
        var storage = new MemoryStorage();
        storage.Set(CoopSaves.NewestKey, text);
        var saves = new CoopSaves(storage);
        var file = saves.Load()!;
        Assert.Equal(Who.Robin, file.Save.Crew!.Who);
        Assert.Equal(["m8_05", "m8_k2"], file.Save.Crew.Shared);
        Assert.True(saves.Store(file));
        Assert.Equal(text, storage.Get(CoopSaves.NewestKey));
        // Hostile content: names are cleaned, unknown answers and letters left out.
        storage.Set(CoopSaves.NewestKey, text.Replace("\"Lea\"", "\"\\u202eL\\u0007ea  x\"").Replace("listen", "both")
            .Replace("m8_k2", "m8_xx").Replace("\"who\":\"robin\"", "\"who\":7"));
        var crew = saves.Load()!.Save.Crew!;
        Assert.Equal("Lea x", crew.Names[Who.Mika]);
        Assert.Empty(crew.Hands);
        Assert.Equal(["m8_05"], crew.Shared);
        Assert.Null(crew.Who);
    }

    private sealed class Full : IStorage
    {
        public Dictionary<string, string> Values { get; } = [];
        public bool Refuses { get; set; }
        public string? Get(string key) => Values.GetValueOrDefault(key);
        public void Set(string key, string value) => Values[key] = Refuses ? throw new IOException("full") : value;
        public void Remove(string key) => Values.Remove(key);
    }

    [Fact]
    public void CoopSaves_StayInMemoryIfNothingCanBeWritten()
    {
        var saves = new CoopSaves(new Full { Refuses = true });
        Assert.False(saves.CanStore);
        Assert.False(saves.Store(Journey("aaaaaaaa", 1, 10)));
        Assert.Equal("aaaaaaaa", Ids(saves));
        // The disk is full later only.
        var disk = new Full();
        saves = new CoopSaves(disk);
        Assert.True(saves.Store(Journey("aaaaaaaa", 1, 10)));
        disk.Refuses = true;
        Assert.False(saves.Store(Journey("bbbbbbbb", 2, 10)));
        Assert.Equal("bbbbbbbb,aaaaaaaa", Ids(saves));
        disk.Refuses = false;
        Assert.True(saves.Store(Journey("bbbbbbbb", 3, 10)));
        Assert.Equal("bbbbbbbb,aaaaaaaa", Ids(saves));
    }

    [Fact]
    public void SoloCopy_LeavesTheOriginal()
    {
        var storage = new MemoryStorage();
        var saves = new CoopSaves(storage);
        Assert.Null(saves.SoloCopy());
        Journey("aaaaaaaa", 1, 10).Save.Store(storage);
        var before = storage.Get(SaveGame.Key);
        var copy = saves.SoloCopy()!;
        copy.Flags["x"] = 1;
        Assert.Equal(before, storage.Get(SaveGame.Key));
        storage.Set(SaveGame.Key, before!.Replace("\"m3\"", "\"m99\""));
        Assert.Null(saves.SoloCopy());
        storage.Set(SaveGame.Key, "{\"v\":1,\"v\":1}");
        Assert.Null(saves.SoloCopy());
    }

    [Fact]
    public void NewId_IsUsable()
    {
        var ids = Enumerable.Range(0, 200).Select(_ => Cards.NewId()).ToHashSet();
        Assert.Equal(200, ids.Count);
        Assert.All(ids, id => Assert.Matches("^[a-z2-7]{8}$", id));
    }

    /// <summary>Game that stands at a saved state of the solo story, without playing on.</summary>
    private static StoryBench GameAt(JsonElement save, params string[] without)
    {
        var b = new StoryBench(without: without);
        b.Story.Flags.Clear();
        foreach (var (name, value) in save.GetProperty("flags").Node()!.AsObject()) b.Story.Flags[name] = value?.DeepClone();
        b.G.Get<Logbook>("log")!.Restore([.. save.Items("log").Select(e => e.GetString()!)]);
        foreach (var e in save.Items("scanned")) b.Scan.Done.Add(e.GetString()!);
        foreach (var e in save.Items("heard")) b.Story.Radio.Heard.Add(e.GetString()!);
        b.Story.PlayTime = save.D("playTime");
        return b;
    }

    /// <summary>The recording has no systems of the action either.</summary>
    private static readonly string[] NoAction = ["machines", "posts", "ice", "jolts", "storm"];

    private static double Exact(string at) => 1e-14;

    /// <summary>
    /// "Zustandskarte eines echten Spielstands" in tests/crewunit.mjs, with a save game of every stage of the solo story: the same
    /// card, the same save game made of it, and the same state after a player of the stage before has taken it over.
    /// </summary>
    [Fact]
    public void Card_OfRealSaveGamesMatchesWeb()
    {
        var saves = Golden.Load("story-normal-answer-de").GetProperty("runs")[0].GetProperty("saves");
        JsonElement? before = null;
        int n = 0, largest = 0;
        foreach (var e in CrewGolden.Part("cards").EnumerateArray())
        {
            var what = e.S("stage");
            var saved = saves[e.GetProperty("index").GetInt32()][2];
            var text = Wire.EncodeCard(Cards.Read(GameAt(saved, NoAction).G, "abcd2345"));
            Assert.True(e.S("card") == text, $"{what}: {text} instead of {e.S("card")}");
            largest = Math.Max(largest, Convert.FromBase64String(text).Length);
            var card = Wire.DecodeCard(text)!;
            var ship = saved.GetProperty("ship");
            var made = Cards.SaveOf(card, new StagePacket { No = 3, I = 2, J = 0, Jd = saved.D("jd") },
                new ShipPacket { Ref = ship.S("ref"), Pos = ship.V("pos"), Quat = ship.Q("quat"), Fuel = 1, Gear = 1, Landed = true });
            CrewJson.Same(e.GetProperty("save").Node(), made.ToJson(), Exact, what);
            NothingLost(saved, made, what);
            if (before is { } previous)
            {
                var b = GameAt(previous, NoAction);
                Cards.Apply(b.G, card);
                CrewJson.Same(e.GetProperty("applied").Node(), new JsonObject
                {
                    ["flags"] = b.Story.Flags.DeepClone(), ["log"] = CrewJson.Of(b.G.Get<Logbook>("log")!.List), ["scanned"] = CrewJson.Of(b.Scan.Done.ToArray()),
                    ["heard"] = CrewJson.Of(b.Story.Radio.Heard.ToArray()), ["playTime"] = b.Story.PlayTime,
                }, Exact, what);
            }
            before = saved;
            n++;
        }
        Assert.Equal(39, n);
        Assert.InRange(largest, 100, Wire.CardBytes);
    }

    private static void NothingLost(JsonElement saved, SaveFile made, string what)
    {
        string[] Lost(string list, IEnumerable<string> have) => [.. saved.Items(list).Select(e => e.GetString()!).Except(have)];
        // The letter only stands in the log of the crew once it was shared.
        Assert.All(Lost("log", made.Log), i => Assert.Equal(Cards.Letter, i));
        Assert.DoesNotContain(Cards.Letter, made.Log);
        Assert.Empty(Lost("scanned", made.Scanned));
        Assert.Empty(Lost("heard", made.Heard));
        foreach (var flag in saved.GetProperty("flags").EnumerateObject())
        {
            if (flag.Name is "machines" or "posts" or "props")
            {
                foreach (var thing in flag.Value.EnumerateObject()) Assert.True(made.Flags[flag.Name]?[thing.Name] is JsonObject, $"{what}: {flag.Name}.{thing.Name}");
            }
            else if (flag.Name != "storm" && Wire.Truthy(flag.Value.Node())) Assert.True(Wire.Truthy(made.Flags[flag.Name]), $"{what}: {flag.Name}");
        }
    }

    /// <summary>What is known here already stays the same object, and what the host no longer has goes away.</summary>
    [Fact]
    public void Card_KeepsWhatStands()
    {
        var b = new StoryBench(without: NoAction);
        var flags = b.Story.Flags;
        flags["posts"] = new JsonObject
        {
            ["moon"] = new JsonObject { ["body"] = "moon", ["k"] = "antenne", ["lat"] = 1.00000001, ["lon"] = 2.0, ["h"] = 0.5 },
            ["io"] = new JsonObject { ["body"] = "io", ["k"] = "posten", ["lat"] = 1.0, ["lon"] = 2.0, ["h"] = 0.5 },
        };
        flags["machines"] = new JsonObject { ["mars"] = new JsonObject { ["body"] = "mars", ["lat"] = 1.0, ["lon"] = 2.0, ["struck"] = 2.0, ["home"] = new JsonArray(3.0, 4.0) } };
        flags["ring_ok"] = 5.0;
        flags["voices"] = 3.0;
        flags["unknown"] = "x";
        flags["silent"] = 1.0;
        var moon = flags["posts"]!["moon"];
        var card = new Card
        {
            Id = "abcd2345",
            Posts = { ["moon"] = new CardPost(0) { Lat = 1, Lon = 2, H = 0.5 }, ["mars"] = new CardPost(1) },
            Machines = { ["mars"] = new CardMachine(1.5, 2.5, 0.5, 3, true, false) },
            Flags = { ["ring_ok"] = 2.0, ["done_m0"] = 1.0, ["branch"] = "listen" },
        };
        var book = new CrewSave { Who = Who.Kim, Names = { [Who.Mika] = "A" }, Shared = { "m8_05" } };
        Cards.Apply(b.G, card with { Crew = new CrewSave { Names = { [Who.Mika] = "B", [Who.Robin] = "C" }, Hands = { [Who.Robin] = "answer" }, Shared = { "m8_05", "m8_k2" } } }, book);
        Assert.Same(moon, flags["posts"]!["moon"]);
        Assert.False(flags["posts"]!.AsObject().ContainsKey("io"));
        Assert.Equal("{\"body\":\"mars\",\"k\":\"posten\"}", JsJson.Write(flags["posts"]!["mars"]));
        var machine = flags["machines"]!["mars"]!;
        Assert.Equal((1.5, 3.0, 2.0, 3.0, true, false),
            ((double)machine["lat"]!, (double)machine["hits"]!, (double)machine["struck"]!, (double)machine["home"]![0]!, (bool)machine["off"]!, (bool)machine["battery"]!));
        Assert.Equal((5.0, "listen", true, "x"), ((double)flags["ring_ok"]!, (string)flags["branch"]!, (bool)flags["done_m0"]!, (string)flags["unknown"]!));
        Assert.False(flags.ContainsKey("voices"));
        Assert.False(flags.ContainsKey("silent"));
        Assert.Equal((Who.Kim, "B", "C", "answer"), (book.Who!.Value, book.Names[Who.Mika], book.Names[Who.Robin], book.Hands[Who.Robin]));
        Assert.Equal(["m8_05", "m8_k2"], book.Shared);
    }

    /// <summary>A machine that the card brings and that is not known here yet stands there afterwards.</summary>
    [Fact]
    public void Card_BringsMachines()
    {
        var b = new StoryBench();
        Cards.Apply(b.G, new Card { Id = "abcd2345", Machines = { ["mars"] = new CardMachine(1.5, 2.5, 0.5, 3, true, true) } });
        var machine = b.G.Get<IMachines>("machines")!.Get("mars");
        Assert.True(machine is Prospector { Off: true, Hits: 3 });
        Cards.Apply(b.G, new Card { Id = "abcd2345", Machines = { ["mars"] = new CardMachine(1.5, 2.5, 0.5, 3, true, true) } });
        Assert.Same(machine, b.G.Get<IMachines>("machines")!.Get("mars"));
    }
}
