using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Xunit.Abstractions;
using static Echolot.Tests.Crew.Suites;

namespace Echolot.Tests.Crew;

/// <summary>
/// The suite "sitz" of tests/crewsim.mjs: sensor heads, power given away, changes of the seat, a pilot who is lost, finds and landing
/// marks (CREW.md 5.1 to 5.6). Whole games, played by hand.
/// </summary>
[Trait("Suite", "sitz")]
public sealed class SeatSuiteTests(ITestOutputHelper output)
{
    private static (Mate A, Mate B, Mate C) Three(Round r) => (r.Here[0], r.Here[1], r.Here[2]);
    private static DVec3 Up(Mate c) => DVec3.UnitY.Rotate(c.G.Ship.Quat);

    // ---------- Heads ----------

    [Fact]
    public void Everybody_has_a_head_and_all_see_the_same_heads()
    {
        var r = Deck(4);
        var others = r.Here.Skip(1).ToList();
        r.Must(r.Seats() == "pilot mast belly stern", "seats: " + r.Seats());
        r.Must(!r.Here[0].Crew.Heads.On && others.TrueForAll(x => x.Crew.Heads.On), "picture at the head");
        foreach (var x in others) x.Hand.Look = () => x.G.World.BodyPos("moon");
        r.Here[0].Hold(("rollLeft", 0.5), ("forward", 1));
        r.Run(4);
        foreach (var x in others)
        {
            foreach (var y in r.Here)
            {
                if (x.Crew.Heads.Pose(x.Crew.Me) is not { } p || y.Crew.Heads.Pose(x.Crew.Me) is not { } q)
                {
                    r.Bad("case", $"pose of {x.I} is missing at {y.I}");
                    continue;
                }
                var e = Aboard(x, p).DistanceTo(Aboard(y, q));
                var z = Degrees(Ahead.Rotate(p.Quat).AngleTo(Ahead.Rotate(q.Quat)));
                r.Must(e <= 0.02 && z <= 12, $"head of {x.I} at {y.I}: {e:F2} m, view {z:F1}° beside");
            }
        }
        r.Close(output);

        static DVec3 Aboard(Mate c, in HeadPose p) => (p.Pos - c.G.Ship.Pos).Rotate(c.G.Ship.Quat.Inverse());
    }

    [Fact]
    public void View_stands_in_space_and_the_swing_glides_with_the_ship()
    {
        var r = Deck(2);
        var (a, b) = (r.Here[0], r.Here[1]);
        r.Put("earth", 4e6);
        r.Run(1);
        b.Press("seat3");
        r.Run(1);
        r.Must(r.Seats() == "pilot belly", r.Seats());
        b.Press("seat2");
        r.Run(0.3);
        b.Press("seat2");
        r.Run(0.5);
        r.Must(r.Seats() == "pilot belly", "with two players 2 changes between mast and belly: " + r.Seats());
        b.Press("seat2");
        r.Run(0.5);
        r.Must(r.Seats() == "pilot mast", r.Seats());
        b.Hand.Look = () => b.G.World.BodyPos("sun");
        r.Run(2.5);
        var seen = b.Crew.Heads.Sees(b.G.World.BodyPos("sun"), Head.Mast);
        b.Hand.Look = null;
        r.Run(0.3);
        var before = View(b);
        a.Hold("rollLeft");
        double moved = 0, lowest = 0;
        for (var i = 0; i < 90; i++)
        {
            r.Step();
            var pitch = Degrees(b.Crew.My.AimPitch);
            if (pitch > -24.9) moved = Math.Max(moved, Degrees(View(b).AngleTo(before)));
            lowest = Math.Min(lowest, pitch);
        }
        r.Must(moved < 0.6, $"the picture turns along by {moved:F1}° although the head still has play (sun seen before: {seen})");
        r.Must(lowest > -25.6, $"nods down to {lowest:F1}°");
        r.Close(output, $"moved {moved:F2}°, nods to {lowest:F1}°");

        static DVec3 View(Mate c) => Ahead.Rotate(c.G.View.Quat);
    }

    // ---------- Power ----------

