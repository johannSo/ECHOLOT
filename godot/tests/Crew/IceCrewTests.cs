using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Tests.Crew;

/// <summary>The rules of src/crew/icecrew.ts and the crew branches of src/game/ice.ts one by one (CREW.md 4, 6.2); whole fights are in <see cref="IceSuiteTests"/>.</summary>
[Collection("Language")]
public sealed class IceCrewTests
{
    private const double Dt = PartBench.Dt;
    private static readonly Station[] Places = [Station.Pilot, Station.Mast, Station.Belly, Station.Stern];

    /// <summary>High above Enceladus: slot 0 flies, 1 to 3 sit at mast, belly and stern.</summary>
    private sealed class Plume
    {
        public readonly PartBench B;
        public readonly IceFight Ice;
        public readonly IceCrew Team;
        public readonly List<IceEvent> Log = [];
        public DVec3 Center;
        public FakeCrew Crew => B.Crew;
        public double Now => Crew.Clock;

        public Plume(int players = 3, int me = 1, bool host = false, string resist = "normal")
        {
            B = new PartBench(players, me, body: "enceladus", alt: 14000);
            for (var i = 0; i < players; i++) Crew[i].Station = Places[i];
            Crew.Host = host;
            B.G.Settings.Resist = resist;
            Team = (IceCrew)Crew.IceCrew;
            Ice = B.G.Get<IceFight>("ice")!;
            B.G.InsertBefore("story", Team);
            B.G.Events.On<IceEvent>("ice", Log.Add);
            B.Run(0.2);
            Center = B.G.Ship.Pos;
        }

        public Plume Begin(double shield = 0)
        {
            Ice.Begin(() => Center, shield);
            return this;
        }

        public int Count(string kind) => Log.Count(e => e.Kind == kind);
        public IcePiece? Live => Ice.Pieces.FirstOrDefault(p => p.Live);
        public int IndexOf(IcePiece p) => ((IList<IcePiece>)Ice.Pieces).IndexOf(p);

        public bool Until(Func<bool> condition, double seconds)
        {
            for (double t = 0; t < seconds; t += Dt)
            {
                if (condition()) return true;
                B.Step();
            }
            return condition();
        }

        /// <summary>Waits for a piece; as the host, or thrown by <see cref="Throw"/>.</summary>
        public IcePiece First()
        {
            Assert.True(Until(() => Live is not null, 6), "no ice came");
            return Live!;
        }

        /// <summary>Blows apart whatever has been there for more than a second.</summary>
        public void Clean()
        {
            foreach (var p in Ice.Pieces) if (p.Live && p.Age > 1) p.Point.Beam!(2);
        }

        /// <summary>What the host says.</summary>
        public IcePacket Hear(string state = "läuft", double? t = null, int live = 0, double? sample = null, int hits = 0, int broken = 0)
        {
            var p = new IcePacket { State = state, Live = live, T = t ?? Ice.T, Sample = sample ?? Ice.Sample, Hits = hits, Broken = broken };
            Crew.Put(Feeds.Ice, p);
            return p;
        }

        /// <summary>The host has thrown this piece so many seconds ago, straight at the bow.</summary>
        public IcePacketPiece Throw(int slot = 0, double age = 0, bool big = false, DVec3? dir = null)
        {
            var d = (dir ?? new DVec3(0, 0, -1)).Rotate(B.G.Ship.Quat);
            var off = d * IceRules.Far;
            var p = new IcePacketPiece(slot, big, 4711, Now - age, off, (d * 9 - off) / IceRules.Eta, big ? 8 : 4);
            Crew.Put(Feeds.Pieces, [p]);
            return p;
        }

        /// <summary>Beam of somebody else on piece k, as their packet says it.</summary>
        public void Beam(int slot, int k, double fill, bool scanning = true)
        {
            Crew[slot].Beam = k + 1;
            Crew[slot].Fill = fill;
            Crew.Shown[slot] = new Figure { Scanning = scanning };
        }
    }

