using Echolot.Core.Crew;
using Echolot.Core.Maths;
using Xunit.Abstractions;
using static Echolot.Tests.Crew.Suites;

namespace Echolot.Tests.Crew;

/// <summary>
/// First part of the suite "faelle" of tests/crewsim.mjs: helping each other, marks and phrases (CREW.md 5.5). Whole games on Mars, played by hand.
/// </summary>
[Trait("Suite", "faelle")]
public sealed class HelpSuiteTests(ITestOutputHelper output)
{
    [Fact]
    public void Sharing_air_waking_without_air_and_being_fetched()
    {
        var r = Outside(0, 1.4, 60);
        var (a, b, c) = (r.Here[0], r.Here[1], r.Here[2]);
        a.Eva().O2 = 0.9;
        b.Eva().O2 = 0.12;
        r.Run(1);
        r.Must(a.Offered() == "hilfe_teilen", "sharing is not offered: " + a.Offered());
        r.Must(b.Read("kann mit dir teilen"), "whoever lacks air does not hear of it");
        a.Hold("interact");
        r.Run(1.5);
        r.Must(a.Eva().O2 > 0.8, "shared before the time is over");
        r.Run(1.5);
        a.Hold();
        r.Must(Math.Abs(a.Eva().O2 - b.Eva().O2) < 0.05 && b.Eva().O2 > 0.4, $"shared: {a.Eva().O2:P1} and {b.Eva().O2:P1}");

        // Without air
        b.Eva().O2 = 0;
        r.Run(1.2);
        r.Must(b.Crew.Help.Down && b.Eva().Locked && b.Eva().Lie > 0.5, "does not lie");
        r.Must(a.Sees(b).Station == Station.Down && a.Crew.Help.Fallen(b.Crew.Me) && c.Crew.Help.Fallen(b.Crew.Me), "the others do not see it");
        var (had, at) = (a.Eva().O2, b.Eva().Pos);
        r.Run(4);
        r.Must(b.Eva().Pos.DistanceTo(at) < 0.5, "slides while lying");
        r.Must(a.Offered() == "hilfe_luft", "waking is not offered: " + a.Offered());
        a.Hold("interact");
        r.Run(3.8);
        a.Hold();
        r.Run(1);
        r.Must(!b.Crew.Help.Down && !b.Eva().Locked && b.Eva().O2 > 0.08, $"not woken: {b.Eva().O2:P1}");
        r.Must(a.Eva().O2 < had * 0.75, "giving costs nothing");
        r.Must(a.Eva().O2 + b.Eva().O2 < had + 0.03, "air out of nothing");
        r.Run(2);
        r.Must(b.Eva().Lie < 0.1, "does not get up");
        r.Must(a.Sees(b).Station == Station.None, "still counts as lying");

        // Nobody comes
        r.Spot(0, 40, 60);
        b.Eva().O2 = 0;
        r.Run(1);
        r.Must(b.Crew.Help.Down, "does not lie (2)");
        r.Run(22);
        r.Must(b.Crew.Help.Down, "fetched too early");
        r.Run(12);
        r.Must(!b.Crew.Help.Down && b.Eva().O2 > 0.5 && !b.Eva().Locked, "nobody fetches them after 25 s");
        r.Must(a.Eva().Active && c.Eva().Active && a.Eva().O2 > 0.05, "the others were fetched along");

        // Does not want to wait
        r.Spot(0, 40, 60);
        b.Eva().O2 = 0;
        r.Run(1);
        b.Hold("interact");
        r.Run(8);
        b.Hold();
        r.Must(!b.Crew.Help.Down && b.Eva().O2 > 0.5, "F while lying does not fetch them back");
        r.Close(output);
    }

    [Fact]
    public void Nobody_there_any_more_fetched_at_once_as_when_alone()
    {
        var r = Outside(0, 5);
        var (a, b) = (r.Here[0], r.Here[1]);
        a.C.Run(() => { _ = a.Eva().Enter(); });
        r.Until(() => a.G.Mode == "flight", 30, "does not climb aboard");
        r.Run(1);
        b.Eva().O2 = 0;
        r.Run(1);
        r.Must(!b.Crew.Help.Down, "lies although nobody is outside");
        r.Run(8);
        r.Must(b.Eva().O2 > 0.5, "not fetched");
        r.Close(output);
    }