    [Fact]
    public void Power_for_beam_and_speed_with_a_pause_of_its_own()
    {
        var r = Deck(3);
        var (a, b, c) = Three(r);
        r.Put("moon", 8e5);
        r.Run(2);
        // While a bearing of the free exploring is taken nobody measures bodies; here only the beam counts.
        b.Story.Goal = new Core.Story.Goal { Kind = "wait" };
        b.Press("seat3");
        b.Hand.Look = () => DVec3.Zero;
        r.Run(3);
        var scan = b.C.Bench.Scan;
        r.Must(scan.Current?.Id == "body_moon" || scan.Has("body_moon"), "the moon is not in the beam: " + scan.Current?.Id);
        // A target of its own: the crew would report the moon as done again at once.
        scan.Done.Add("body_moon");
        var hits = 0;
        b.C.Run(() => scan.Add(new ScanPoint
        {
            // The ground below the ship.
            Id = "target", Pos = () => b.G.Ship.Pos.WithLength(b.G.World.Ref.R), Radius = 4e5, Range = () => 1e9, Label = () => "Target",
            // An entry that is open already.
            Log = "wis_danach",
            Done = () =>
            {
                hits++;
                scan.Done.Remove("target");
            },
        }));
        r.Run(0.5);
        b.Hold();
        r.Run(1.2);
        b.Hold("scan");
        var plain = Measured(8);
        c.Hold("up");
        r.Run(0.8);
        r.Must(b.Crew.Heads.Boost("beam") == 1.6 && a.Crew.Heads.Boost("beam", b.Crew.Me) == 1.6 && a.Crew.Heads.Boost("speed") == 1, "power does not arrive at the beam");
        r.Must(b.Read("gibt dir Kraft"), "whoever gets it reads nothing");
        var first = hits;
        r.Until(() => hits > first, 4, "does not measure");
        var fast = Measured(5);
        b.Hold();
        r.Must(Math.Abs(plain / fast - 1.6) < 0.15, $"measures in {plain:F2} s, with power in {fast:F2} s");

        c.Hold();
        r.Run(0.2);
        c.Hold("up");
        r.Run(2);
        r.Must(!r.Here.Exists(x => x.Crew.Heads.Boost("speed", a.Crew.Me) > 1), "a second gift before the pause is over");
        c.Hold();
        r.Run(8);
        r.Put("moon", 5e5);
        a.Hold("forward");
        r.Run(6);
        var before = Share(a);
        c.Hold("up");
        r.Run(1);
        c.Hold();
        r.Run(3);
        var after = Share(a);
        r.Must(a.Crew.Heads.Boost("speed") == 1.25 && after / before > 1.12, $"{after / before:F2} times as fast with power");
        r.Run(6);
        r.Must(a.Crew.Heads.Boost("speed") == 1, "the power does not end");
        r.Close(output, $"measures in {plain:F2} s, with power in {fast:F2} s, {after / before:F2} times as fast");

        // Mean of three in a row.
        double Measured(double limit)
        {
            var (n, t) = (hits, r.T);
            r.Until(() => hits >= n + 3, limit, "does not measure");
            return (r.T - t) / 3;
        }

        static double Share(Mate c) => c.G.Ship.Speed / c.C.Bench.Flight.Vlim(false);
    }

    [Fact]
    public void Power_of_others_is_checked()
    {
        var r = Deck(3);
        var (a, b, c) = Three(r);
        Give(a, 1, 0);
        Give(b, 9, 0);
        Give(b, 0, 7);
        Give(b, 1, 0);
        Give(b, 2, 2);
        r.Run(1);
        foreach (var slot in (int[])[0, 1, 2])
            foreach (var what in (string[])["beam", "cool", "speed"]) r.Must(c.Crew.Heads.Boost(what, slot) == 1, $"an invalid gift works: {what} at {slot}");
        for (var i = 0; i < 6; i++) Give(b, 0, 2);
        r.Run(1);
        r.Must(a.Crew.Heads.Boost("speed") > 1, "a valid gift does not work");
        var t = r.T;
        r.Until(() => a.Crew.Heads.Boost("speed") == 1, 20, "the power does not end");
        r.Must(r.T - t < 6.5, "given several times it lasts longer");
        r.Close(output);

        static void Give(Mate c, params double[] v) => c.C.Run(() => c.Crew.Event(EventKind.Power, v));
    }

    // ---------- Seats ----------