    // ---------- Plan and share ----------

    [Theory]
    [InlineData(1, 11, "2.500 5.433 8.367 11.300 14.700 17.633 20.567 23.500 26.900 31.300 35.700 42.000 45.636 49.273B 52.909 56.545 60.182B")]
    [InlineData(2, 14, "2.500 3.050 6.900 7.450B 11.300 14.700 15.250B 19.100 19.650B 23.500 26.900 27.450B 32.767 33.317B 42.000 44.857 47.714B 50.571 53.429 56.286B 59.143 62.000")]
    [InlineData(3, 18, "2.500 3.050 3.600 8.367 8.917B 9.467 14.700 15.250B 15.800 20.567 21.117B 21.667 26.900 27.450B 28.000 32.767 33.317B 33.867 42.000 44.222 46.444B 48.667 50.889 53.111B 55.333 57.556 59.778B 62.000")]
    [InlineData(4, 22, "2.500 3.050 3.600 4.150 8.367 8.917B 9.467 10.017 14.700 15.250B 15.800 16.350 20.567 21.117B 21.667 26.900 27.450B 28.000 28.550 32.767 33.317B 33.867 42.000 43.818 45.636B 47.455 49.273 51.091B 52.909 54.727 56.545B 58.364 60.182 62.000B")]
    public void Plan_by_head_count(int players, int ice, string plan)
    {
        // The moments are those of the browser version.
        var p = new Plume(players, me: 0).Begin();
        Assert.Equal(ice, p.Team.Plan.Count(w => w.At < 42));
        Assert.Equal(plan, string.Join(' ', p.Team.Plan.Select(w => FormattableString.Invariant($"{w.At:F3}") + (w.Big ? "B" : ""))));
    }

    [Fact]
    public void Everybody_gets_ice_in_turn_where_their_head_sees_it()
    {
        var p = new Plume(4, me: 0, host: true).Begin();
        var places = new List<DVec3>();
        p.B.G.Events.On<IceEvent>("ice", e =>
        {
            if (e is { Kind: "spawn", Pos: { } at }) places.Add((at - p.B.G.Ship.Pos).Normalized().Rotate(p.B.G.Ship.Quat.Inverse()));
        });
        p.B.Before = p.Clean;
        p.Until(() => places.Count >= 8, 14);
        Assert.Equal(8, places.Count);
        for (var i = 0; i < 8; i++)
        {
            var d = places[i];
            var middle = Math.Acos(MathX.Clamp(-d.Z, -1, 1)) / MathX.Deg;
            var pitch = Math.Asin(d.Y);
            Assert.True(middle < 112, $"{i}: {middle:F0}° beside the nose");
            if (i % 4 == 0) Assert.True(middle < 25.1, $"{i}: for the pilot, but {middle:F0}° beside the nose");
            if (i % 4 == 1) Assert.InRange(pitch, 0.19, 1.06);
            if (i % 4 == 2) Assert.InRange(pitch, -0.81, -0.02);
            if (i % 4 == 3) Assert.True(middle > 55, $"{i}: for the stern, but {middle:F0}° beside the nose");
            if (i % 4 > 0) Assert.True(p.Crew.Heads.Sees(p.B.G.Ship.Pos.AddScaled(d.Rotate(p.B.G.Ship.Quat), IceRules.Far), (Head)(i % 4 - 1)));
        }
    }

    [Fact]
    public void Two_players_have_ice_no_further_than_70_degrees_beside_the_nose()
    {
        var p = new Plume(2, me: 0, host: true).Begin();
        var most = 0.0;
        p.B.G.Events.On<IceEvent>("ice", e =>
        {
            if (e is { Kind: "spawn", Pos: { } at }) most = Math.Max(most, (at - p.B.G.Ship.Pos).AngleTo(new DVec3(0, 0, -1).Rotate(p.B.G.Ship.Quat)) / MathX.Deg);
        });
        p.B.Run(35);
        Assert.InRange(most, 25, 71.5);
    }

