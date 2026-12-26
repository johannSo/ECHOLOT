using System.Text.Json;
using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Crew;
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
        const string text = """
            {"v":1,"id":"abcd2345","at":1700000000000,"key":"k","save":{"v":1,"step":"m8","stage":"brief","title":"Stille","date":"","done":false,"flags":{"x":1.5},"log":["a"],"scanned":[],"heard":[],"jd":2461000.5,"playTime":12.25,"receiver":true,"ship":{"ref":"moon","pos":[10000000,0,0],"quat":[0,0,0,1],"fuel":1,"gear":1,"landed":false,"lights":false},"crew":{"who":"robin","names":{"mika":"Lea","robin":"Jo"},"hands":{"robin":"listen"},"shared":["m8_05","m8_k2"]}}}
            """;
        var storage = new MemoryStorage();
        storage.Set(CoopSaves.NewestKey, text);
        var saves = new CoopSaves(storage);
        var file = saves.Load()!;
        Assert.Equal(Who.Robin, file.Save.Crew!.Who);
        Assert.Equal(["m8_05", "m8_k2"], file.Save.Crew.Shared);
        Assert.True(saves.Store(file));
        Assert.Equal(text, storage.Get(CoopSaves.NewestKey));
        // Hostile content: names are cleaned, unknown answers and letters left out.
        storage.Set(CoopSaves.NewestKey, text.Replace("\"Lea\"", "\"\\u202eL\\u0007ea  x\"").Replace("listen", "both").Replace("m8_k2", "m8_xx").Replace("\"who\":\"robin\"", "\"who\":7"));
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
}