    [Fact]
    public void Seat_is_asked_for_and_given_without_a_jump_in_the_picture()
    {
        var r = Deck(3);
        var (a, b, c) = Three(r);
        r.Put("moon", 9e4);
        a.Hold(("forward", 0.6));
        r.Run(3);
        b.Press("seat1");
        r.Run(1);
        r.Must(a.Crew.Ui.Asking == "seat_swap", "the pilot is not asked: " + a.Crew.Ui.Asking);
        r.Must(a.Crew.Pilot, "the seat is gone without an answer");
        r.Run(10);
        r.Must(a.Crew.Pilot && b.Read("fliegt weiter") && !b.Crew.Signals(Signal.Seat).ContainsKey(b.Crew.Me), "no answer has to mean no");
        b.Press("seat1");
        r.Run(1);
        a.Hold(("forward", 0.6), ("interact", 1));
        r.Flown(b);
        a.Hold();
        b.Hold(("forward", 0.6));
        var (jump, last, v) = (0.0, c.G.Ship.Pos, c.G.Ship.Vel.Length);
        for (var i = 0; i < 60; i++)
        {
            r.Step();
            jump = Math.Max(jump, c.G.Ship.Pos.DistanceTo(last) - v / 30);
            last = c.G.Ship.Pos;
            v = Math.Max(v, c.G.Ship.Vel.Length);
        }
        r.Run(1);
        r.Must(r.Seats().StartsWith("mast pilot") && b.C.Bench.Flight.Cam == "cockpit" && a.Crew.Heads.On, $"afterwards: {r.Seats()}, {b.C.Bench.Flight.Cam}");
        r.Must(jump < v * 0.45 + 5, $"the ship jumps by {jump:F1} m at the third player (speed {v:F1} m/s)");
        r.Must(c.Read("fliegt jetzt"), "the others read nothing");
        r.Close(output, $"jump {jump:F1} m at {v:F0} m/s");
    }

    [Fact]
    public void Offering_the_controls()
    {
        var r = Deck(3);
        var (a, b, c) = Three(r);
        r.Put("moon", 9e4);
        r.Run(1);
        a.Press("seat3");
        r.Run(1);
        r.Must(a.Crew.Pilot && b.Read("gibt das Steuer ab") && c.Read("gibt das Steuer ab"), "the offer does not arrive");
        c.Press("seat1");
        r.Flown(c);
        r.Run(1);
        r.Must(r.Seats() == "belly mast pilot", "afterwards: " + r.Seats());
        c.Press("seat2");
        r.Run(1);
        c.Press("seat1");
        r.Run(1);
        a.Press("seat1");
        r.Run(1);
        r.Must(c.Crew.Pilot, "an offer taken back still counts");
        r.Close(output);
    }

    [Fact]
    public void Seat_changes_on_the_ground_and_on_a_cruise_but_not_close_above_the_ground()
    {
        var r = Deck(3);
        var (a, b, c) = Three(r);
        r.Put("moon", 200);
        r.Run(2);
        b.Press("seat1");
        r.Run(1);
        r.Must(!b.Crew.Signals(Signal.Seat).ContainsKey(b.Crew.Me) && b.Read("300 m"), "allowed below 300 m");
        r.Land();
        r.Run(1);
        b.Press("seat1");
        r.Run(1);
        a.Hold("interact");
        r.Flown(b);
        a.Hold();
        r.Run(1);
        r.Must(r.Here.TrueForAll(x => x.G.Ship.Landed), "no longer landed after the change");
        b.Hold("up");
        r.Run(6);
        b.Hold();
        r.Put("moon", 9e5);
        r.Run(1);
        Cruise(b, 40);
        r.Run(4);
        r.Must(r.Here.TrueForAll(x => x.G.Mode == "cruise") && a.Crew.Heads.On && c.Crew.Heads.On, "cruise: " + string.Join(' ', r.Here.Select(x => x.G.Mode)));
        c.Press("seat1");
        r.Run(1);
        b.Hold("interact");
        r.Flown(c);
        b.Hold();
        r.Run(2);
        r.Must(r.Here.TrueForAll(x => x.G.Mode == "cruise"), "the change breaks off the cruise");
        r.Until(() => Arrived(r), 60, "does not arrive");
        r.Run(2);
        r.Must(r.Here.TrueForAll(x => x.G.Ship.Pos.DistanceTo(c.G.Ship.Pos) < 100), "the ship differs after the cruise");
        r.Close(output);
    }