    [Fact]
    public void Somebody_leaves_there_is_less_ice_from_then_on()
    {
        var p = new Plume(4, me: 0, host: true).Begin();
        p.B.Before = p.Clean;
        p.B.Run(12);
        var before = p.Count("spawn");
        Assert.Equal(8, before);
        p.Crew[2].Lost = p.Crew[3].Lost = true;
        p.B.Run(24.5);
        // 14 more are planned until second 36; scale 14 of 22 leaves about 9 of them.
        Assert.InRange(p.Count("spawn") - before, 8, 10);
    }

    [Fact]
    public void Free_head_and_my_sky_as_a_line()
    {
        var p = new Plume(4, me: 3);
        p.Crew[3].Station = Station.Stern;
        p.B.Step();
        Assert.Null(p.Team.Free);
        Assert.Equal("Dein Himmel: alles hinten", p.Team.Sky());
        p.Crew[2].Station = Station.Mast;
        p.Crew[3].Station = Station.Mast;
        Assert.Equal(Head.Belly, p.Team.Free);
        Assert.Equal("Bea sitzt schon hier. Unten ist noch frei: 3", p.Team.Sky());
        p.Crew[2].Station = Station.Belly;
        Assert.Equal("Bea sitzt schon hier. Hinten ist noch frei: 4", p.Team.Sky());
        // Whoever was there first stays.
        p.Crew[1].Station = Station.Stern;
        p.Crew[2].Station = Station.Belly;
        Assert.Null(p.Team.Free);
        Assert.Equal("Dein Himmel: alles oben", p.Team.Sky());
        p.Crew[3].Station = Station.Pilot;
        Assert.Null(p.Team.Sky());
    }

    // ---------- Beams ----------

    [Fact]
    public void Several_beams_on_one_piece()
    {
        // The strongest counts in full, the others with what they add: 1, 1.6, 2.1, 2.5.
        var p = new Plume(4, me: 1, host: true).Begin();
        var x = p.First();
        var k = p.IndexOf(x);
        p.B.Run(0.7);
        p.Beam(0, k, 0.4);
        p.B.Step();
        Assert.Equal(0.4, x.Crack, 1e-9);
        p.Beam(2, k, 0.2);
        p.B.Step();
        Assert.Equal(0.4 + 0.2 * 0.6, x.Crack, 1e-9);
        p.Beam(3, k, 0.3);
        p.B.Step();
        Assert.Equal(0.4 + 0.3 * 0.6 + 0.2 * 0.5, x.Crack, 1e-9);
        x.Point.Beam!(0.05);
        Assert.Equal(0.4 + 0.3 * 0.6 + 0.2 * 0.5 + 0.1 * 0.4, x.Crack, 1e-9);
        Assert.Equal(x.Crack, p.Team.Fill(k + 1));
        Assert.Equal(0, p.Team.Fill(0));
        Assert.Equal(0, p.Team.Fill(7));
        // What was once done stays, even if the beam goes elsewhere.
        var done = x.Crack;
        p.Crew[0].Beam = 0;
        p.B.Step();
        Assert.Equal(done, x.Crack);
    }

