using System.Text.Json.Nodes;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using static Echolot.Tests.ActionKit;

namespace Echolot.Tests.Crew;

/// <summary>What a crew changes about the posts (src/game/posts.ts): listening ahead for whoever carries, and moving a post.</summary>
public sealed class PostHookTests : IDisposable
{
    private readonly TaskQueue _queue = TaskQueue.Current;

    /// <summary>A game leaves its queue on the thread; the next test there would report its errors to it.</summary>
    public void Dispose() => TaskQueue.Current = _queue;

    [Fact]
    public void Carrier_hears_worse_while_somebody_can_listen_ahead()
    {
        var b = OnFoot("candor");
        var posts = b.G.Get<Posts>("posts")!;
        var best = Off(b, 30, 0);
        var s = posts.Place(new PostOrder("mars", "mars", "posten", () => best, new PostSound(1)));
        b.Eva.SetPose(Off(b, 24, 0));
        b.Tick(0.5);
        var alone = s.Source.Strength;
        Assert.InRange(alone, 0.01, 1);
        Assert.Equal(s.Level, alone, 9);

        // From here on only the posts: the story wants a whole crew.
        var crew = new FakeCrew(b.G, 2, 0, pilot: -1);
        posts.Update(0.03);
        Assert.False(posts.Aided);
        crew[1].Body = new CrewBody { Pos = Off(b, 60, 0) };
        posts.Update(0.03);
        Assert.True(posts.Aided);
        Assert.Equal(0.4 * s.Level, s.Source.Strength, 9);
        // Too far away, lying there without air, away from the computer: no help.
        crew[1].Body!.Pos = Off(b, 400, 0);
        Assert.False(posts.Aided);
        crew[1].Body!.Pos = Off(b, 60, 0);
        crew[1].Station = Station.Down;
        Assert.False(posts.Aided);
        crew[1].Station = Station.None;
        crew[1].Away = true;
        Assert.False(posts.Aided);
    }

    [Fact]
    public void New_host_moves_a_post()
    {
        var b = OnFoot("candor");
        var posts = b.G.Get<Posts>("posts")!;
        var moved = new List<PostEvent>();
        b.G.Events.On<PostEvent>("post", moved.Add);
        posts.Shift("mars", 1, 2, 3, 0);
        Assert.Empty(moved);
        b.Story.Flags["posts"] = new JsonObject { ["mars"] = new JsonObject { ["body"] = "mars", ["k"] = "posten", ["lat"] = -5.9, ["lon"] = -69.4, ["h"] = 1.0, ["y"] = 0.5 } };
        var before = posts.At("mars");
        moved.Clear();
        posts.Shift("mars", -5.9001, -69.4, 2, 0);
        var after = posts.At("mars");
        Assert.NotNull(before);
        Assert.NotNull(after);
        Assert.InRange(after.Value.DistanceTo(before.Value), 4, 8);
        var e = Assert.Single(moved);
        Assert.Equal(("mars", "moved"), (e.Id, e.Kind));
        Assert.Equal(after.Value, e.Pos);
    }
}