    private static void Cruise(Mate c, double seconds) => c.C.Run(() => c.Part<Cruise>("cruise").Start(new TravelTarget("mars"), seconds));
    private static bool Arrived(Round r) => r.Here.TrueForAll(x => x.G.Mode == "flight" && x.G.World.Ref.Id == "mars");

    [Theory]
    [InlineData("in free flight")]
    [InlineData("in the automatic landing")]
    [InlineData("on a cruise")]
    public void Pilot_is_lost(string when)
    {
        var r = Deck(3);
        var (a, b, c) = Three(r);
        r.Put("moon", 9e4);
        b.Press("seat1");
        r.Run(1);
        a.Hold("interact");
        r.Flown(b);
        a.Hold();
        var (landing, cruise) = (when == "in the automatic landing", when == "on a cruise");
        if (landing)
        {
            r.Put("moon", 350);
            b.C.Run(() => b.C.Bench.Flight.StartAuto(null));
            r.Run(6);
        }
        else if (cruise)
        {
            r.Put("moon", 9e5);
            r.Run(1);
            Cruise(b, 45);
            r.Run(6);
        }
        else
        {
            r.Put("moon", 9e4);
            b.Hold("forward");
            r.Run(4);
        }
        r.Drop(b, Going.Silent);
        r.Until(() => a.Crew.Pilot, cruise ? 26 : 12, "the host does not take over");
        r.Run(1);
        var down = landing && a.G.Ship.Landed;
        r.Must(c.Crew.Ui.Asking == "seat_free" || down, "nobody hears that the seat is free");
        r.Must(a.Read("Du hältst das Steuer") || down, "the host hears nothing");
        if (!landing && !cruise)
        {
            r.Run(4);
            r.Must(a.G.Ship.Speed < 5, $"the ship does not stop: {a.G.Ship.Speed:F1} m/s");
        }
        if (landing) r.Until(() => a.G.Ship.Landed && c.G.Ship.Landed, 60, "does not finish landing");
        // The free seat is an offer: taking it is enough.
        if (c.Crew.Ui.Asking == "seat_free") c.C.Run(() => c.Crew.Ui.Answer(true));
        else c.Press("seat1");
        if (landing)
        {
            r.Run(0.5);
            a.Hold("interact");
        }
        r.Flown(c);
        a.Hold();
        if (cruise)
        {
            r.Until(() => Arrived(r), 60, "does not arrive");
            r.Run(1);
        }
        r.Must(r.Here.TrueForAll(x => x.G.Ship.Pos.DistanceTo(c.G.Ship.Pos) < 200), "the ship differs afterwards");
        r.Must(c.Crew.Ui.Asking != "seat_free", "the offer stays after the change");
        r.Close(output);
    }

    // ---------- Finds ----------

    [Fact]
    public void Pilot_rolls_the_find_belongs_to_all_and_two_beams_count_double()
    {
        var r = Deck(3);
        var (a, b, c) = Three(r);
        r.Put("moon", 9e5);
        r.Run(1);
        Cruise(a, 60);
        r.Run(9);
        a.Hold("rollLeft");
        r.Run(2);
        a.Hold();
        r.Run(1.2);
        var roll = a.Part<Cruise>("cruise").Roll;
        r.Must(Math.Abs(roll) > 1.2, $"rolls only by {Degrees(roll):F1}°");
        foreach (var x in (Mate[])[b, c]) r.Must(Degrees(Up(x).AngleTo(Up(a))) < 1.5, $"slot {x.I} sees the hull {Degrees(Up(x).AngleTo(Up(a))):F1}° otherwise");
        foreach (var x in r.Here) x.Forget();
        var found = Start(r, FindId.FindErde, 12);
        r.Run(1.5);
        r.Must(a.Heads().Sights().Count == 2, $"the pilot knows {a.Heads().Sights().Count} wishes");
        r.Onto([b, c], x => x.G.World.BodyPos("earth"));
        r.Run(1);
        var receiver = b.Part<Receiver>("receiver");
        r.Must(receiver.On && receiver.Level > 0.3, "the head hears nothing");
        var t = r.T;
        b.Hold("scan");
        c.Hold("scan");
        r.Until(() => found.TrueForAll(x => x is { IsDone: true, Value: true }), 6, "nothing is found");
        var took = r.T - t;
        r.Must(took is > 0.8 and < 2, $"{took:F1} s with two");
        r.Run(6);
        r.Must(r.Here.TrueForAll(x => x.Read("Fund 1 von 7")), "not everybody reads the sentence");
        r.Must(r.Here.TrueForAll(x => x.Crew.Finds.Found.Contains(FindId.FindErde)) && receiver.Extra is null, "find or receiver not tidied up");
        b.Hold();
        c.Hold();
        r.Until(() => r.Here.TrueForAll(x => x.G.Mode == "flight"), 60, "does not arrive");
        r.Run(1.5);
        r.Must(r.Here.TrueForAll(x => Degrees(Up(x).AngleTo(Up(a))) < 1 && x.G.Ship.Pos.DistanceTo(a.G.Ship.Pos) < 50), "the ship lies differently after the cruise");
        r.Close(output, $"found in {took:F1} s, rolled by {Degrees(roll):F0}°");
    }

