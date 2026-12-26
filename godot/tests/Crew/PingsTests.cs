using System.Text.Json;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.World;
using static Echolot.Tests.Golden;

namespace Echolot.Tests.Crew;

/// <summary>Marks, phrases and the landing spot (CREW.md 5.5), after the suites "sitz" and "leute" of tests/crewsim.mjs.</summary>
public class PingsTests
{
    private static readonly Lazy<JsonElement> Data = new(() => Load("crewparts"));

    /// <summary>The hills of godot/tools/goldens/crewparts.ts.</summary>
    private static double Hills(DVec3 d)
    {
        var r = Bodies.Get("moon").R;
        return 13 * Math.Sin(d.X * r / 60) * Math.Cos(d.Z * r / 75);
    }

    private static Pings Pings(PartBench b) => (Pings)b.Crew.Pings;
    private static Mark Mark(PartBench b) => (Mark)b.Crew.Mark;

    // ---------- Landing spot ----------

    [Fact]
    public void SameVerdictsAsTheBrowserVersion()
    {
        var b = new PartBench(2, 1, alt: 900, height: Hills);
        b.Story.Goal = new Goal { Kind = "land" };
        b.Story.LandTarget = () => null;
        foreach (var row in Data.Value.Items("mark"))
        {
            var v = row.EnumerateArray().ToArray();
            var ok = b.Crew.Mark.Take(1, new DVec3(v[0].D(), v[1].D(), v[2].D()));
            Assert.Equal(v[3].GetInt32() == 1, ok);
            Assert.Equal(v[4].GetString(), b.Ui.Notes[^1]);
            Assert.Equal((v[4].GetString(), ok), (Mark(b).Verdict!.Value.Text, Mark(b).Verdict!.Value.Ok));
            if (ok) Assert.True(b.Crew.Mark.Landing()!()!.Value.DistanceTo(new DVec3(v[5].D(), v[6].D(), v[7].D())) < 1e-6);
        }
        Assert.Empty(b.Ui.Markers);
    }

    [Fact]
    public void LandingSpotIsTheTargetOfTheAutopilot()
    {
        var b = new PartBench(3, 0, alt: 900, height: _ => 0);
        b.Crew[1].Station = Station.Belly;
        b.Story.Done = true;
        b.G.Input.Press("autoland");
        b.Step();
        Assert.NotNull(b.Flight.Auto);
        var p = b.Ground(120, 40);
        Assert.True(b.Crew.Mark.Take(1, p));
        Assert.True(b.Ui.Read("Bea: Hier landen. Flach genug"));
        Assert.Null(Mark(b).Verdict);
        Near(p, b.Flight.Auto!.Target!.Value);
        // Nobody else shows the way in free exploration.
        var marker = b.Ui.Markers["landung"];
        Assert.Equal(("Landeplatz", "target", 15.0), (marker.Label, marker.Kind, marker.MinDist));
        Near(p, marker.Pos()!.Value);
        // On the ground everybody reads how close it was.
        b.G.Ship.Pos = b.Ground(120, 12);
        b.G.Events.Emit("touchdown", new Touchdown(1, false));
        Assert.True(b.Ui.Read("28 m neben der Marke"));
        Assert.Null(b.Crew.Mark.Landing());
        Assert.Empty(b.Ui.Markers);
    }

    [Fact]
    public void NotEverythingCounts()
    {
        var b = new PartBench(3, 1, alt: 900, height: _ => 0);
        var p = b.Ground(100, 0);
        // Nobody looks for a landing place.
        Assert.False(b.Crew.Mark.Take(1, p));
        b.Story.Goal = new Goal { Kind = "land" };
        Assert.True(b.Crew.Mark.Take(1, p));
        Assert.False(b.Crew.Mark.Take(3, p));
        Assert.False(b.Crew.Mark.Take(-1, p));
        Assert.False(b.Crew.Mark.Take(1, new DVec3(double.NaN, 0, 0)));
        b.Crew[2].Body = new CrewBody();
        Assert.False(b.Crew.Mark.Take(2, p));
        b.G.Events.Emit("story", new StoryStep("m2", "x", ""));
        Assert.Null(b.Crew.Mark.Landing());
        // A lake, and a place that is too far from where the story wants to land.
        ((PartBench.Relief)b.G.Terrain!).SeaLevel = 0;
        Assert.False(b.Crew.Mark.Take(1, p));
        Assert.True(b.Ui.Read("Da ist kein fester Boden"));
        ((PartBench.Relief)b.G.Terrain!).SeaLevel = null;
        b.Story.LandPlace = "daedalus";
        Assert.False(b.Crew.Mark.Take(1, p));
        Assert.True(b.Ui.Read("Zu weit weg"));
        b.G.Ship.Landed = true;
        b.Story.LandPlace = null;
        Assert.False(b.Crew.Mark.Take(1, p));
    }

