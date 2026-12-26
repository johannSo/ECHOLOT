using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Tests.Crew;

/// <summary>The co-op hooks in flight and cruise with two computers, joined by hand instead of a network (CREW.md 3.8, 4, 5.7).</summary>
public class JourneyTests
{
    /// <summary>Pilot and guest; what the pilot puts into the feeds arrives at the guest one frame later.</summary>
    private sealed class Pair
    {
        public PartBench Pilot { get; } = new(2, 0);
        public PartBench Guest { get; } = new(2, 1);
        public bool Cut { get; set; }

        public Pair()
        {
            Pilot.Crew[1].Station = Station.Mast;
            Run(0.2);
        }

        public void Run(double seconds, Action? each = null)
        {
            for (var i = 0; i < (int)Math.Round(seconds / PartBench.Dt); i++)
            {
                Pilot.Step();
                if (!Cut)
                {
                    Guest.Crew.Put(Feeds.Cruise, Pilot.Crew.Feed(Feeds.Cruise));
                    Guest.Crew.Put(Feeds.Ship, Shown());
                }
                Guest.Step();
                each?.Invoke();
            }
        }

        private ShipPacket Shown()
        {
            var s = Pilot.G.Ship;
            var c = Pilot.G.Get<Cruise>("cruise")!;
            return new ShipPacket { T = Pilot.Crew.Clock, Ref = Pilot.G.World.Ref.Id, Cruise = c.Active, Rate = new DVec3(0, 0, c.Roll), Pos = s.Pos, Quat = s.Quat, Auto = Pilot.Flight.Auto is not null };
        }
    }

    private static Cruise Cruise(PartBench b) => b.G.Get<Cruise>("cruise")!;

    [Fact]
    public void EverybodyFliesTheSameCruise()
    {
        var p = new Pair();
        Assert.False(Cruise(p.Guest).Start(new TravelTarget("mars"), 20));
        Assert.True(Cruise(p.Pilot).Start(new TravelTarget("mars"), 20));
        double far = 0, turned = 0;
        p.Pilot.Keys["rollLeft"] = 1;
        p.Run(15, () =>
        {
            Assert.Equal(p.Pilot.G.Mode, p.Guest.G.Mode);
            if (p.Pilot.G.World.Ref.Id != p.Guest.G.World.Ref.Id) return;
            var (a, b) = (p.Pilot.G, p.Guest.G);
            Assert.Equal(a.World.Jd, b.World.Jd, 4);
            far = Math.Max(far, a.Ship.Pos.DistanceTo(b.Ship.Pos) / Math.Max(1e6, Cruise(p.Pilot).Remaining));
            turned = Math.Max(turned, a.Ship.Quat.AngleTo(b.Ship.Quat));
        });
        Assert.True(far < 0.05, $"{far}");
        // The roll arrives with the delay of the smoothing.
        Assert.InRange(turned, 0.01, 0.35);
        Assert.True(Math.Abs(Cruise(p.Pilot).Roll) > 0.5);
        p.Pilot.Keys.Clear();
        p.Pilot.G.SurfaceReady = p.Guest.G.SurfaceReady = true;
        p.Pilot.G.SurfaceId = p.Guest.G.SurfaceId = "mars";
        p.Run(7);
        Assert.Equal("flight", p.Pilot.G.Mode);
        Assert.Equal("flight", p.Guest.G.Mode);
        Assert.Equal("mars", p.Guest.G.World.Ref.Id);
        Assert.True(p.Pilot.G.Ship.Pos.DistanceTo(p.Guest.G.Ship.Pos) < 1, $"{p.Pilot.G.Ship.Pos.DistanceTo(p.Guest.G.Ship.Pos)} m");
        Assert.True(p.Pilot.G.Ship.Quat.AngleTo(p.Guest.G.Ship.Quat) < 1e-3);
        // Not flown again, and the packet goes away.
        p.Run(5);
        Assert.Equal("flight", p.Guest.G.Mode);
        Assert.Null(p.Pilot.Crew.Feed(Feeds.Cruise));
    }

    /// <summary>Whoever reloads in the middle of a cruise is where the others are.</summary>
    [Fact]
    public void ALatecomerJoinsAtTheSamePoint()
    {
        var p = new Pair { Cut = true };
        Cruise(p.Pilot).Start(new TravelTarget("mars"), 20);
        p.Run(6);
        Assert.Equal("flight", p.Guest.G.Mode);
        p.Cut = false;
        p.Run(0.5);
        Assert.Equal("cruise", p.Guest.G.Mode);
        Assert.Equal(Cruise(p.Pilot).Progress, Cruise(p.Guest).Progress, 2);
    }

    [Fact]
    public void AHostilePacketStartsNothing()
    {
        var b = new PartBench(2, 1);
        b.Run(0.2);
        CruisePacket[] wrong =
        [
            new(5, "moon", "nowhere", null, b.Crew.Clock, 20, b.G.World.Jd, 1, b.G.Ship.Pos, b.G.Ship.Quat), new(6, "", "mars", null, b.Crew.Clock, 20, b.G.World.Jd, 1, b.G.Ship.Pos, b.G.Ship.Quat),
        ];
        foreach (var c in wrong)
        {
            b.Crew.Put(Feeds.Cruise, c);
            b.Run(0.5);
            Assert.Equal("flight", b.G.Mode);
        }
    }