    private static List<GameTask<bool>> Start(Round r, FindId id, double seconds) => r.Here.ConvertAll(x => x.C.Run(() => x.Crew.Finds.Start(id, seconds)));

    [Fact]
    public void Find_takes_one_player_two_seconds_runs_out_and_is_known_to_a_late_one()
    {
        var r = Deck(2);
        var (a, b) = (r.Here[0], r.Here[1]);
        r.Put("moon", 9e5);
        r.Run(1);
        Cruise(a, 70);
        r.Run(9);
        // Free exploring offers a find of its own once per cruise; that one has to have come first everywhere.
        r.Until(() => r.Here.TrueForAll(x => x.Crew.Finds.Current is not null), 6, "no find of the free exploring");
        var found = Start(r, FindId.FindJupiter, 5);
        r.Run(7);
        r.Must(
            found.TrueForAll(x => x is { IsDone: true, Value: false }) && r.Here.TrueForAll(x => x.Crew.Finds.Current is null && x.Part<Receiver>("receiver").Extra is null),
            "does not end without a beam: " + string.Join(", ", r.Here.Select(x => x.Crew.Finds.Current)));
        found = Start(r, FindId.FindSonne, 12);
        DVec3 Sun() => b.G.World.BodyPos("sun");
        for (var i = 0; i < 40 && b.Crew.Heads.Seer(Sun()) is null; i++)
        {
            a.Hold("rollLeft");
            r.Run(0.25);
        }
        a.Hold();
        r.Must(b.Crew.Heads.Seer(Sun()) is not null, "no free view, not even by rolling");
        r.Onto([b], _ => Sun());
        var t = r.T;
        b.Hold("scan");
        r.Until(() => found.TrueForAll(x => x is { IsDone: true, Value: true }), 6, "nothing is found");
        var took = r.T - t;
        r.Must(took is > 1.7 and < 3, $"{took:F1} s alone");
        b.Hold();
        var late = r.Late(new Player { Name = "Ann", Who = Who.Kim, Style = Style.Hand });
        r.Run(6);
        r.Must(late.Crew.Finds.Found.Contains(FindId.FindSonne) && !late.Crew.Finds.Found.Contains(FindId.FindJupiter), "the late one does not know the find");
        r.Must(!late.Read("Fund "), "the late one is told an old find");
        r.Close(output, $"found in {took:F1} s");
    }

    // ---------- Landing marks ----------

    /// <summary>Everything leans by a good 20°.</summary>
    private sealed class Slope(ITerrain ground) : ITerrain
    {
        public double HeightAt(in DVec3 dir) => ground.HeightAt(dir);
        public double Altitude(in DVec3 pos) => ground.Altitude(pos);
        public DVec3 NormalAt(in DVec3 pos, double eps = 1) => pos.Normalized().AddScaled(DVec3.UnitY, 0.4).Normalized();
        public int Pending => ground.Pending;
        public int Drawn => ground.Drawn;
        public bool NearReady => ground.NearReady;
        public double? SeaLevel => ground.SeaLevel;
    }

