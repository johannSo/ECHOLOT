using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Tests.Crew;

/// <summary>Things to find on a cruise (CREW.md 5.7), after the suite "sitz" of tests/crewsim.mjs.</summary>
public class FindsTests
{
    /// <summary>On a long cruise, the own head keeps looking at the body.</summary>
    private static PartBench Cruising(int players = 3, int me = 1, string to = "jupiter")
    {
        var b = new PartBench(players, me);
        for (var i = 1; i < players; i++) if (i != me) b.Crew[i].Station = Station.Belly;
        b.Run(0.2);
        b.G.SetMode("cruise");
        b.Before = () =>
        {
            if (!b.Heads.On) return;
            b.Heads.Chase = b.G.World.Ref.Id == to ? DVec3.Zero : b.G.World.BodyPos(to);
        };
        Turn(b, to);
        b.Run(4);
        return b;
    }

    /// <summary>Turns the ship so that the mast head has the body above it.</summary>
    private static void Turn(PartBench b, string body) =>
        b.G.Ship.Quat = DQuat.FromUnitVectors(new DVec3(0, 0.6, -0.8), (b.G.World.BodyPos(body) - b.G.Ship.Pos).Normalized());

    [Fact]
    public void AloneItTakesTwoSeconds()
    {
        var b = Cruising();
        b.Crew.Host = true;
        var found = b.Crew.Finds.Start(FindId.FindJupiter, 12);
        Assert.Equal(FindId.FindJupiter, b.Crew.Finds.Current);
        b.Run(0.5);
        Assert.Equal(b.G.World.BodyPos("jupiter"), Assert.Single(b.Heads.Sights()).Pos);
        // The head listens by itself.
        var receiver = b.G.Get<Receiver>("receiver")!;
        Assert.True(receiver.On);
        Assert.NotNull(receiver.Extra);
        Assert.True(receiver.Level > 0.3, $"{receiver.Level}");
        b.Keys["scan"] = 1;
        var seconds = Until(b, () => found.IsDone, 4);
        Assert.InRange(seconds, 1.8, 2.6);
        Assert.True(found.Value);
        Assert.Contains(FindId.FindJupiter, b.Crew.Finds.Found);
        Assert.Null(b.Crew.Finds.Current);
        Assert.Null(receiver.Extra);
        Assert.False(receiver.On);
        Assert.Empty(b.Heads.Sights());
        b.Keys.Clear();
        b.Run(1);
        Assert.Contains(b.Ui.Notes, n => n.StartsWith("Fund 1 von 7. Jupiters Radioausbrüche wurden 1955", StringComparison.Ordinal));
    }

    [Fact]
    public void BeamsAddUpAndPowerCounts()
    {
        var b = Cruising();
        b.Crew.Host = true;
        Toward(b, 2, "jupiter");
        b.Crew.Shown[2] = new Figure { Scanning = true };
        var found = b.Crew.Finds.Start(FindId.FindJupiter, 12);
        b.Keys["scan"] = 1;
        Assert.InRange(Until(b, () => found.IsDone, 4), 0.9, 1.5);

        // Somebody who looks elsewhere does not help.
        var alone = Cruising(3, 0);
        alone.Crew[1].Station = Station.Mast;
        Toward(alone, 1, "jupiter");
        Toward(alone, 2, "jupiter");
        alone.Crew[2].AimYaw += 0.5;
        alone.Crew.Shown[1] = alone.Crew.Shown[2] = new Figure { Scanning = true };
        _ = alone.Crew.Finds.Start(FindId.FindJupiter, 12);
        alone.Run(1);
        Assert.Equal(0.5, ((Finds)alone.Crew.Finds).Fill, 2);
        alone.Crew.Hear(2, EventKind.Power, 1, 0);
        alone.Run(0.5);
        Assert.Equal(0.9, ((Finds)alone.Crew.Finds).Fill, 2);
    }

    [Fact]
    public void TimeRunsOut()
    {
        var b = Cruising();
        var found = b.Crew.Finds.Start(FindId.FindUranus, 5);
        b.Run(4.8);
        Assert.False(found.IsDone);
        b.Run(1);
        Assert.True(found.IsDone);
        Assert.False(found.Value);
        Assert.Null(b.Crew.Finds.Current);
        Assert.Null(b.G.Get<Receiver>("receiver")!.Extra);
        b.Run(5);
        Assert.False(b.Ui.Read("Fund"));
    }