    [Fact]
    public void NotOnTheWorkOfTheStory()
    {
        var b = new PartBench(2, 1, alt: 900, height: _ => 0);
        b.Story.LandTarget = () => null;
        b.Story.LandPlace = "daedalus";
        var place = Places.Get("daedalus");
        DVec3 At(double e, double n) => SiteRef.Ground(b.G, place.Lat, place.Lon, e, n);
        Assert.False(b.Crew.Mark.Take(1, At(22, 0)));
        Assert.True(b.Ui.Read("Zu nah an der Station"));
        Assert.True(b.Crew.Mark.Take(1, At(-10, -90)));
        // Machines count everywhere.
        b.Story.LandPlace = null;
        b.G.Get<Machines>("machines")!.Spawn(new MachineOrder("x", "moon", 2, At: () => b.Ground(300, 0)));
        b.Step();
        Assert.True(b.G.Get<Machines>("machines")!.List[0].Placed);
        Assert.False(b.Crew.Mark.Take(1, b.G.Get<Machines>("machines")!.List[0].Pos));
    }

    // ---------- Marks ----------

    [Fact]
    public void LookReachesTheGroundAsInTheBrowserVersion()
    {
        var golden = Data.Value.GetProperty("pings");
        var b = new PartBench(2, 1, alt: 900, height: Hills);
        foreach (var row in golden.Items("ground")) Same(row);
        b.G.Terrain = null;
        foreach (var row in golden.Items("ball")) Same(row);

        void Same(JsonElement row)
        {
            var v = row.EnumerateArray().ToArray();
            var way = Pings(b).Cast(new DVec3(v[0].D(), v[1].D(), v[2].D()), new DVec3(v[3].D(), v[4].D(), v[5].D()));
            Assert.Equal(v[6].ValueKind == JsonValueKind.Null, way is null);
            if (way is { } w) Assert.True(Math.Abs(w - v[6].D()) < 1e-5, $"{v[6]} and {w}");
        }
    }

    [Fact]
    public void AHeadMarksALandingSpot()
    {
        var b = new PartBench(3, 1, alt: 900, height: _ => 0);
        b.Crew[2].Station = Station.Stern;
        b.Story.Done = true;
        b.Step();
        b.Press("seat3");
        var p = b.Ground(200, 0);
        b.Heads.Chase = p;
        b.Run(3);
        b.Press("mark");
        Assert.Equal(EventKind.Ping, b.Crew.Sent[^1].Kind);
        Assert.Equal(0, b.Crew.Sent[^1].V[0]);
        // Where the middle of the picture meets the ground. (Chase measures from the camera behind the ship, as in the browser
        // version: close to the ground it misses by some metres.)
        var middle = b.G.View.Pos.AddScaled(new DVec3(0, 0, -1).Rotate(b.G.View.Quat), Pings(b).Cast(b.G.View.Pos, new DVec3(0, 0, -1).Rotate(b.G.View.Quat))!.Value);
        Assert.True(b.Crew.Mark.Landing()!()!.Value.DistanceTo(middle) < 0.5);
        Assert.True(middle.DistanceTo(p) < 50);
        Assert.Empty(Pings(b).Marks);
        Assert.Contains("mark", b.Crew.Sound.Played);
    }

