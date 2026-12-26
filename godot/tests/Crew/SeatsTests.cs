using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using static Echolot.Tests.Golden;

namespace Echolot.Tests.Crew;

/// <summary>
/// Who flies: wish, answer, offer, lost pilot, taking turns (CREW.md 5.6), after the suite "sitz" of tests/crewsim.mjs. The host
/// is played by the test. Also the seats in the cabin.
/// </summary>
public class SeatsTests
{
    private static bool Asks(PartBench b, string id) => b.Crew.Ui.Asking == id;
    private static double? Mine(PartBench b) => b.Crew.Signals(Signal.Seat).GetValueOrDefault(b.Crew.Me)?[0];

    [Fact]
    public void WishIsAskedOnceAndExpires()
    {
        var b = new PartBench(3, 1);
        b.Step();
        Assert.True(b.Crew.Seats.Free);
        b.Press("seat1");
        Assert.Equal(1, Mine(b));
        Assert.True(b.Ui.Read("Du möchtest fliegen. Jo entscheidet"));
        b.Run(9);
        Assert.Equal(1, Mine(b));
        b.Run(1);
        Assert.Null(Mine(b));
        Assert.True(b.Ui.Read("Jo fliegt weiter"));
        // A second press takes the wish back.
        b.Press("seat1");
        b.Press("seat1");
        Assert.Null(Mine(b));
        Assert.Equal([1, -1, 1, -1], b.Crew.SeatCalls);
    }

    [Fact]
    public void PilotAnswersWithKeyF()
    {
        var b = new PartBench(3, 0);
        b.Step();
        b.Crew.Say(1, Signal.Seat, 1);
        b.Step();
        Assert.True(Asks(b, "seat_swap"));
        Assert.Equal(new Offer("seat_swap", "Bea möchte fliegen: tauschen", "F", 8, 0.6), b.Crew.Ui.Open);
        Assert.Contains("offer", b.Crew.Sound.Played);
        b.Crew.Ui.Answer(true);
        b.Step();
        Assert.Equal([-1], b.Crew.SeatCalls);
        // The host gives the seat to the wish: the picture changes, everybody reads it.
        b.Crew.GiveSeat(1);
        b.Step();
        b.Step();
        Assert.Equal(Head.Mast, b.Heads.Head);
        Assert.True(b.Ui.Read("Bea fliegt jetzt"));
    }

    [Fact]
    public void SilenceMeansNo()
    {
        var b = new PartBench(3, 0);
        b.Keys["forward"] = 0.6;
        b.Step();
        b.Crew.Say(1, Signal.Seat, 1);
        b.Run(1);
        b.Crew.Ui.Answer(false);
        b.Run(1);
        Assert.Empty(b.Crew.SeatCalls);
        // Not asked again as long as the same wish stands, but after a new one.
        Assert.Null(b.Crew.Ui.Asking);
        b.Crew.Say(1, Signal.Seat, null);
        b.Step();
        b.Crew.Say(1, Signal.Seat, 1);
        b.Step();
        Assert.True(Asks(b, "seat_swap"));
        b.Crew.Say(1, Signal.Seat, null);
        b.Step();
        Assert.Null(b.Crew.Ui.Asking);
    }

    /// <summary>Two have wished while somebody else was flying: the new pilot is asked about the one who wished first, not the lower slot.</summary>
    [Fact]
    public void A_new_pilot_asks_in_the_order_of_the_wishes()
    {
        var b = new PartBench(4, 1);
        b.Step();
        b.Crew.Say(3, Signal.Seat, 1);
        b.Step();
        b.Crew.Say(2, Signal.Seat, 1);
        b.Step();
        b.Crew.GiveSeat(1);
        b.Step();
        b.Step();
        Assert.True(Asks(b, "seat_swap"));
        Assert.StartsWith(b.Crew[3].Name, b.Crew.Ui.Open!.Text);
    }

