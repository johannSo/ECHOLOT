using System.Text.Json.Nodes;
using Echolot.Core.Crew;
using Echolot.Core.Crew.Net;

namespace Echolot.Tests.Crew;

/// <summary>Change of host, and coming back.</summary>
public sealed partial class SessionTests
{
    [Fact]
    public void Taken_in_by_a_host_in_between_and_then_the_old_one_returns()
    {
        var t = new Table(62, "lan").Crewed();
        var (a, b, c) = (t.All[0], t.All[1], t.All[2]);
        var slot = c.Crew.Me;
        t.Off(c);
        t.Run(9);
        a.Frozen = true;
        t.Run(12);
        var n = t.Add(storage: c.Storage, name: Table.Names[2]);
        Assert.True(t.Run(25, () => b.Crew.Host && n.Session.Entered > 0), $"Not aboard at the host in between: {b.Crew.Host} {n.Crew.Lobby.Refused}");
        t.Run(2);
        a.Frozen = false;
        t.Run(20);
        Assert.Single(t.Leads);
        Assert.All(t.Here, x => Assert.Equal(3, x.Crew.Members.Count));
        Assert.Equal(slot, n.Crew.Me);
        t.AssertSame();
        t.AssertClean();
    }

    [Theory]
    [InlineData(63, 1)]
    [InlineData(64, 4)]
    [InlineData(65, 9)]
    public void Host_starts_again_opens_a_ship_and_is_back_on_their_slot(uint seed, double wait)
    {
        var t = new Table(seed, "lan").Crewed();
        var (a, b) = (t.All[0], t.All[1]);
        var slot = a.Crew.Me;
        Table.Close(a);
        t.Run(wait);
        var t0 = t.T;
        var n = t.Add(true, storage: a.Storage, name: Table.Names[0]);
        Assert.True(t.Run(75, () => !n.Crew.Lobby.Waiting && n.Session.Entered > 0 && Aboard(b, n)), $"Does not come back, {n.Crew.Lobby.Refused}");
        Assert.Equal(slot, n.Crew.Me);
        Assert.InRange(t.T - t0, 0, 14);
        t.Run(3);
        Assert.Single(t.Leads);
        Assert.All(t.Here, x => Assert.Equal(3, x.Crew.Members.Count(m => !m.Lost)));
        Assert.All(t.Here, x => Assert.Equal(3, x.Crew.Members.Count));
        t.AssertSame();
        t.AssertClean();
    }

    [Fact]
    public void Two_start_again_and_both_find_back_from_an_empty_ship()
    {
        var t = new Table(66, "lan").Crewed();
        var (a, b, c) = (t.All[0], t.All[1], t.All[2]);
        var (slotA, slotB) = (a.Crew.Me, b.Crew.Me);
        Table.Close(a);
        Table.Close(b);
        // Nobody leads yet: a opens a ship anew, b finds only that one.
        var na = t.Add(true, storage: a.Storage, name: Table.Names[0]);
        var nb = t.Add(storage: b.Storage, name: Table.Names[1]);
        var t0 = t.T;
        Assert.True(
            t.Run(75, () => Aboard(c, na) && Aboard(c, nb) && na.Session.Entered > 0 && nb.Session.Entered > 0),
            $"Not back: {na.Crew.Lobby.Refused} {nb.Crew.Lobby.Refused}, {c.Crew.Members.Count} at c");
        Assert.Equal((slotA, slotB), (na.Crew.Me, nb.Crew.Me));
        Assert.InRange(t.T - t0, 0, 25);
        t.AssertClean();
    }

