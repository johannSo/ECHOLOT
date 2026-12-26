using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Tests.Crew;

/// <summary>Sharing air, waking, helping up, catching up with the group (CREW.md 5.5), after the suite "leute" of tests/crewsim.mjs.</summary>
public class HelpTests
{
    private static Help Help(PartBench b) => (Help)b.Crew.Help;
    private static string? Offered(PartBench b) => b.G.Get<Interact>("interact")!.Current?.Id;

    /// <summary>On foot beside the landed ship; the friends stand so many metres north of the player.</summary>
    private static PartBench Outside(params double[] north)
    {
        var b = new PartBench(north.Length + 1, 0, -1, alt: 0, height: _ => 0);
        b.G.Ship.Landed = true;
        b.G.Ship.Pos = b.Ground(0, 0, 2);
        b.Outside(0, 25);
        for (var i = 0; i < north.Length; i++) b.Friend(i + 1, b.Ground(0, 25 + north[i]));
        // Looks north, at the friends.
        b.Eva.Yaw = 0;
        b.Eva.Pitch = -0.3;
        b.Run(0.5);
        return b;
    }

    [Fact]
    public void AirIsSharedAfterTwoSeconds()
    {
        var b = Outside(1.4);
        b.Eva.O2 = 0.9;
        b.Crew[1].O2 = 0.12;
        b.Run(0.3);
        Assert.Equal("hilfe_teilen", Offered(b));
        Assert.Equal("Luft mit Bea teilen", b.Ui.Prompts["interact"].Text);
        b.Keys["interact"] = 1;
        b.Run(1.5);
        Assert.DoesNotContain(b.Crew.Sent, e => e.Kind == EventKind.Air);
        b.Run(1);
        b.Keys.Clear();
        var (_, v) = Assert.Single(b.Crew.Sent, e => e.Kind == EventKind.Air);
        Assert.Equal(1, v[0]);
        Assert.Equal(0, v[2]);
        Assert.Equal(0.51, v[1], 2);
        Assert.Equal(v[1], b.Eva.O2, 2);
        Assert.Contains("air", b.Crew.Sound.Played);
        // Whoever has as little as the other has nothing to share.
        b.Crew[1].O2 = 0.2;
        b.Eva.O2 = 0.25;
        b.Run(4);
        Assert.Null(Offered(b));
    }

    [Fact]
    public void TheOfferFollowsTheLanguage()
    {
        var b = Outside(1.4);
        b.Eva.O2 = 0.9;
        b.Crew[1].O2 = 0.12;
        b.Run(0.3);
        Assert.Equal("Luft mit Bea teilen", b.Ui.Prompts["interact"].Text);
        var before = Loc.Here;
        try
        {
            Loc.Here = Lang.En;
            b.Run(0.3);
            Assert.Equal("Share air with Bea", b.Ui.Prompts["interact"].Text);
        }
        finally
        {
            Loc.Here = before;
        }
    }

    [Fact]
    public void WakingCostsAThirdOfTheOwnAir()
    {
        var b = Outside(1.4);
        b.Eva.O2 = 0.9;
        b.Crew[1].Station = Station.Down;
        b.Run(0.3);
        Assert.True(b.Crew.Help.Fallen(1));
        Assert.Equal("hilfe_luft", Offered(b));
        Assert.Equal("Bea Luft geben", b.Ui.Prompts["interact"].Text);
        b.Keys["interact"] = 1;
        b.Run(3.3);
        b.Keys.Clear();
        var (_, v) = Assert.Single(b.Crew.Sent, e => e.Kind == EventKind.Air);
        Assert.Equal([1, 1], [v[0], v[2]]);
        Assert.Equal(0.3, v[1], 2);
        Assert.Equal(0.6, b.Eva.O2, 2);
        Assert.Equal("kneel_scan_out", b.Eva.Clip);
    }

