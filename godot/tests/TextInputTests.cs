using Echolot.Core;
using Echolot.Core.Ui;

namespace Echolot.Tests;

public class TextInputTests
{
    [Fact]
    public void Writing()
    {
        var t = new TextInput("", 6);
        var changes = 0;
        t.Changed += () => changes++;
        t.Insert("Ada");
        t.Insert("\n\t");
        Assert.Equal(("Ada", 3, 1), (t.Text, t.Caret, changes));
        Assert.True(t.Move(-2));
        t.Insert("é");
        Assert.Equal(("Aéda", 2), (t.Text, t.Caret));
        t.Rub();
        t.Delete();
        Assert.Equal(("Aa", 1), (t.Text, t.Caret));
        t.Move(9);
        t.Insert("👩‍🚀bcdef");
        Assert.Equal("Aa👩‍🚀bcd", t.Text);
        t.Move(-3);
        Assert.Equal("Aa👩‍🚀", t.BeforeCaret);
        t.Rub();
        Assert.Equal("Aabcd", t.Text);
        t.Move(-99);
        Assert.False(t.Move(-1));
        t.Rub();
        Assert.Equal("Aabcd", t.Text);
    }

    [Fact]
    public void CleaningAPastedLink()
    {
        var t = new TextInput("", 5, x => x.Contains('=') ? x[(x.IndexOf('=') + 1)..].ToUpperInvariant() : x.ToUpperInvariant());
        t.Insert("http://192.168.1.20:4280/#crew=ab3cd");
        Assert.Equal(("AB3CD", 5), (t.Text, t.Caret));
        t.Insert("x");
        Assert.Equal("AB3CD", t.Text);
    }

    [Fact]
    public void TurningLetters_WithTheGamepad()
    {
        var t = new TextInput("", 3, alphabet: "ABC");
        t.Turn(1);
        Assert.Equal("", t.Text);
        t.Dial(true);
        t.Turn(1);
        t.Turn(1);
        Assert.Equal("B", t.Text);
        t.Move(1);
        t.Turn(-1);
        t.Move(1);
        t.Turn(1);
        Assert.Equal("BCA", t.Text);
        Assert.False(t.Move(1));
        t.Turn(-1);
        Assert.Equal("BCC", t.Text);
        t.Dial(false);
        Assert.Equal("BCC", t.Text);
        // Without an alphabet there is nothing to turn.
        var name = new TextInput("Ada", 9);
        name.Dial(true);
        Assert.False(name.Dialing);
    }

    [Fact]
    public void Relay_IsKept_AndHasItsLine()
    {
        var storage = new MemoryStorage();
        var s = new Settings();
        s.Store(storage);
        Assert.DoesNotContain("relay", storage.Get(Settings.Key));
        var row = Assert.IsType<TextRow>(SettingsPage.Together(s, () => s.Store(storage)).Rows[0]);
        row.Input.Insert(" wss://relay.example.com/__crew ");
        Assert.Equal("wss://relay.example.com/__crew", Settings.Load(storage).Relay);
        storage.Set(Settings.Key, $$"""{"relay":"{{new string('x', 300)}}"}""");
        Assert.Equal("", Settings.Load(storage).Relay);
    }
}