    [Fact]
    public void Landing_mark_is_judged_and_the_automatic_goes_there()
    {
        var r = Deck(3);
        var (a, b, _) = Three(r);
        r.Put("moon", 900);
        r.Run(2);
        foreach (var x in r.Here) x.Forget();
        var mark = Near(120, 40);
        r.Must(Take(mark).TrueForAll(x => x), "level ground refused");
        r.Must(b.Read("Flach genug") && a.Read("Hier landen"), $"no verdict: {b.Notes()} | {a.Notes()}");
        var ground = r.Here.ConvertAll(x => x.G.Terrain!);
        for (var i = 0; i < 3; i++) r.Here[i].G.Terrain = new Slope(ground[i]);
        r.Must(Take(Near(-90, 0)).TrueForAll(x => !x) && b.Read("Zu steil") && !a.Read("Zu steil"), "steep ground counts");
        for (var i = 0; i < 3; i++) r.Here[i].G.Terrain = ground[i];
        r.Land();
        var beside = a.G.Ship.Pos.AngleTo(mark) * a.G.World.Ref.R;
        r.Must(beside < 12, $"lands {beside:F1} m beside the mark");
        r.Must(r.Here.TrueForAll(x => x.Read("neben der Marke") || x.Read("Genau auf der Marke")), "no sentence after touching down");
        r.Must(r.Here.TrueForAll(x => x.Crew.Mark.Landing() is null), "the mark stays");
        r.Close(output, $"{beside:F1} m beside the mark");

        DVec3 Near(double east, double north)
        {
            var u = a.G.Ship.Pos.Normalized();
            var x = new DVec3(u.Z, 0, -u.X).Normalized();
            return a.G.Ship.Pos.AddScaled(x, east).AddScaled(u.Cross(x), north).WithLength(a.G.World.Ref.R);
        }

        List<bool> Take(DVec3 p) => r.Here.ConvertAll(x => x.C.Run(() => x.Crew.Mark.Take(b.Crew.Me, p)));
    }

    [Fact]
    public void Landing_mark_by_key_is_the_same_place_for_all()
    {
        var r = Deck(3);
        var (a, b, c) = Three(r);
        r.Put("moon", 900);
        r.Run(2);
        foreach (var x in r.Here) x.Forget();
        b.Press("seat3");
        r.Run(1);
        var u = a.G.Ship.Pos.Normalized();
        var goal = a.G.Ship.Pos.AddScaled(new DVec3(u.Z, 0, -u.X).Normalized(), 200).WithLength(a.G.World.Ref.R + a.G.Terrain!.HeightAt(u));
        b.Hand.Look = () => goal;
        r.Until(() => Ahead.Rotate(b.G.View.Quat).AngleTo(goal - b.G.View.Pos) < 0.02, 8, "does not look there");
        r.Run(1);
        b.Press("mark");
        r.Run(1.5);
        var marks = r.Here.ConvertAll(x => x.Crew.Mark.Landing()?.Invoke());
        r.Must(marks.TrueForAll(x => x is not null), "does not arrive at everybody: " + string.Join(' ', marks));
        var apart = marks.Max(x => marks[0]!.Value.DistanceTo(x!.Value));
        var beside = marks[0]!.Value.DistanceTo(goal);
        r.Must(apart < 0.5, $"{apart:F2} m apart");
        r.Must(beside < 60, $"{beside:F1} m beside the target");
        r.Must(b.Read("Flach genug") && !b.Read("Hier landen") && a.Read("Jo: Hier landen") && c.Read("Jo: Hier landen"), "the verdict goes to the wrong ones");
        r.Close(output, $"{apart:F3} m apart, {beside:F1} m beside the target");
    }

    [Fact]
    public void Everybody_flies_in_turn_after_a_mission()
    {
        var r = Deck(3);
        var (a, b, c) = Three(r);
        r.Put("moon", 9e4);
        r.Run(1);
        Rotate();
        r.Must(c.Read("Jo fliegt weiter") && b.Read("Du fliegst weiter"), "the proposal does not arrive");
        r.Run(9);
        r.Must(b.Crew.Pilot, "the next one does not fly: " + r.Seats());
        r.Run(6);
        Rotate();
        r.Must(a.Crew.Ui.Asking == "seat_keep", "is not asked");
        a.Hold("interact");
        r.Run(1);
        a.Hold();
        r.Run(12);
        r.Must(b.Crew.Pilot && b.Read("bleibt"), "the objection does not count: " + r.Seats());
        r.Must(r.Here.TrueForAll(x => x.Crew.Signals(Signal.Rot).Count == 0), "signals stay");
        r.Close(output);

        void Rotate()
        {
            foreach (var x in r.Here)
            {
                x.Forget();
                x.C.Run(() => { _ = x.Crew.Seats.Rotate(); });
            }
            r.Run(2);
        }
    }
}