    [Fact]
    public void Beams_of_the_others_from_their_heads_and_mine_from_my_head()
    {
        var p = new Plume(4, me: 1, host: true).Begin();
        var x = p.First();
        var k = p.IndexOf(x);
        var ship = p.B.G.Ship;
        p.Beam(0, k, 0.1);
        p.Beam(2, k, 0.1);
        p.Beam(3, k, 0.1, scanning: false);
        p.B.Step();
        Assert.Equal(2, p.Team.Rays.Count);
        Assert.All(p.Team.Rays, r => Assert.Same(x, r.To));
        // The pilot's comes from the bow.
        Assert.Equal(0, p.Team.Rays[0].From.DistanceTo(new DVec3(0, -1.7, -7.6).Rotate(ship.Quat)), 1e-6);
        var pose = p.Crew.Heads.Pose(2)!.Value;
        Assert.Equal(0, p.Team.Rays[1].From.DistanceTo(pose.Pos + new DVec3(0, -0.5, 0).Rotate(pose.Quat) - ship.Pos), 1e-6);
        Assert.True(x.Glow >= 0.89);
        var v = p.B.G.View;
        Assert.Equal(0, p.Team.Muzzle!.Value.DistanceTo(v.Pos + new DVec3(0, -0.5, 0).Rotate(v.Quat) - ship.Pos), 1e-6);
        // For the picture.
        Assert.True(p.Ice.Debris!.Others[0].Strength > 0.02);
        Assert.Equal(p.Team.Rays[1].From, p.Ice.Debris.Others[1].From);
        Assert.Equal(x.Offset, p.Ice.Debris.Others[1].To);
        Assert.Equal(0, p.Ice.Debris.Others[2].Strength);
        p.Crew[0].Beam = p.Crew[2].Beam = 0;
        p.B.Run(0.5);
        Assert.Empty(p.Team.Rays);
        Assert.True(p.Ice.Debris.Others[0].Strength < 0.02);
        // Somebody lost does not shoot.
        p.Beam(2, k, 0.1);
        p.Crew[2].Lost = true;
        p.B.Step();
        Assert.Empty(p.Team.Rays);
    }

    [Fact]
    public void Muzzle_is_the_bow_for_the_pilot()
    {
        var p = new Plume(2, me: 0, host: true).Begin();
        Assert.Null(p.Team.Muzzle);
        var x = p.First();
        for (var i = 0; i < 5; i++)
        {
            if (x.Live) x.Point.Beam!(0.01);
            p.B.Step();
        }
        Assert.True(p.Ice.Debris!.Ray > 0.02);
        Assert.Equal(0, p.Ice.Debris.RayFrom.DistanceTo(new DVec3(0, -1.7, -7.6).Rotate(p.B.G.Ship.Quat)), 1e-6);
    }

    // ---------- Who computes what ----------

    [Fact]
    public void The_host_throws_and_a_guest_only_listens()
    {
        var p = new Plume(3, me: 1).Begin();
        p.B.Run(5);
        Assert.Equal(0, p.Count("spawn"));
        var x = p.Throw(slot: 2, age: 1);
        p.Hear(live: 1 << 2);
        p.B.Step();
        Assert.Equal(1, p.Count("spawn"));
        var piece = p.Ice.Pieces[2];
        Assert.True(piece.Live);
        Assert.Equal(x.R, piece.R);
        // The path follows from the clock of the crew alone.
        var age = p.Now - x.T0;
        Assert.Equal(0, piece.Offset.DistanceTo(x.Off.AddScaled(x.Vel, age)), 1e-6);
        Assert.Equal(IceRules.Eta - age, piece.Left, 1e-6);
        // The same piece again is no new one.
        p.Hear(live: 1 << 2);
        p.B.Run(0.5);
        Assert.Equal(1, p.Count("spawn"));
    }

    [Fact]
    public void Host_and_guest_see_the_same_path_and_the_same_tumbling()
    {
        var host = new Plume(3, me: 0, host: true).Begin();
        var a = host.First();
        host.B.Run(1);
        var guest = new Plume(3, me: 1).Begin();
        guest.Crew.Clock = host.Crew.Clock - Dt;
        guest.B.G.Ship.Quat = host.B.G.Ship.Quat;
        guest.Crew.Put(Feeds.Pieces, [.. host.Crew.Feed(Feeds.Pieces)!]);
        guest.Hear(live: host.Crew.Feed(Feeds.Ice)!.Live, t: host.Ice.T);
        guest.B.Step();
        var b = guest.Ice.Pieces[host.IndexOf(a)];
        Assert.True(b.Live);
        Assert.Equal(0, a.Offset.DistanceTo(b.Offset), 1e-6);
        Assert.Equal(0, a.Quat.AngleTo(b.Quat), 1e-6);
        Assert.Equal((a.Seed, a.R, a.Big), (b.Seed, b.R, b.Big));
    }