    [Fact]
    public void ThePilotsLandingAutopilotIsOnlyShown()
    {
        var p = new Pair();
        p.Pilot.Flight.StartAuto(null);
        p.Run(0.2);
        // Too high above the ground in this bench: whatever the pilot has, the guest shows it as somebody else's.
        Assert.Equal(p.Pilot.Flight.Auto is not null, p.Guest.Flight.Auto is not null);
        p.Guest.Crew.Put(Feeds.Ship, new ShipPacket { T = p.Guest.Crew.Clock, Ref = "moon", Auto = true, Pos = p.Guest.G.Ship.Pos, Quat = p.Guest.G.Ship.Quat, Shake = 0.3 });
        p.Guest.Step();
        Assert.True(p.Guest.Flight.Auto!.Remote);
        Assert.True(p.Guest.Flight.Shake > 0.2);
        // If the seat comes to the guest now, an autopilot of its own takes over.
        p.Guest.Crew.GiveSeat(1);
        p.Guest.Step();
        Assert.False(p.Guest.Flight.Auto?.Remote ?? false);
    }

    [Fact]
    public void ControlsOfTheOthersDoNotFlyTheShip()
    {
        var b = new PartBench(2, 1, alt: 9e4);
        b.Run(0.2);
        var at = b.G.Ship.Pos;
        b.Keys["forward"] = b.Keys["up"] = 1;
        b.Run(3);
        Assert.True(b.G.Ship.Pos.DistanceTo(at) < 1e-6);
        // Touching down and lifting off are seen by everybody.
        List<string> events = [];
        foreach (var name in (string[])["touchdown", "liftoff", "gear", "lights"]) b.G.Events.On(name, _ => events.Add(name));
        b.Crew.ShipShown = () =>
        {
            b.G.Ship.Landed = true;
            b.G.Ship.GearTarget = 1;
            return true;
        };
        b.Step();
        Assert.Equal(["touchdown", "gear"], events);
        b.Crew.ShipShown = () =>
        {
            b.G.Ship.Landed = false;
            return true;
        };
        b.Step();
        Assert.Equal("liftoff", events[^1]);
    }

    [Fact]
    public void ScanAndReceiverServeTheHeads()
    {
        var b = new PartBench(2, 1);
        b.Run(0.2);
        b.G.SetMode("cruise");
        var receiver = b.G.Get<Receiver>("receiver")!;
        receiver.Extra = new SoundSource { Pos = () => b.G.World.BodyPos("sun"), Strength = 0.75, Tone = true };
        receiver.Toggle(true);
        b.Heads.Chase = b.G.World.BodyPos("sun");
        b.Before = () => b.Heads.Chase = b.G.World.BodyPos("sun");
        b.G.Ship.Quat = DQuat.FromUnitVectors(new DVec3(0, 0.6, -0.8), (b.G.World.BodyPos("sun") - b.G.Ship.Pos).Normalized());
        b.Run(4);
        Assert.True(receiver.Tone);
        Assert.True(receiver.Level > 0.4, $"{receiver.Level}");
        // A story source goes first.
        receiver.Source = new SoundSource { Pos = () => -b.G.World.BodyPos("sun"), Strength = 1 };
        b.Run(1);
        Assert.False(receiver.Tone);
    }

    /// <summary>All parts of the crew in every place where they run, at the controls and at a head, on foot and on a cruise.</summary>
    [Theory]
    [InlineData(0, "flight")]
    [InlineData(1, "flight")]
    [InlineData(1, "cruise")]
    [InlineData(1, "eva")]
    public void PartsDoNotAllocatePerFrame(int me, string mode)
    {
        var b = new PartBench(3, me, height: _ => 0);
        b.Crew[2].Station = Station.Stern;
        b.Run(1);
        if (mode == "eva")
        {
            b.G.Ship.Landed = true;
            b.G.Ship.Pos = b.Ground(0, 0, 2);
            b.Outside(0, 25);
            b.Friend(2, b.Ground(0, 40));
            b.Run(1);
        }
        else b.G.SetMode(mode);
        IGameSystem[] parts = [b.Crew.Heads, b.Crew.Seats, b.Crew.Finds, b.Crew.Mark, b.Crew.Capsules, b.Crew.Cabin, b.Crew.Help, b.Crew.Pings];
        b.Run(1);
        foreach (var part in parts)
        {
            part.Update(PartBench.Dt);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 50; i++)
            {
                part.Update(PartBench.Dt);
                part.Late(PartBench.Dt);
            }
            Assert.True(GC.GetAllocatedBytesForCurrentThread() == before, $"{part.Name} in {mode}: {GC.GetAllocatedBytesForCurrentThread() - before} bytes");
        }
    }
}