    /// <summary>Whoever has not touched the controls for 45 s, or whose ship does not get anywhere, lets go by silence.</summary>
    [Fact]
    public void SilenceOfASleepingPilotMeansYes()
    {
        var b = new PartBench(3, 0);
        b.Run(46);
        b.Crew.Say(1, Signal.Seat, 1);
        b.Step();
        b.Crew.Ui.Answer(false);
        b.Step();
        Assert.Equal([-1], b.Crew.SeatCalls);

        var stuck = new PartBench(3, 0);
        stuck.Story.Stuck = 91;
        stuck.Crew.Say(1, Signal.Seat, 1);
        stuck.Step();
        stuck.Crew.Ui.Answer(false);
        stuck.Step();
        Assert.Equal([-1], stuck.Crew.SeatCalls);
    }

    [Fact]
    public void NewPilotSitsInTheCockpit()
    {
        var b = new PartBench(3, 1);
        b.Run(0.2);
        Assert.True(b.Heads.On);
        b.Crew.GiveSeat(1);
        b.Step();
        Assert.Equal("cockpit", b.Flight.Cam);
        Assert.False(b.Heads.On);
        Assert.Equal(1, b.Heads.Shutter, 1);
        Assert.True(b.Ui.Read("Du fliegst"));
    }

    [Fact]
    public void OfferOfTheControls()
    {
        var b = new PartBench(3, 0);
        b.Step();
        b.Press("seat3");
        Assert.Equal(2, Mine(b));
        Assert.True(b.Ui.Read("Du gibst das Steuer ab, sobald jemand 1 drückt"));
        b.Crew.Say(2, Signal.Seat, 1);
        b.Step();
        Assert.Equal([-1], b.Crew.SeatCalls);
        b.Crew.GiveSeat(2);
        b.Step();
        // At the head that was chosen with the offer.
        Assert.Equal(Station.Belly, b.Crew.My.Station);

        var back = new PartBench(3, 0);
        back.Step();
        back.Press("seat2");
        back.Press("seat1");
        Assert.Null(Mine(back));
        Assert.True(back.Ui.Read("Du bleibst am Steuer"));

        var nobody = new PartBench(3, 0);
        nobody.Step();
        nobody.Press("seat2");
        nobody.Run(20.2);
        Assert.Null(Mine(nobody));
        Assert.True(nobody.Ui.Read("Niemand wollte fliegen. Du bleibst am Steuer"));
    }

    [Fact]
    public void OthersReadAnOfferOnce()
    {
        var b = new PartBench(3, 1);
        b.Step();
        b.Crew.Say(0, Signal.Seat, 2);
        b.Run(1);
        Assert.Single(b.Ui.Notes, n => n == "Jo gibt das Steuer ab. 1  übernehmen");
        // Kept for somebody who is gone: an offer with a key.
        b.Crew.Say(0, Signal.Seat, 3);
        b.Step();
        Assert.True(Asks(b, "seat_free"));
        b.Crew.Ui.Answer(true);
        b.Step();
        Assert.Equal([1], b.Crew.SeatCalls);
        b.Crew.Say(0, Signal.Seat, null);
        b.Step();
        Assert.Null(b.Crew.Ui.Asking);
    }

    [Fact]
    public void NotCloseAboveTheGroundNorAfterAHit()
    {
        var b = new PartBench(3, 1, alt: 200, height: _ => 0);
        b.Step();
        Assert.False(b.Crew.Seats.Free);
        b.Press("seat1");
        Assert.Null(Mine(b));
        Assert.True(b.Ui.Read("Tauschen geht ab 300 m Höhe oder am Boden"));
        b.G.Ship.Landed = true;
        b.Step();
        Assert.True(b.Crew.Seats.Free);
        b.G.Events.Emit("ice", new IceEvent("hit"));
        b.Press("seat1");
        Assert.True(b.Ui.Read("Gleich. Erst das Eis"));
        b.Run(6.1);
        Assert.True(b.Crew.Seats.Free);
        // If the pilot is away, the seat is free at any time.
        b.G.Ship.Landed = false;
        b.Crew[0].Gap = 4;
        Assert.True(b.Crew.Seats.Free);
        b.Story.Recovering = true;
        Assert.False(b.Crew.Seats.Free);
    }