    [Fact]
    public void A_guest_blows_a_piece_apart_and_tells_so_until_the_host_knows()
    {
        var p = new Plume(3, me: 1).Begin();
        p.Hear(live: 1);
        p.Throw();
        p.B.Step();
        var x = p.Ice.Pieces[0];
        x.Point.Beam!(0.3);
        p.B.Step();
        Assert.Equal((1, 0.6), (p.Crew.My.Beam, Math.Round(p.Crew.My.Fill, 9)));
        Assert.Equal(1, p.Count("crack"));
        x.Point.Beam!(0.25);
        Assert.False(x.Live);
        Assert.Equal(1, p.Count("break"));
        // Not counted here: the host does.
        Assert.Equal(0, p.Ice.Broken);
        p.B.Run(0.5);
        Assert.Equal((1, 1.0), (p.Crew.My.Beam, p.Crew.My.Fill));
        p.Hear(live: 0, broken: 1);
        p.B.Step();
        Assert.Equal((0, 0.0), (p.Crew.My.Beam, p.Crew.My.Fill));
        Assert.Equal(1, p.Ice.Broken);
        Assert.Equal(1, p.Count("break"));
    }

    [Fact]
    public void The_host_stays_silent_the_claim_ends_by_itself()
    {
        var p = new Plume(3, me: 1).Begin();
        p.Hear(live: 1);
        p.Throw();
        p.B.Step();
        p.Ice.Pieces[0].Point.Beam!(0.6);
        p.B.Run(0.7);
        Assert.Equal(1, p.Crew.My.Beam);
        p.B.Run(0.3);
        Assert.Equal(0, p.Crew.My.Beam);
    }

    [Fact]
    public void Another_one_has_blown_it_apart()
    {
        var p = new Plume(3, me: 1).Begin();
        p.Hear(live: 1);
        p.Throw();
        p.B.Run(1);
        Assert.True(p.Ice.Pieces[0].Live);
        p.Hear(live: 0, broken: 1);
        p.B.Step();
        Assert.False(p.Ice.Pieces[0].Live);
        Assert.Equal((1, 0), (p.Count("break"), p.Count("hit")));
    }

    // ---------- At the hull ----------

    [Fact]
    public void A_hit_costs_15_percent_and_the_host_says_so()
    {
        var p = new Plume(2, me: 1, host: true).Begin();
        p.First();
        double before = 0;
        Assert.True(p.Until(() =>
        {
            if (p.Count("hit") > 0) return true;
            before = p.Ice.Sample;
            return false;
        }, 12));
        Assert.Equal(1, p.Ice.Hits);
        Assert.Equal(Math.Min(before, 0.15), before - p.Ice.Sample, 0.003);
    }

    [Fact]
    public void Calm_host_no_loss()
    {
        var p = new Plume(2, me: 1, host: true, resist: "ruhig").Begin();
        Assert.True(p.Until(() => p.Count("hit") > 0, 14));
        Assert.Equal(p.Ice.T / IceRules.Fill, p.Ice.Sample, 1e-6);
    }

