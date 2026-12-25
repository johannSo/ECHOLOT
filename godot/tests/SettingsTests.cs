using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Game;

namespace Echolot.Tests;

public class SettingsTests
{
    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[1,2]")]
    [InlineData("null")]
    [InlineData("""{"quality":"ultra","fov":"weit","master":-3,"grain":7,"resolution":null}""")]
    [InlineData("""{"quality":"hoch","quality":"niedrig"}""")]
    public void Settings_BrokenFile_GivesDefaults(string text)
    {
        var storage = new MemoryStorage();
        storage.Set(Settings.Key, text);
        var s = Settings.Load(storage);
        Assert.Equal("mittel", s.Quality);
        Assert.Equal(62, s.Fov);
        Assert.Equal(0.9, s.Master);
        Assert.Equal(1, s.Resolution);
        Assert.True(s.Grain);
    }

    [Fact]
    public void Settings_KeepGoodFieldsBesideBrokenOnes()
    {
        var storage = new MemoryStorage();
        storage.Set(Settings.Key, """{"quality":"niedrig","fov":true,"invertY":true}""");
        var s = Settings.Load(storage);
        Assert.Equal(("niedrig", 62.0, true), (s.Quality, s.Fov, s.InvertY));
    }

    [Fact]
    public void Settings_OfTheMouse_ReachTheInput()
    {
        var storage = new MemoryStorage();
        storage.Set(Settings.Key, """{"sensitivity":2.5,"invertY":true}""");
        var g = new GameCore(storage, 1);
        Assert.Equal((2.5, true), (g.Input.Sensitivity, g.Input.InvertY));
    }

    [Fact]
    public void Files_AreReplacedWhole()
    {
        var dir = Directory.CreateTempSubdirectory("echolot-test-").FullName;
        try
        {
            var storage = new FileStorage(dir);
            Assert.Null(SaveGame.Load(storage));
            Assert.True(new Settings { Quality = "hoch", Fov = 75.5 }.Store(storage));
            Assert.Equal(("hoch", 75.5), (Settings.Load(storage).Quality, Settings.Load(storage).Fov));
            Assert.True(SaveGame.Store(storage, new JsonObject { ["step"] = "m1" }));
            Assert.True(SaveGame.Store(storage, new JsonObject { ["step"] = "m2" }));
            Assert.Equal("m2", (string?)SaveGame.Load(storage)!["step"]);
            Assert.DoesNotContain(Directory.GetFiles(dir), f => f.EndsWith(".tmp"));
            SaveGame.Clear(storage);
            Assert.Null(SaveGame.Load(storage));
            Assert.False(new Settings().Store(new FileStorage("/proc/echolot")));
            Assert.False(Settings.StoreLanguage(new FileStorage("/proc/echolot")));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Events_HandlersMayUnsubscribeWhileRunning()
    {
        var events = new Events();
        var seen = new List<string>();
        Action off = null!;
        off = events.On("x", _ => { seen.Add("a"); off(); });
        events.On("x", _ => seen.Add("b"));
        events.Once("x", _ => seen.Add("once"));
        events.Emit("x");
        events.Emit("x");
        Assert.Equal(["a", "b", "once", "b"], seen);
    }
}