    [Fact]
    public void ControlsOfALostPilotAreOnlyKept()
    {
        var b = new PartBench(3, 0);
        b.Step();
        b.Crew.GiveSeat(1);
        b.Step();
        b.Crew[1].Lost = true;
        b.Crew.GiveSeat(0);
        b.G.Events.Emit("crew", new CrewEvent("pilot_lost", 1));
        b.Step();
        b.Step();
        Assert.Equal(3, Mine(b));
        Assert.True(b.Ui.Read("Bea ist weg. Du hältst das Steuer"));
        Assert.False(b.Ui.Read("Du fliegst"));
        b.Crew.Say(2, Signal.Seat, 1);
        b.Step();
        Assert.Equal([-1], b.Crew.SeatCalls);

        var alone = new PartBench(3, 0);
        alone.Step();
        alone.G.Events.Emit("crew", new CrewEvent("pilot_lost", 1));
        alone.Run(1);
        Assert.Equal(3, Mine(alone));
        alone.Run(30);
        Assert.Null(Mine(alone));
    }

    // ---------- Taking turns ----------

    [Fact]
    public void AfterAMissionTheNextOneFlies()
    {
        var b = new PartBench(3, 0);
        b.Step();
        b.Step();
        var done = b.Crew.Seats.Rotate();
        b.Run(1);
        Assert.Equal([1, 1], b.Crew.Signals(Signal.Rot)[0]);
        Assert.True(b.Ui.Read("Tauschen? Bea fliegt weiter"));
        Assert.True(Asks(b, "seat_keep"));
        b.Run(8);
        Assert.Equal([3, 1], b.Crew.Signals(Signal.Rot)[0]);
        b.Crew.Say(1, Signal.Seat, 1);
        b.Step();
        Assert.Equal([-1], b.Crew.SeatCalls);
        b.Crew.GiveSeat(1);
        b.Run(0.1);
        Assert.True(done.IsDone);
        // The sign of the old pilot goes as well.
        Assert.False(b.Crew.Signals(Signal.Rot).ContainsKey(0));
    }

    [Fact]
    public void AnybodyCanObject()
    {
        var b = new PartBench(3, 0);
        b.Step();
        var done = b.Crew.Seats.Rotate();
        b.Run(1);
        b.Crew.Say(2, Signal.Rot, 2);
        b.Run(0.1);
        Assert.True(done.IsDone);
        Assert.Empty(b.Crew.SeatCalls);
        Assert.False(b.Crew.Signals(Signal.Rot).ContainsKey(0));
        Assert.True(b.Ui.Read("Es bleibt, wie es ist"));
    }

    [Fact]
    public void NextPilotTakesTheSeatByThemselves()
    {
        var b = new PartBench(3, 1);
        b.Step();
        var done = b.Crew.Seats.Rotate();
        b.Crew.Say(0, Signal.Rot, 1, 1);
        b.Step();
        Assert.True(b.Ui.Read("Tauschen? Du fliegst weiter"));
        b.Crew.Say(0, Signal.Rot, 3, 1);
        b.Step();
        Assert.Equal([1], b.Crew.SeatCalls);
        b.Crew.GiveSeat(1);
        b.Run(0.1);
        Assert.True(done.IsDone);

        var no = new PartBench(3, 2);
        no.Step();
        no.Crew.Say(0, Signal.Rot, 1, 1);
        no.Step();
        no.Crew.Ui.Answer(true);
        no.Step();
        Assert.Equal([2], no.Crew.Signals(Signal.Rot)[2]);
        no.Crew.Say(0, Signal.Rot, null);
        no.Step();
        Assert.False(no.Crew.Signals(Signal.Rot).ContainsKey(2));
    }

    [Fact]
    public void AloneOrCatchingUpNobodyIsAsked()
    {
        var b = new PartBench(1, 0);
        b.Step();
        Assert.True(b.Crew.Seats.Rotate().IsDone);
        var fast = new PartBench(3, 0);
        fast.Crew.Fast = true;
        Assert.True(fast.Crew.Seats.Rotate().IsDone);
    }