    [Fact]
    public void The_host_waits_what_a_beam_has_done_that_was_on_it_to_the_end()
    {
        var p = new Plume(2, me: 0, host: true).Begin();
        var x = p.First();
        var k = p.IndexOf(x);
        p.Until(() => x.Left < 0.4, 9);
        p.Beam(1, k, 0.8);
        Assert.True(p.Until(() => !x.Live, 1));
        Assert.Equal(0, p.Count("hit"));
        // The slot is not free yet, the others still see it as running.
        Assert.Equal(1 << k, p.Crew.Feed(Feeds.Ice)!.Live & (1 << k));
        p.Beam(1, k, 1);
        p.B.Step();
        Assert.Equal((1, 0), (p.Ice.Broken, p.Ice.Hits));
        p.B.Run(0.4);
        Assert.Equal((1, 0), (p.Ice.Broken, p.Ice.Hits));

        // Without a word it counts as a hit after 0.3 s.
        p = new Plume(2, me: 0, host: true).Begin();
        x = p.First();
        k = p.IndexOf(x);
        p.Until(() => x.Left < 0.4, 9);
        p.Beam(1, k, 0.8);
        p.Until(() => !x.Live, 1);
        p.B.Run(0.2);
        Assert.Equal(0, p.Ice.Hits);
        p.B.Run(0.2);
        Assert.Equal(1, p.Ice.Hits);
    }

    [Fact]
    public void A_guest_sees_it_burst_but_only_the_host_counts()
    {
        var p = new Plume(3, me: 1).Begin();
        p.B.Run(4);
        p.Hear(live: 1, sample: 0.5);
        p.Throw(age: 7);
        p.B.Step();
        Assert.True(p.Until(() => !p.Ice.Pieces[0].Live, 1.2));
        Assert.Equal((0, 0), (p.Ice.Hits, p.Count("hit")));
        p.Hear(live: 0, sample: 0.36, hits: 1);
        p.B.Step();
        Assert.Equal((1, 1), (p.Ice.Hits, p.Count("hit")));
        Assert.Equal(0.36, p.Ice.Sample, 0.002);
    }

    // ---------- Beginning, breaks, end, another host ----------

    [Fact]
    public void Only_the_host_decides_about_a_break()
    {
        var p = new Plume(3, me: 1).Begin();
        p.Hear();
        p.B.Step();
        p.Center = p.Center.AddScaled(p.Center.Normalized(), 5000);
        p.B.Run(0.5);
        Assert.Equal("läuft", p.Ice.State);
        p.Hear("pause");
        p.B.Step();
        Assert.Equal("pause", p.Ice.State);
        p.Center = p.B.G.Ship.Pos;
        p.B.Run(0.5);
        Assert.Equal("pause", p.Ice.State);
        p.Hear();
        p.B.Step();
        Assert.Equal("läuft", p.Ice.State);
        // In the first three seconds an end can only be that of the fight before.
        p.Hear("fertig", t: 50, sample: 1);
        p.B.Step();
        Assert.Equal("läuft", p.Ice.State);
        p.Hear(t: 50, sample: 0.9);
        p.B.Step();
        p.Hear("fertig", t: 50, sample: 1);
        p.B.Step();
        Assert.Equal("fertig", p.Ice.State);
        Assert.Equal(1, p.Ice.Sample);
        Assert.Equal(1, p.Count("done"));

        var h = new Plume(3, me: 1, host: true).Begin();
        h.B.Step();
        h.Center = h.Center.AddScaled(h.Center.Normalized(), 5000);
        h.B.Step();
        Assert.Equal("pause", h.Ice.State);
    }

    [Fact]
    public void The_end_is_said_for_three_more_seconds()
    {
        var p = new Plume(3, me: 1, host: true).Begin(shield: 1);
        Assert.True(p.Until(() => p.Ice.State == "fertig", 2));
        p.B.Step();
        Assert.Equal("fertig", p.Crew.Feed(Feeds.Ice)!.State);
        p.Ice.End();
        p.B.Run(2.5);
        Assert.Equal("fertig", p.Crew.Feed(Feeds.Ice)!.State);
        Assert.Null(p.Crew.Feed(Feeds.Pieces));
        p.B.Run(1);
        Assert.Null(p.Crew.Feed(Feeds.Ice));
    }