    [Fact]
    public void Knocked_over_and_helped_up()
    {
        var r = Outside(0, 1.5, 6);
        var (a, b, c) = (r.Here[0], r.Here[1], r.Here[2]);
        b.Eva().Knocked = true;
        r.Run(1);
        r.Must(b.Eva().Locked && b.Eva().Lie > 0.4, "does not lie");
        r.Must(a.Crew.Help.Fallen(b.Crew.Me) && c.Crew.Help.Fallen(b.Crew.Me), "the others do not see it");
        r.Must(a.Offered() == "hilfe_auf", "helping up is missing: " + a.Offered());
        var t = r.T;
        a.Hold("interact");
        r.Until(() => !b.Eva().Locked, 2, "does not get up");
        a.Hold();
        r.Must(r.T - t < 1.6, $"helping up takes {r.T - t:F1} s");
        r.Run(3);
        c.Eva().Knocked = true;
        r.Run(1);
        r.Must(c.Eva().Locked, "does not lie (2)");
        r.Run(3.5);
        r.Must(!c.Eva().Locked, "does not get up alone");
        r.Close(output);
    }

    [Fact]
    public void Catching_up_with_the_group()
    {
        var r = Outside(0, 20, 400);
        var (a, b, c) = (r.Here[0], r.Here[1], r.Here[2]);
        a.Press("group");
        r.Run(2);
        r.Must(Apart(a, b) > 15, "jumps although the group is there");
        c.Press("group");
        r.Run(3);
        var d = Math.Min(Apart(c, a), Apart(c, b));
        r.Must(d is > 1.5 and < 6, $"stands {d:F1} m beside the group");
        r.Must(!c.Eva().Locked, "stays locked");
        r.Must(Math.Abs(c.G.Terrain!.Altitude(c.Eva().Pos)) < 0.4, "not on the ground");
        r.Close(output);
    }

    [Fact]
    public void Marks_and_phrases()
    {
        var r = Outside(0, 8, 16);
        var (a, b, c) = (r.Here[0], r.Here[1], r.Here[2]);
        a.Eva().Pitch = -0.4;
        r.Run(0.5);
        a.Press("mark");
        r.Run(1);
        r.Must(r.Here.TrueForAll(x => List(x) == 1), "the mark does not arrive: " + Lists());
        a.Press("mark");
        r.Run(0.6);
        a.Press("mark");
        r.Run(2.2);
        a.Press("mark");
        r.Run(0.6);
        r.Must(List(b) == 2 && List(c) == 2, "more than two marks of one player: " + Lists());
        r.Run(7);
        r.Must(r.Here.TrueForAll(x => List(x) == 0), "the marks stay");
        b.C.Run(() => ((Pings)b.Crew.Pings).Phrase(4));
        r.Run(1);
        r.Must(List(a) == 1 && List(b) == 0, "the call for help does not show the place");
        r.Close(output);

        int List(Mate x) => ((Pings)x.Crew.Pings).Marks.Count;
        string Lists() => string.Join(' ', r.Here.Select(List));
    }

    [Fact]
    public void Hostile_air_and_help_out_of_nothing()
    {
        var r = Outside(0, 2, 60);
        var (a, b, c) = (r.Here[0], r.Here[1], r.Here[2]);
        b.Eva().O2 = 0.5;
        r.Run(0.5);
        c.C.Run(() => c.Crew.Event(EventKind.Air, b.Crew.Me, 1e9, 0));
        r.Run(1);
        r.Must(Math.Abs(b.Eva().O2 - 0.5) < 0.02, "takes air from 60 m away");
        a.C.Run(() =>
        {
            a.Crew.Event(EventKind.Air, b.Crew.Me, -5, 0);
            a.Crew.Event(EventKind.Help, 0, 1e9);
            a.Crew.Event(EventKind.Help, 1, 77);
        });
        r.Run(1);
        r.Must(b.Eva().O2 > 0.45, "air taken away");
        r.Run(7);
        r.Must(!b.Crew.Help.Fallen(a.Crew.Me), "lies for ever");
        r.Close(output);
    }
}