    [Fact]
    public void NonsenseInTheSignalsIsHarmless()
    {
        var b = new PartBench(3, 1);
        b.Step();
        double[][] nonsense = [[], [1], [3], [double.NaN, 1], [1, 77], [3, double.NaN], [1, -1], [1, 0.5]];
        foreach (var v in nonsense)
        {
            b.Crew.Say(0, Signal.Rot, v);
            b.Crew.Say(0, Signal.Seat, v);
            b.Crew.Say(2, Signal.Seat, v);
            b.Run(0.1);
        }
        Assert.Empty(b.Crew.SeatCalls);
        var pilot = new PartBench(3, 0);
        foreach (var v in nonsense)
        {
            pilot.Crew.Say(1, Signal.Seat, v);
            pilot.Crew.Say(1, Signal.Rot, v);
            pilot.Run(0.1);
        }
    }

    // ---------- In the cabin ----------

    [Fact]
    public void SeatsInTheCabinLikeTheBrowserVersion()
    {
        foreach (var row in Load("crewparts").Items("cabin"))
        {
            int n = row[0].GetInt32(), pilot = row[1].GetInt32(), lost = row[2].GetInt32();
            var b = new PartBench(n, 0, pilot);
            if (lost >= 0) b.Crew[lost].Lost = true;
            for (var s = 0; s < 4; s++) Assert.True(row[3 + s].GetInt32() == ((CabinCrew)b.Crew.Cabin).Seat(s), $"{row} slot {s}");
        }
    }

    [Fact]
    public void EyeMovesToTheOwnSeat()
    {
        var b = new PartBench(3, 1);
        b.Run(0.2);
        b.Press("view");
        b.Step();
        var ship = b.G.Ship;
        var eye = (b.G.View.Pos - ship.Pos).Rotate(ship.Quat.Inverse());
        Assert.True(eye.DistanceTo(b.Flight.Eye + new DVec3(0.74, 0.02, 0.92)) < 0.1, $"{eye}");
        Near(b.Flight.Eye + new DVec3(0.74, 0.02, 0.92), b.Crew.Cabin.Eye(1));
        Near(b.Flight.Eye, b.Crew.Cabin.Eye(0));
        // The wall is on the right: the head does not turn as far to that side.
        for (var i = 0; i < 60; i++)
        {
            b.G.Input.MouseDX = 200;
            b.Step();
        }
        Assert.Equal(-1.35, b.Flight.Head.Yaw, 9);
        Near(ship.Quat * DQuat.FromAxisAngle(DVec3.UnitY, -1.35), b.G.View.Quat, 0.2);
        // The pilot sits where the camera always was.
        var pilot = new PartBench(3, 0);
        pilot.Run(0.2);
        Assert.True((pilot.G.View.Pos - pilot.G.Ship.Pos).Rotate(pilot.G.Ship.Quat.Inverse()).DistanceTo(pilot.Flight.Eye) < 0.1);
    }

    [Fact]
    public void OthersFadeInAndGoAwayAgain()
    {
        var b = new PartBench(3, 0);
        b.Crew[1].Station = Station.Mast;
        var cabin = (CabinCrew)b.Crew.Cabin;
        b.Run(0.2);
        var bea = cabin.Shown(1);
        Assert.True(bea.On);
        Assert.Equal(1, bea.Seat);
        Assert.InRange(bea.Show, 0.3, 0.6);
        b.Run(1);
        Assert.Equal(1, cabin.Shown(1).Show);
        Assert.False(cabin.Shown(0).On);
        Assert.NotNull(cabin.HeadOf(1));
        b.Crew[1].Body = new CrewBody();
        b.Step();
        Assert.False(cabin.Shown(1).On);
        b.Run(0.5);
        Assert.Equal(0, cabin.Shown(1).Show);
        // When the pilot changes, whoever moves fades out first and in again on the other seat.
        b.Crew[1].Body = null;
        b.Run(1);
        b.Crew.GiveSeat(1);
        b.Flight.Cam = "cockpit";
        b.Step();
        Assert.Equal(1, cabin.Shown(1).Seat);
        for (var i = 0; i < 10; i++)
        {
            b.Heads.Seat(true);
            b.Step();
        }
        Assert.Equal(0, cabin.Shown(1).Seat);
    }
}
