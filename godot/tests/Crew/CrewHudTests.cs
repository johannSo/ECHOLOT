using Echolot.Core.Crew;
using Echolot.Core.Game;

namespace Echolot.Tests.Crew;

/// <summary>What the crew sees in addition: offers, tasks, countdown, black picture, strip.</summary>
public sealed class CrewHudTests
{
    private static (Table T, CrewClient A, CrewHud Hud) Two()
    {
        var t = new Table(8).Start(2);
        return (t, t.All[0], (CrewHud)t.All[0].Crew.Ui);
    }

    private static void Key(CrewClient c, string code, bool down) => c.Run(() =>
    {
        if (down) c.G.Input.KeyDown(code);
        else c.G.Input.KeyUp(code);
    });

    [Fact]
    public void An_offer_is_taken_with_its_key_and_only_after_it_was_free()
    {
        var (t, a, hud) = Two();
        Key(a, "KeyF", true);
        GameTask<bool> offer = null!, second = null!;
        a.Run(() =>
        {
            offer = hud.Offer(new Offer("a", "Take it", "F", 5));
            second = hud.Offer(new Offer("b", "And this", "F", 60, 0.5));
        });
        t.Run(0.5);
        Assert.Equal("a", hud.Asking);
        Key(a, "KeyF", false);
        t.Run(0.2);
        Key(a, "KeyF", true);
        t.Run(0.1);
        Assert.True(offer.IsDone && offer.Value);
        Assert.Contains("interact", a.G.Input.Mute);
        // One at a time; this one wants to be held, and the key first has to be let go.
        Assert.Equal("b", hud.Asking);
        t.Run(1);
        Assert.False(second.IsDone);
        Key(a, "KeyF", false);
        t.Run(0.1);
        Key(a, "KeyF", true);
        t.Run(0.3);
        Assert.False(second.IsDone);
        t.Run(0.4);
        Assert.True(second.IsDone && second.Value);
        Key(a, "KeyF", false);
        t.Run(0.1);
        Assert.DoesNotContain("interact", a.G.Input.Mute);
    }

    [Fact]
    public void An_offer_runs_out_and_can_be_withdrawn()
    {
        var (t, a, hud) = Two();
        var offer = a.Run(() => hud.Offer(new Offer("a", "Take it", "K", 1)));
        t.Run(1.2);
        Assert.True(offer.IsDone && !offer.Value);
        Assert.Null(hud.Asking);
        offer = a.Run(() => hud.Offer(new Offer("a", "Take it", "K", 9)));
        var again = a.Run(() => hud.Offer(new Offer("a", "Take it now", "K", 9)));
        Assert.True(offer.IsDone && !offer.Value);
        a.Run(() => hud.Withdraw("a"));
        Assert.True(again.IsDone && !again.Value);
    }

    [Fact]
    public void Tasks_need_two_different_ones_and_drop_doubles()
    {
        var hud = Two().Hud;
        CrewTask Do(string text, bool done = false) => new(text + done, text, done);
        hud.Tasks([Do("mast"), Do("mast", true)]);
        Assert.Empty(hud.Jobs);
        hud.Tasks([Do("mast", true), Do("mast"), Do("fuel"), Do("core"), Do("belly")]);
        Assert.Equal(["mast", "fuel", "core"], hud.Jobs.Select(j => j.Text));
        Assert.DoesNotContain(hud.Jobs, j => j.Done);
        hud.Tasks([]);
        Assert.Empty(hud.Jobs);
    }

    [Fact]
    public void The_strip_shows_where_everybody_is()
    {
        var (t, a, hud) = Two();
        t.Run(1);
        Assert.Equal(2, hud.Shown);
        var pilot = hud.Rows.Single(r => r.Shown && r.Key == "1");
        Assert.Equal("Steuer", pilot.Word);
        Assert.Single(hud.Rows, r => r is { Shown: true, Me: true });
        t.Off(t.All[1]);
        t.Run(5);
        Assert.Contains(hud.Rows, r => r is { Shown: true, Gone: true, Word: "keine Verbindung" });
        a.Crew.Quiet = true;
        t.Run(0.3);
        Assert.Equal(0, hud.Shown);
    }

    [Fact]
    public void The_black_picture_goes_by_itself_or_with_a_key()
    {
        var (t, a, hud) = Two();
        a.Run(() => hud.Join(new JoinStep("sofar", ["Eins.", "Zwei.", "Drei."])));
        t.Run(8);
        Assert.True(hud.Covered);
        Assert.Equal(3, hud.SoFar.Count);
        t.Run(2);
        Assert.False(hud.Covered);
        a.Run(() => hud.Join(new JoinStep("sofar", ["Eins."])));
        t.Run(1);
        Key(a, "Space", true);
        t.Run(0.1);
        Assert.False(hud.Covered);
        a.Crew.Quiet = true;
        a.Run(() => hud.Join(new JoinStep("black")));
        t.Run(15);
        Assert.True(hud.Covered);
        t.Run(6);
        Assert.False(hud.Covered);
    }
}