    [Fact]
    public void A_guest_becomes_host_and_goes_on()
    {
        var p = new Plume(3, me: 1).Begin();
        p.Hear(t: 16, live: 1, sample: 0.3, hits: 2, broken: 3);
        p.Throw(age: 2);
        p.B.Step();
        Assert.Equal(16, p.Ice.T, 0.1);
        p.Crew[0].Lost = true;
        p.Crew.Host = true;
        p.B.Step();
        Assert.True(p.Ice.Pieces[0].Live);
        Assert.Equal((2, 3), (p.Ice.Hits, p.Ice.Broken));
        Assert.InRange(p.Ice.Sample, 0.29, 0.32);
        Assert.Equal(1, p.Count("spawn"));
        // What was due before is not thrown afterwards; from second 19.1 on it goes on.
        p.B.Run(2);
        Assert.Equal(1, p.Count("spawn"));
        Assert.True(p.Until(() => p.Count("spawn") > 1, 3.5));
        Assert.Equal((2, "läuft"), (p.Ice.Hits, p.Crew.Feed(Feeds.Ice)!.State));
    }

    [Fact]
    public void Whoever_loads_anew_as_host_steps_in_in_the_middle()
    {
        var p = new Plume(3, me: 0, host: true);
        p.Hear(t: 20, sample: 0.4, hits: 1, broken: 5);
        p.Begin();
        p.B.Step();
        Assert.Equal(20, p.Ice.T, 0.1);
        Assert.Equal((1, 5), (p.Ice.Hits, p.Ice.Broken));
        Assert.Equal(0.4, p.Ice.Sample, 0.01);

        // An old end does not count.
        p = new Plume(3, me: 0, host: true);
        p.Hear("fertig", t: 50, sample: 1);
        p.Begin();
        p.B.Step();
        Assert.Equal("läuft", p.Ice.State);
        Assert.InRange(p.Ice.T, 0, 0.1);
    }

    // ---------- Aiming, texts ----------

    [Fact]
    public void Autopilot_at_a_head_leads_the_head_and_leaves_the_ship_alone()
    {
        var p = new Plume(3, me: 1).Begin();
        p.Hear(live: 1);
        p.Throw(dir: new DVec3(0.5, 0.6, -0.6).Normalized());
        p.B.Step();
        p.Ice.Assist();
        p.B.Keys["forward"] = 1;
        p.B.Run(1.6);
        Assert.True(p.Ice.Auto);
        Assert.NotNull(p.Crew.Heads.Chase);
        Assert.Equal(0, p.Crew.Heads.Chase.Value.DistanceTo(p.Ice.Target!.Value), 1e-6);
        var (from, dir) = p.Ice.Sight();
        Assert.True(dir.AngleTo(p.Ice.Target.Value - from) < 0.1);
        Assert.False(p.B.G.Input.Virtual.ContainsKey("yaw"));
        p.Ice.Assist();
        Assert.Null(p.Crew.Heads.Chase);
        // Without the picture of a head there is nothing to lead.
        p.Ice.Assist();
        p.Crew.Heads.Seat(true);
        p.B.Step();
        Assert.False(p.Ice.Auto);
    }

    [Fact]
    public void Directions_to_call_out()
    {
        var p = new Plume(2, me: 0);
        var q = p.B.G.Ship.Quat;
        string At(double x, double y, double z) => p.Team.Where(new IcePiece { Offset = new DVec3(x, y, z).Rotate(q) * 300 });
        Assert.Equal("Voraus", At(0, 0, -1));
        Assert.Equal("Voraus, oben", At(0, 0.5, -1));
        Assert.Equal("Achtern, unten", At(0, -0.5, 1));
        Assert.Equal("Steuerbord", At(1, 0, 0));
        Assert.Equal("Backbord, oben", At(-1, 1, 0));
        Assert.Same(At(-1, 1, 0), At(-1, 1, 0));
    }