    [Fact]
    public void WithoutAirILieUntilSomebodyWakesMe()
    {
        var b = Outside(20);
        b.Eva.O2 = 0;
        var at = b.Eva.Pos;
        b.Run(1.2);
        Assert.True(b.Crew.Help.Down);
        Assert.True(b.Eva.Locked);
        Assert.True(b.Eva.Lie > 0.5);
        Assert.Equal(Station.Down, b.Crew.My.Station);
        Assert.Equal("Von LOT zurückholen lassen", b.Ui.Prompts["liegen"].Text);
        Assert.Equal("Keine Luft. Warte auf die anderen", Help(b).Notice);
        Assert.Equal(24, Help(b).Seconds);
        b.Keys["forward"] = 1;
        b.Run(1);
        b.Keys.Clear();
        Assert.True(b.Eva.Pos.DistanceTo(at) < 0.5);
        // Somebody comes closer.
        for (var i = 0; i < 40; i++)
        {
            b.Crew[1].Body!.Pos = b.Ground(0, 25 + 13 - i * 0.2);
            b.Step();
        }
        Assert.Equal("Bea kommt", Help(b).Notice);
        // Air from far away does not count, nor shared air while lying.
        b.Crew[1].Body!.Pos = b.Ground(0, 55);
        b.Crew.Hear(1, EventKind.Air, 0, 0.3, 1);
        Assert.True(b.Crew.Help.Down);
        b.Crew[1].Body!.Pos = b.Ground(0, 26);
        b.Crew.Hear(1, EventKind.Air, 0, 0.9, 1);
        Assert.False(b.Crew.Help.Down);
        Assert.Equal(0.34, b.Eva.O2, 2);
        Assert.Equal(Station.None, b.Crew.My.Station);
        Assert.True(b.Ui.Read("Bea hat dir Luft gegeben."));
        b.Run(2);
        Assert.False(b.Eva.Locked);
        Assert.True(b.Eva.Lie < 0.1);
        Assert.False(b.Ui.Prompts.ContainsKey("liegen"));
    }

    [Fact]
    public void AfterTwentyFiveSecondsLotFetchesMe()
    {
        var b = Outside(40);
        b.Eva.O2 = 0;
        b.Run(23);
        Assert.True(b.Crew.Help.Down);
        List<string> rescued = [];
        b.G.Events.On("eva:rescue", _ => rescued.Add("x"));
        b.Run(3);
        Assert.False(b.Crew.Help.Down);
        Assert.Single(rescued);
    }

    [Fact]
    public void KeyFMeansNotToWait()
    {
        var b = Outside(40);
        b.Eva.O2 = 0;
        b.Run(1);
        b.Keys["interact"] = 1;
        b.Run(1);
        Assert.True(b.Crew.Help.Down);
        Assert.InRange(b.Ui.Prompts["liegen"].Opts!.Progress!.Value, 0.6, 0.72);
        b.Run(1);
        b.Keys.Clear();
        Assert.False(b.Crew.Help.Down);
    }

    [Fact]
    public void NobodyOutsideMeansBackAtOnceAsAlone()
    {
        var b = Outside(5);
        b.Crew[1].Body = null;
        b.Eva.O2 = 0;
        var rescued = 0;
        b.G.Events.On("eva:rescue", _ => rescued++);
        b.Run(0.2);
        Assert.False(b.Crew.Help.Down);
        Assert.Equal(1, rescued);

        // Whoever was my only hope climbs aboard.
        var left = Outside(5);
        left.Eva.O2 = 0;
        left.Run(1);
        Assert.True(left.Crew.Help.Down);
        left.Crew[1].Body = null;
        left.Run(0.1);
        Assert.False(left.Crew.Help.Down);
    }

    [Fact]
    public void KnockedOverAndHelpedUp()
    {
        var b = Outside(1.5);
        b.Eva.Knocked = true;
        b.Run(1);
        Assert.True(b.Eva.Locked);
        Assert.True(b.Eva.Lie > 0.4);
        Assert.Equal((EventKind.Help, 2), (b.Crew.Sent[^1].Kind, b.Crew.Sent[^1].V.Length));
        Assert.Equal([0, 3.2], b.Crew.Sent[^1].V);
        Assert.True(b.Crew.Help.Fallen(0));
        b.Crew.Hear(1, EventKind.Help, 1, 0);
        b.Step();
        Assert.False(b.Eva.Locked);
        Assert.Contains("help", b.Crew.Sound.Played);
        Assert.False(b.Crew.Help.Fallen(0));
        // Alone it takes three seconds.
        b.Run(2);
        b.Eva.Knocked = true;
        b.Run(1);
        Assert.True(b.Eva.Locked);
        b.Run(3.5);
        Assert.False(b.Eva.Locked);
    }