    [Fact]
    public void Two_claims_after_a_change_of_host_and_the_old_host_returns()
    {
        var t = new Table(7).Start(4);
        var (a, b, c, d) = (t.All[0], t.All[1], t.All[2], t.All[3]);
        Do(b, x => x.Claim("vorher", 1));
        t.Run(2, () => a.Crew.Met("vorher") is not null);
        Do(a, x => x.Settle("vorher", x.Met("vorher")!));
        t.Run(1.5);
        var run = b.Crew.At.No;
        t.Hub.Cut(a.Id, 14);
        Assert.True(t.Run(14, () => t.Here.Exists(x => x != a && x.Crew.Host)), "Nobody takes over");

        // Both claim the same number in the same frame.
        var top = new[] { b, c, d }.Max(x => x.Session.Top) + 1;
        var (first, second) = c.Crew.Me < d.Crew.Me ? (c, d) : (d, c);
        c.Run(() => c.Session.Lift(top));
        d.Run(() => d.Session.Lift(top));
        t.Run(2.5);
        Assert.Equal([first], t.Leads.Where(x => x != a));
        Assert.Equal(1, first.Crew.Rec("vorher")?.V[0]);
        Assert.True(first.Crew.At.No >= run, "The state is lost");
        Do(second, x => x.Claim("nachher"));
        t.Run(3, () => first.Crew.Met("nachher") is not null);
        Do(first, x => x.Settle("nachher", x.Met("nachher")!));
        t.Run(25, () => t.Leads.Count == 1 && t.Differences() == "" && a.Crew.Rec("nachher") is not null);
        t.Run(4);
        Assert.Equal([first], t.Leads);
        t.AssertSame();
        Assert.Equal((0, Who.Mika), (a.Crew.Me, a.Crew.My.Who));
        t.AssertClean();
    }

    /// <summary>
    /// The host does not hear that somebody with a smaller slot claims the same number. Everybody else hears both and keeps following the one
    /// they already follow, instead of changing over although nothing is wrong with the host.
    /// </summary>
    [Fact]
    public void Two_claim_the_same_number_and_all_keep_following_the_host_they_hear()
    {
        var t = new Table(12).Start(4);
        var (a, b, c, d) = (t.All[0], t.All[1], t.All[2], t.All[3]);
        c.Run(() => c.Session.Lift(a.Session.Top + 1));
        Assert.True(t.Run(10, () => t.Leads.Count == 1 && t.All.TrueForAll(x => x.Session.HostId == c.Id)), "The others do not follow the new host");
        Assert.True(b.Crew.Me < c.Crew.Me);
        t.Run(2);

        c.Link.Bend = all => [.. all.Select(p => p.Id == b.Id && p.Data.ContainsKey("r") ? p with { Data = Without(p.Data, "r") } : p)];
        b.Link.Forge = p =>
        {
            p["r"] = c.Link.Peers().Single(x => x.Me).Data["r"]!.DeepClone();
            return p;
        };
        var changes = 0;
        t.Run(15, () =>
        {
            if (a.Session.HostId != c.Id || d.Session.HostId != c.Id) changes++;
            return false;
        });
        // Both really claim it, and d hears both.
        var claims = d.Link.Peers().Where(x => x.Data.ContainsKey("r")).ToList();
        Assert.Equal(new[] { b.Id, c.Id }.Order(), claims.Select(x => x.Id).Order());
        Assert.Single(claims.Select(x => x.Data["r"]![0]!.GetValue<double>()).Distinct());
        Assert.Equal(0, changes);
        t.AssertClean();
    }

    private static JsonObject Without(JsonObject data, string key)
    {
        var copy = (JsonObject)data.DeepClone();
        copy.Remove(key);
        return copy;
    }

    [Theory]
    [InlineData(8, "frozen", 25)]
    [InlineData(9, "off", 13)]
    [InlineData(10, "bye", 5)]
    public void Host_falls_silent_and_another_takes_over(uint seed, string how, double most)
    {
        var t = new Table(seed).Start(3);
        var a = t.All[0];
        var t0 = t.T;
        if (how == "frozen")
        {
            a.Frozen = true;
        }
        else if (how == "off")
        {
            t.Off(a);
        }
        else
        {
            Do(a, x => x.Leave());
            t.Run(0.4);
            a.Gone = true;
        }
        Assert.True(t.Run(30, () => t.Here.Exists(x => x != a && x.Crew.Host)), "No new host");
        Assert.InRange(t.T - t0, 0, most);
        t.Run(2);
        Assert.Single(t.Here, x => x != a && x.Crew.Host);
        if (how == "frozen")
        {
            a.Frozen = false;
            t.Run(8);
            Assert.Single(t.Leads);
            t.AssertSame();
        }
        t.AssertClean();
    }