    [Fact]
    public void Marker_and_line_of_keys()
    {
        var p = new Plume(3, me: 1).Begin();
        p.Hear(live: 1);
        p.Throw(big: true);
        p.B.Step();
        Assert.Equal("Eisblock · Voraus", p.B.Ui.Markers["ice"].Text);
        Assert.Equal("R  auf das Eis halten", p.Ice.Hint);
        p.Ice.Assist();
        Assert.StartsWith("Die Automatik zielt", p.Ice.Hint, StringComparison.Ordinal);
        p.Ice.Assist();
        p.Ice.End();
        p.Hear(live: 1);
        p.Begin();
        p.Throw();
        p.B.Step();
        Assert.Equal("Voraus", p.B.Ui.Markers["ice"].Text);
        p.Crew.GiveSeat(1);
        p.B.Step();
        Assert.StartsWith("R  auf das Eis halten   ·   T", p.Ice.Hint, StringComparison.Ordinal);
    }

    // ---------- What comes from the network ----------

    [Fact]
    public void Broken_packets_do_no_harm()
    {
        var p = new Plume(3, me: 1).Begin();
        var random = new RandomPackets(5);
        var bytes = new byte[14];
        for (var i = 0; i < 1500; i++)
        {
            // Anything that gets through the check of the packets.
            for (var k = 0; k < bytes.Length; k++) bytes[k] = (byte)random.Int(256);
            bytes[0] = (byte)(i % 11 == 0 ? random.Int(4) : 1);
            bytes[1] &= 63;
            p.Crew.Put(Feeds.Ice, Wire.DecodeFight(Convert.ToBase64String(bytes))!.Value.Ice);
            var pieces = Wire.DecodePieces(Wire.EncodePieces([.. random.Pieces().Select(x => random.Bit() ? x with { T0 = p.Now - random.Next() * 9 } : x)]));
            p.Crew.Put(Feeds.Pieces, random.Int(9) == 0 ? [new IcePacketPiece(17, true, 1, p.Now, DVec3.Zero, DVec3.Zero, 0)] : pieces);
            p.Beam(0, random.Int(255) - 1, random.Next());
            p.Beam(2, random.Int(7) - 1, random.Next());
            p.B.Step();
            Assert.True(p.Ice.Sample is >= 0 and <= 1, $"{p.Ice.Sample}");
            Assert.True(p.B.G.Ship.Rate.IsFinite && double.IsFinite(p.Ice.T));
            Assert.All(p.Ice.Pieces, x => Assert.True(!x.Live || (x.Offset.IsFinite && x.Crack is >= 0 and <= 1)));
            if (p.Ice.State == "fertig") p.Begin();
        }
        p.Begin();
        p.Crew.Put(Feeds.Pieces, null);
        p.Crew[0].Beam = p.Crew[2].Beam = 0;
        p.Hear(t: 10, sample: 0.2);
        p.B.Step();
        Assert.Equal(10, p.Ice.T, 0.1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_frame_in_which_nothing_happens_allocates_nothing(bool host)
    {
        var p = new Plume(4, me: 1, host: host).Begin();
        if (!host)
        {
            p.Hear(live: 1);
            p.Throw(big: true);
        }
        p.First();
        p.B.Run(0.7);
        p.Beam(2, p.IndexOf(p.Live!), 0.2);
        p.Beam(0, p.IndexOf(p.Live!), 0.1);
        IGameSystem team = p.Team;
        int frames = 0, free = 0;
        for (var i = 0; i < 90; i++)
        {
            p.Crew.Clock += Dt;
            var events = p.Log.Count;
            var before = GC.GetAllocatedBytesForCurrentThread();
            p.Ice.Update(Dt);
            team.Update(Dt);
            p.Ice.Late(Dt);
            team.Late(Dt);
            var some = GC.GetAllocatedBytesForCurrentThread() - before;
            if (p.Log.Count > events) continue;
            frames++;
            if (some == 0) free++;
        }
        Assert.True(free >= frames - 2, $"{free} of {frames} frames");
    }
}