    [Fact]
    public void AtMostTwoMarksForEachPersonAndTheyVanish()
    {
        var b = Outside();
        b.Eva.Pitch = -0.4;
        b.Run(0.5);
        b.Press("mark");
        Assert.Single(Pings(b).Marks);
        // Not faster than every 1.5 s.
        b.Press("mark");
        Assert.Single(b.Crew.Sent);
        b.Run(1.6);
        b.Press("mark");
        b.Run(1.6);
        b.Press("mark");
        Assert.Equal(3, b.Crew.Sent.Count);
        Assert.Equal(2, Pings(b).Marks.Count);
        Assert.All(Pings(b).Marks, id => Assert.Equal("Deine Marke", b.Ui.Markers[id].Label));
        b.Crew.Hear(1, EventKind.Ping, [0, .. Xyz(b.Ground(10, 5))]);
        var marker = b.Ui.Markers[Pings(b).Marks[^1]];
        Assert.Equal(("Bea zeigt hierher", "crew", b.Crew[1].Color), (marker.Label, marker.Kind, marker.Color));
        b.Run(6.2);
        Assert.Empty(Pings(b).Marks);
        Assert.DoesNotContain(b.Ui.Markers.Keys, k => k.StartsWith("ruf", StringComparison.Ordinal));
    }

    [Fact]
    public void AMarkTakesTheNameOfWhatStandsThere()
    {
        var b = Outside();
        // Beside the ship: seen from its nose, the hull is closer than its middle.
        b.Eva.SetPose(b.Ground(0, 9));
        var at = b.Ground(0, 21, 1);
        b.G.Get<Scan>("scan")!.Add(new ScanPoint { Id = "rock", Pos = () => at, Radius = 1, Range = () => 50, Label = () => "Gesteinsprobe", Log = "x" });
        Look(b, at);
        b.Press("mark");
        Assert.Equal([1, .. Xyz(at)], b.Crew.Sent[^1].V);
        Assert.Equal("Deine Marke: Gesteinsprobe", b.Ui.Markers[Pings(b).Marks[0]].Label);
        b.Run(1.6);
        Look(b, b.G.Ship.Pos);
        b.Press("mark");
        Assert.Equal([2], b.Crew.Sent[^1].V);
        Assert.Equal("Deine Marke: Schiff", b.Ui.Markers[Pings(b).Marks[1]].Label);
        // From somebody else the name comes from the own list, nothing of it travels.
        b.Crew.Hear(2, EventKind.Ping, [1, .. Xyz(at + new DVec3(0.5, 0, 0))]);
        Assert.Equal("Cem: Gesteinsprobe", b.Ui.Markers[Pings(b).Marks[2]].Label);
        b.Crew.Hear(1, EventKind.Ping, 4, Bodies.All.ToList().FindIndex(x => x.Id == "earth"));
        Assert.Equal("Bea: Erde", b.Ui.Markers[Pings(b).Marks[3]].Label);
        b.Run(1.2);
        b.Crew.Hear(1, EventKind.Ping, 5, 0, 1, 0);
        Assert.True(b.Ui.Markers[Pings(b).Marks[^1]].Bare);
    }

    [Fact]
    public void HostileMarksAndPhrasesDoNothing()
    {
        var b = Outside();
        double[][] wrong =
        [
            [], [0], [0, 1, 2], [0, 1, 2, 3], [1, 0, 0, 0], [0, double.NaN, 0, 0], [1, double.NaN, 1, 1], [3, 99], [3, -1], [3, 0.5], [3], [4, 9999], [4, -1], [4, 1.5], [4, double.NaN], [5, 3, 3, 3],
            [5, double.NaN, 0, 0], [5], [77], [double.NaN], [0, double.PositiveInfinity, 0, 0],
        ];
        foreach (var v in wrong)
        {
            b.Crew.Hear(1, EventKind.Ping, v);
            b.Crew.Hear(9, EventKind.Ping, v);
            b.Run(1.2);
        }
        Assert.Empty(Pings(b).Marks);
        double[][] phrases = [[], [8], [-1], [0.5], [double.NaN], [1e9]];
        foreach (var v in phrases) b.Crew.Hear(1, EventKind.Phrase, v);
        b.Crew.Hear(9, EventKind.Phrase, 1);
        Assert.Null(Pings(b).Line);
        Assert.Empty(b.Crew.Sound.Played);
    }

    // ---------- Phrases ----------