    [Fact]
    public void ThoseWhoLieAreHelpedUp()
    {
        var b = Outside(1.5);
        b.Crew.Hear(1, EventKind.Help, 0, 3.2);
        Assert.True(b.Crew.Help.Fallen(1));
        b.Run(0.2);
        Assert.Equal("hilfe_auf", Offered(b));
        Assert.Equal("Bea aufhelfen", b.Ui.Prompts["interact"].Text);
        b.Keys["interact"] = 1;
        b.Run(0.8);
        b.Keys.Clear();
        Assert.Equal([1, 1], b.Crew.Sent[^1].V);
        Assert.False(b.Crew.Help.Fallen(1));
    }

    [Fact]
    public void KeyIBringsMeToTheGroup()
    {
        var b = Outside(20);
        b.Press("group");
        b.Run(1);
        Assert.True(b.Eva.Pos.DistanceTo(b.Crew[1].Body!.Pos) > 15);
        Assert.False(b.Ui.Prompts.ContainsKey("gruppe"));
        b.Crew[1].Body!.Pos = b.Ground(0, 400);
        b.Crew[1].Body!.Face = MathX.EastNorth(b.G.Ship.Pos.Normalized()).East;
        b.Run(0.1);
        Assert.Equal(("Zur Gruppe", "I"), (b.Ui.Prompts["gruppe"].Text, b.Ui.Prompts["gruppe"].Opts!.Key));
        b.Press("group");
        b.Run(1);
        Assert.InRange(b.Eva.Pos.DistanceTo(b.Crew[1].Body!.Pos), 2.5, 3.5);
        Assert.False(b.Eva.Locked);
        Assert.True(Math.Abs(b.G.Terrain!.Altitude(b.Eva.Pos)) < 0.1);
        Assert.False(b.Ui.Prompts.ContainsKey("gruppe"));
        // Behind them, with the same view.
        Assert.True(b.Eva.Fwd.AngleTo(b.Crew[1].Body!.Face) < 0.01);
    }

    [Fact]
    public void NotToTheGroupFromAFightOrWhileTheStoryIsQuiet()
    {
        var b = Outside(400);
        b.Crew.Quiet = true;
        Assert.False(b.Crew.Help.Join());
        b.Crew.Quiet = false;
        var x = b.G.Get<Machines>("machines")!.Spawn(new MachineOrder("x", "moon", 2, At: () => b.Ground(0, 40)));
        b.Step();
        x.Awake = true;
        Assert.False(b.Crew.Help.Join());
        x.Awake = false;
        Assert.True(b.Crew.Help.Join());
    }

    [Fact]
    public void WhoeverLacksAirLearnsOnceThatFriendsCanHelp()
    {
        var b = Outside(30);
        b.Eva.O2 = 0.2;
        b.Run(1);
        Assert.Single(b.Ui.Notes, n => n == "Bea kann mit dir teilen: Geht nah zusammen.");
        b.Crew[1].Body!.Pos = b.Ground(0, 27);
        b.Crew.Hear(1, EventKind.Air, 0, 0.6, 0);
        Assert.Equal(0.6, b.Eva.O2, 2);
        Assert.True(b.Ui.Read("Bea teilt die Luft mit dir."));
    }

    [Fact]
    public void HostileAirAndHelp()
    {
        var b = Outside(2, 60);
        b.Eva.O2 = 0.5;
        // From 60 m, and more than there can be.
        b.Crew.Hear(2, EventKind.Air, 0, 1e9, 0);
        Assert.Equal(0.5, b.Eva.O2, 2);
        double[][] wrong = [[0, -5, 0], [0, double.NaN, 0], [0, 0.9], [], [0, 0.9, 0, 1], [7, 0.9, 0], [double.NaN, 0.9, 0], [0, double.NaN, 1], [0, 0.9, double.NaN]];
        foreach (var v in wrong) b.Crew.Hear(1, EventKind.Air, v);
        Assert.Equal(0.5, b.Eva.O2, 2);
        b.Crew.Hear(1, EventKind.Air, 0, 1e9, 0);
        Assert.True(b.Eva.O2 < 0.78, $"{b.Eva.O2}");
        double[][] help = [[0, 1e9], [1, 77], [1, -1], [1, double.NaN], [0, double.NaN], [1], [0], [], [double.NaN, 1], [0, -3]];
        foreach (var v in help) b.Crew.Hear(1, EventKind.Help, v);
        b.Crew.Hear(9, EventKind.Help, 0, 5);
        b.Run(7);
        Assert.False(b.Crew.Help.Fallen(1));
        Assert.False(b.Crew.Help.Fallen(9));
        Assert.False(b.Eva.Locked);
    }
}