    [Fact]
    public void Host_connects_again_with_an_empty_state_and_stays_host()
    {
        var t = new Table(31).Start(3);
        // The first one was gone for a moment, now another leads: only then somebody follows without waiting.
        t.Hub.Cut(t.All[0].Id, 14);
        t.Run(24);
        var host = Assert.Single(t.Leads);
        Assert.NotEqual(t.All[0], host);
        var none = new JsonObject();
        var before = t.Here.ConvertAll(x => x.Heard.Count);
        var till = t.T + 0.3;
        foreach (var x in t.Here)
        {
            if (x == host) continue;
            x.Link.Bend = all => t.T < till ? [.. all.Select(p => p.Id == host.Id ? p with { Data = none, At = p.At + 1 } : p)] : all;
        }
        t.Run(4);
        Assert.Equal([host], t.Leads);
        var heard = t.Here.SelectMany((x, i) => x.Heard.Skip(before[i])).ToList();
        Assert.DoesNotContain("host", heard);
        Assert.DoesNotContain("lost", heard);
        t.AssertSame();
        t.AssertClean();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void All_lines_down_for_25_s_and_afterwards_the_same_host(int k)
    {
        var random = new Core.Maths.Rng((uint)(11 + k));
        var t = new Table((uint)(100 + k)).Start(3);
        if (k % 2 == 1)
        {
            t.Hub.Cut(t.All[0].Id, 14);
            t.Run(24);
        }
        t.Run(3);
        var host = Assert.Single(t.Leads);
        var before = t.Here.ConvertAll(x => x.Heard.Count);
        foreach (var x in t.Here) t.Hub.Cut(x.Id, 25 + random.Next() * 2.6);
        t.Run(33);
        Assert.Equal([host], t.Leads);
        Assert.DoesNotContain("host", t.Here.SelectMany((x, i) => x.Heard.Skip(before[i])));
        t.AssertSame();
        t.AssertClean();
    }

    [Fact]
    public void Coming_back_with_the_key_and_somebody_late()
    {
        var t = new Table(12).Start(3);
        var (a, b) = (t.All[0], t.All[1]);
        var slot = b.Crew.Me;
        Do(a, x => x.Settle("stand", new Rec(2, [3, 4])));
        t.Run(1);
        t.Off(b);
        t.Run(2);
        var n = t.Add(key: "schluesselN1", name: "Jo");
        Assert.True(
            t.Run(25, () => !n.Crew.Lobby.Waiting && n.Session.Entered == a.Crew.At.No && n.Crew.Active.Count == 3),
            $"Not back: slot {n.Crew.Me}, stage {n.Session.Entered} of {a.Crew.At.No}, counts {n.Crew.Active.Count}");
        t.Run(2);
        Assert.Equal((slot, Who.Robin), (n.Crew.Me, n.Crew.My.Who));
        Assert.Equal(4, n.Crew.Rec("stand")?.V[1]);
        var late = t.Add(key: "schluesselN7", name: "Ann");
        t.Run(12, () => !late.Crew.Lobby.Waiting);
        Do(late, x => x.Lobby.Pick(Who.Sascha));
        Assert.True(
            t.Run(20, () => t.Here.TrueForAll(q => q.Crew.Active.Count == 4)),
            "Whoever is late does not count: " + string.Join(' ', t.Here.Select(q => q.Crew.Active.Count)));
        t.AssertSame();
        Assert.Contains("back", a.Heard);
        Assert.Contains("join", a.Heard);
        t.AssertClean();
    }

    [Fact]
    public void Host_too_slow_hands_over()
    {
        var t = new Table(50).Start(3);
        var (a, b) = (t.All[0], t.All[1]);
        Do(a, x => x.Settle("davor", new Rec(0, [1])));
        t.Run(1);
        Do(a, x => x.HandOver());
        Assert.True(t.Run(6, () => b.Crew.Host && t.Leads.Count == 1), "Nobody takes over");
        t.Run(3);
        Assert.Equal([b], t.Leads);
        Assert.All(t.Here, x => Assert.Equal(1, x.Crew.Rec("davor")?.V[0]));
        t.AssertSame();
        t.Run(35);
        Assert.Equal([b], t.Leads);
        t.AssertClean();
    }
}