    [Fact]
    public void WheelOpensWhileHeldAndCallsWhenLetGo()
    {
        var b = Outside();
        b.Keys["phrase"] = 1;
        b.Run(0.1);
        Assert.True(Pings(b).Open);
        Assert.True(b.G.Input.Still);
        Assert.Equal(-1, Pings(b).Pick);
        // To the right: the third of eight, clockwise from the top.
        b.G.Input.MouseDX = 40;
        b.Step();
        Assert.Equal(2, Pings(b).Pick);
        b.Keys.Clear();
        b.Step();
        Assert.False(Pings(b).Open);
        Assert.False(b.G.Input.Still);
        Assert.Equal((EventKind.Phrase, 2.0), (b.Crew.Sent[^1].Kind, b.Crew.Sent[^1].V[0]));
        Assert.Equal(("Jo", "Leise!", b.Crew[0].Color), Pings(b).Line);
        b.Run(3.7);
        Assert.Null(Pings(b).Line);
        // F closes it without a word.
        b.Keys["phrase"] = 1;
        b.Step();
        b.G.Input.MouseDX = 40;
        b.Step();
        b.Press("interact");
        b.Keys.Clear();
        b.Run(1);
        Assert.Single(b.Crew.Sent);
    }

    [Fact]
    public void HereAndHelpShowThePlace()
    {
        var b = Outside();
        b.Crew.Hear(1, EventKind.Phrase, 4);
        var marker = b.Ui.Markers["rufer_1"];
        Assert.Equal(("Bea braucht Hilfe", 12.0), (marker.Label, marker.MinDist));
        Assert.True(marker.Pos()!.Value.DistanceTo(b.Crew[1].Body!.Pos) < 1.3);
        Assert.Equal(("Bea", "Hilfe!", b.Crew[1].Color), Pings(b).Line);
        Assert.Contains("phrase_4", b.Crew.Sound.Played);
        b.Run(1);
        b.Crew.Hear(1, EventKind.Phrase, 0);
        Assert.Equal("Bea ist hier", b.Ui.Markers["rufer_1"].Label);
        Assert.Single(Pings(b).Marks);
        b.Crew[1].Body = null;
        Assert.Null(b.Ui.Markers["rufer_1"].Pos());
        b.Run(5.1);
        Assert.Empty(Pings(b).Marks);
        // Silence of the story holds for the others too.
        b.Crew.Quiet = true;
        b.Crew.Hear(1, EventKind.Phrase, 4);
        Assert.Empty(Pings(b).Marks);
        b.Press("mark");
        Assert.Empty(b.Crew.Sent);
    }

    [Fact]
    public void PhraseIsNotRepeatedTooFast()
    {
        var b = Outside();
        b.Crew.Pings.Phrase(1);
        b.Crew.Pings.Phrase(1);
        b.Crew.Pings.Phrase(8);
        b.Crew.Pings.Phrase(-1);
        Assert.Single(b.Crew.Sent);
        b.Run(1.3);
        b.Crew.Pings.Phrase(5);
        Assert.Equal(2, b.Crew.Sent.Count);
        Assert.DoesNotContain("rufer_0", b.Ui.Markers.Keys);
    }

    private static double[] Xyz(in DVec3 p) => [p.X, p.Y, p.Z];

    /// <summary>Three on foot beside the landed ship.</summary>
    private static PartBench Outside()
    {
        var b = new PartBench(3, 0, -1, alt: 0, height: _ => 0);
        b.G.Ship.Landed = true;
        b.G.Ship.Pos = b.Ground(0, 0, 2);
        b.Outside(12);
        b.Friend(1, b.Ground(20, 0));
        b.Friend(2, b.Ground(28, 0));
        b.Run(0.5);
        return b;
    }

    /// <summary>Turns the view there; it holds until the next step has asked for the mark.</summary>
    private static void Look(PartBench b, in DVec3 at)
    {
        var target = at;
        b.Before = () => b.Eva.Fwd = Flat(target - b.Eva.Pos);
        b.Step();
        var up = b.Eva.Pos.Normalized();
        var d = (at - b.G.View.Pos).Normalized();
        b.Eva.Pitch = Math.Asin(MathX.Clamp(d.Dot(up), -1, 1));
        b.Step();
        b.Eva.Pitch = Math.Asin(MathX.Clamp((at - b.G.View.Pos).Normalized().Dot(up), -1, 1));
        b.Run(0.3);

        DVec3 Flat(DVec3 v)
        {
            var u = b.Eva.Pos.Normalized();
            return v.AddScaled(u, -v.Dot(u)).Normalized();
        }
    }
}