    [Fact]
    public void DecisionOfTheHostEndsItForEverybody()
    {
        var b = Cruising();
        var found = b.Crew.Finds.Start(FindId.FindJupiter, 12);
        b.Crew.Claims("find_jupiter", 2);
        b.Run(0.5);
        Assert.False(found.IsDone);
        b.Crew.Settle("find_jupiter", new Rec(2, []));
        b.Run(0.1);
        Assert.True(found.Value);
        Assert.True(b.G.Get<Scan>("scan")!.Has("find_jupiter"));
        // Known now: no second search.
        Assert.True(b.Crew.Finds.Start(FindId.FindJupiter, 12).Value);
    }

    [Fact]
    public void AHostWhoDoesNotSearchAnyMoreIsNotWaitedFor()
    {
        var b = Cruising();
        var found = b.Crew.Finds.Start(FindId.FindJupiter, 12);
        b.Keys["scan"] = 1;
        Assert.InRange(Until(b, () => found.IsDone, 8), 4.8, 5.6);
        Assert.True(found.Value);
    }

    [Fact]
    public void WhatWasFoundBeforeIsNotReadOut()
    {
        var b = new PartBench();
        b.Story.Running = false;
        b.Run(0.5);
        b.G.Get<Scan>("scan")!.Done.Add("find_sonne");
        b.Story.Running = true;
        b.Run(30);
        Assert.Equal([FindId.FindSonne], b.Crew.Finds.Found);
        Assert.False(b.Ui.Read("Fund"));
        // The next one is counted along, and waits until nobody talks.
        b.Story.RadioBusy = true;
        b.G.Get<Scan>("scan")!.Done.Add("find_erde");
        b.Run(2);
        Assert.False(b.Ui.Read("Fund"));
        b.Story.RadioBusy = false;
        b.Run(0.6);
        Assert.True(b.Ui.Read("Fund 2 von 7. Die Polarlichter der Erde senden"));
    }

    [Fact]
    public void ANewStageOrTheEndOfTheCruiseStopsIt()
    {
        var b = Cruising();
        var first = b.Crew.Finds.Start(FindId.FindJupiter, 12);
        b.G.Events.Emit("story", new StoryStep("m2", "x", ""));
        b.Step();
        Assert.False(first.Value);
        Assert.True(first.IsDone);
        var second = b.Crew.Finds.Start(FindId.FindJupiter, 12);
        b.G.SetMode("cinematic");
        b.Run(0.1);
        Assert.True(second.IsDone);
        b.Crew.Fast = true;
        Assert.True(b.Crew.Finds.Start(FindId.FindJupiter, 12).IsDone);
    }

    /// <summary>In free exploration whatever was missed comes back on the next long way.</summary>
    [Fact]
    public void FreeExplorationOffersWhatWasMissed()
    {
        var b = new PartBench(2, 0);
        b.Step();
        b.Story.Done = true;
        b.G.Get<Scan>("scan")!.Done.Add("find_erde");
        Assert.True(b.G.Get<Cruise>("cruise")!.Start(new TravelTarget("mars"), 40));
        b.Run(1);
        Assert.Null(b.Crew.Finds.Current);
        // Not before 8 % of the way: the first 3.2 s the ship only turns.
        b.Run(6);
        Assert.Equal(FindId.FindSonne, b.Crew.Finds.Current);
        b.Run(20);
        Assert.Null(b.Crew.Finds.Current);
    }

    [Fact]
    public void LengthOfACruiseHasRoomForTalkAndFinds()
    {
        var b = new PartBench();
        Assert.Equal(27, b.Crew.Finds.CruiseSeconds([], 2));
        // The longest recording of both languages counts (src/story/durations.json).
        var one = b.Crew.Finds.CruiseSeconds(["m0_01"], 0) - 9;
        Assert.True(one > 1.5, $"{one}");
        Assert.Equal(9 + 2 * one, b.Crew.Finds.CruiseSeconds(["m0_01", "m0_01"], 0), 9);
        Assert.Equal(9 + 0.75, b.Crew.Finds.CruiseSeconds(["does_not_exist"], 0));
    }

    private static void Toward(PartBench b, int slot, string body)
    {
        var d = (b.G.World.BodyPos(body) - b.G.Ship.Pos).Normalized().Rotate(b.G.Ship.Quat.Inverse());
        b.Crew[slot].AimYaw = Math.Atan2(-d.X, -d.Z);
        b.Crew[slot].AimPitch = Math.Asin(d.Y);
    }

    private static double Until(PartBench b, Func<bool> done, double limit)
    {
        for (var t = 0.0; t < limit; t += PartBench.Dt)
        {
            if (done()) return t;
            b.Step();
        }
        Assert.Fail($"not within {limit} s");
        return limit;
    }
}
