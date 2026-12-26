using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Story;

namespace Echolot.Tests.Crew;

/// <summary>What the review of G1 found: each of these went wrong once.</summary>
public sealed class CrewReviewTests : IDisposable
{
    private readonly TaskQueue _queue = TaskQueue.Current;

    public void Dispose() => TaskQueue.Current = _queue;

    private static Table Free(int players)
    {
        var table = new Table(7).Crewed(players);
        foreach (var c in table.Here) c.Run(() =>
        {
            c.Story.Reset();
            c.G.SetMode("flight");
        });
        return table;
    }

    /// <summary>
    /// Per system and frame, in bytes, over 5 s at one player. Median; for the crew itself the lower quarter, because the packets of the
    /// others arrive in more than half of the frames of this test.
    /// </summary>
    [Fact]
    public void Update_and_Late_allocate_nothing_in_flight()
    {
        var table = new Table(7).Crewed(3);
        table.Run(30);
        var bad = new List<string>();
        foreach (var c in table.Here)
        {
            var all = new Dictionary<string, List<long>>();
            table.Run(5, () =>
            {
                c.Run(() =>
                {
                    foreach (var s in c.G.Systems)
                    {
                        var before = GC.GetAllocatedBytesForCurrentThread();
                        s.Update(1e-4);
                        s.Late(1e-4);
                        var used = GC.GetAllocatedBytesForCurrentThread() - before;
                        if (!all.TryGetValue(s.Name, out var list)) all.Add(s.Name, list = []);
                        list.Add(used);
                    }
                });
                return false;
            });
            foreach (var (name, list) in all) if (list.Order().ElementAt(list.Count / (name == "crew" ? 4 : 2)) is > 0 and var median) bad.Add($"slot {c.Crew.Me} (pilot: {c.Crew.Pilot}), {name}: {median}");
        }
        Assert.True(bad.Count == 0, string.Join("; ", bad));
    }

    /// <summary>One of four votes to go on, then somebody leaves: two of three are needed instead of three of four.</summary>
    [Fact]
    public void A_vote_shows_how_many_are_needed_now()
    {
        var table = Free(4);
        var last = new CrewVote?[4];
        foreach (var c in table.All) c.Crew.Ui = new Ear(c.Crew.Ui, v => last[c.Index] = v);
        foreach (var c in table.Here) c.Run(() => _ = c.Story.Radio.Say(["m7_07"]));
        table.Run(1);
        table.All[0].G.Input.Press("skip");
        table.Run(1);
        Assert.Equal((1, 3), (last[1]!.Have, last[1]!.Need));
        table.All[3].Run(() => table.All[3].Crew.Leave());
        table.Run(5, () => table.All[0].Crew.Active.Count == 3);
        table.Run(0.5);
        Assert.True(table.All[0].Story.Radio.Busy);
        for (var i = 0; i < 3; i++) Assert.Equal((1, 2), (last[i]!.Have, last[i]!.Need));
    }

    private sealed class Ear(ICrewUi inner, Action<CrewVote?> heard) : ICrewUi
    {
        public string Name => inner.Name;
        public string? Asking => inner.Asking;
        public void Answer(bool yes) => inner.Answer(yes);
        public GameTask<bool> Offer(Offer offer) => inner.Offer(offer);
        public void Withdraw(string id) => inner.Withdraw(id);
        public void Role(string? text, string? hint = null) => inner.Role(text, hint);
        public void Tasks(IReadOnlyList<CrewTask> list) => inner.Tasks(list);
        public void Count(double? seconds) => inner.Count(seconds);
        public void Join(JoinStep? step) => inner.Join(step);
        public string? WhoDid(string key) => inner.WhoDid(key);
        public void Keys(double dt) => inner.Keys(dt);

        public void Vote(CrewVote? vote)
        {
            heard(vote);
            inner.Vote(vote);
        }
    }

    /// <summary>
    /// A host gives the last possible number to a line, or one beyond it, and leaves. The next host goes on, and the crew stays together.
    /// </summary>
    [Theory]
    [InlineData(SpokenPacket.MaxSeq)]
    [InlineData(int.MaxValue)]
    public void The_number_of_a_line_from_another_player_never_overflows(int number)
    {
        var table = Free(3);
        table.Run(3);
        var host = table.All.First(c => c.Crew.Host);
        host.Link.Forge = p =>
        {
            var q = (JsonObject)p.DeepClone();
            if (q["l"] is JsonArray l) l[0] = number;
            return q;
        };
        foreach (var c in table.Here) c.Run(() => _ = c.Story.Radio.Say(["m8_01"]));
        table.Run(12);
        host.Link.Forge = null;
        Table.Close(host);
        table.Run(20);
        var said = table.Here.ToDictionary(c => c, _ => new List<string>());
        foreach (var (c, list) in said) c.G.Events.On<SayStart>("say", p => list.Add(p.Id));
        foreach (var c in table.Here) c.Run(() => _ = c.Story.Radio.Say(["m8_04", "m8_05"]));
        table.Run(40);
        Assert.Equal(2, said.Count);
        Assert.Single(said.Keys, c => c.Crew.Host);
        foreach (var (c, list) in said)
        {
            Assert.All(c.Crew.Members, m => Assert.Equal(m.Slot == host.Crew.Me, m.Lost));
            Assert.Equal(["m8_04", "m8_05"], list);
            Assert.InRange(c.Crew.Feed(Feeds.Spoken)!.Seq, 1, SpokenPacket.MaxSeq);
        }
    }
}
