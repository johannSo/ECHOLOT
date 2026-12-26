using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Crew.Net;
using Echolot.Core.Game;
using Echolot.Core.Story;
using Echolot.Game.Entities;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>For checks of the co-op part: two games in one program, connected without a network. Only the first one has a picture.</summary>
public abstract class CrewCheck : Check
{
    protected const double Dt = 1 / 30.0;
    private const string Code = "KRMRN";

    /// <summary>The own game, and that of the friend (null until <see cref="Meet"/>).</summary>
    protected GameCore g = null!, _friend = null!;
    private readonly LoopHub _hub = new();

    /// <summary>Adds the systems of a game, before its Init.</summary>
    /// <param name="g">The game.</param>
    /// <param name="pose">Of the own figure; null = the game of the friend, without a picture.</param>
    protected virtual void Systems(GameCore g, AstronautPose? pose)
    {
        g.Add(new Cruise(g));
        g.Add(new Flight(g));
        g.Add(new Eva(g));
        if (pose is not null) Body(g, pose);
        g.Add(new Interact(g));
        g.Add(new Scan(g));
        g.Add(new Receiver(g));
        g.Add(new Machines(g));
        g.Add(new Posts(g));
        g.Add(new IceFight(g));
        g.Add(new Jolts(g));
        g.Add(new Storm(g));
        g.Add(new Logbook(g));
        g.Add(new StorySystem(g));
    }

    /// <summary>What only the own game has, because it belongs to the picture.</summary>
    protected virtual void Body(GameCore g, AstronautPose pose) { }

    protected GameCore Game(uint seed, string name) => new(new MemoryStorage(), seed) { Warn = (text, error) => Fail($"{name}: {text}: {error}") };

    /// <summary>Both join, take a card (Mika and Robin) and cast off. Only on the way everybody tells where they are.</summary>
    protected async Task Meet()
    {
        _friend = Game(8, "friend");
        Systems(_friend, null);
        In(_friend, () =>
        {
            _ = _friend.Init();
            _friend.SetMode("menu");
        });
        In(g, () => _ = CrewSystem.Install(g, _hub.Net().Join(Code).Value, new JoinOptions(Code, "Johanna", Open: true)));
        await Frames(20);
        In(_friend, () => _ = CrewSystem.Install(_friend, _hub.Net().Join(Code).Value, new JoinOptions(Code, "Ilse")));
        await Frames(60);
        g.Crew!.Lobby.Pick(Who.Mika);
        _friend.Crew!.Lobby.Pick(Who.Robin);
        await Frames(60);
        Expect(g.Crew.Members.Count(m => m.Picked) == 2, "not both have a card");
        In(g, () => g.Crew.Lobby.CastOff(CastOff.New));
        await Until(() => g.Crew.At.No > 0 && _friend.Crew!.At.No > 0, "the crew does not cast off");
    }

    /// <summary>Does something in one of the games, with its queue of tasks.</summary>
    protected static void In(GameCore game, Action work)
    {
        var before = TaskQueue.Current;
        TaskQueue.Current = game.Tasks;
        work();
        game.Tasks.Run();
        TaskQueue.Current = before;
    }

    /// <summary>One frame of both games.</summary>
    protected void Step()
    {
        _hub.Tick(Dt);
        TaskQueue.Current = _friend.Tasks;
        _friend.Tasks.Run();
        _friend.Step(Dt);
        TaskQueue.Current = g.Tasks;
        g.Tasks.Run();
        g.Step(Dt);
    }

    protected async Task Frames(int n)
    {
        for (var i = 0; i < n; i++)
        {
            if (_friend is null)
            {
                g.Tasks.Run();
                g.Step(Dt);
            }
            else Step();
        }
        await NextFrame();
    }

    protected async Task Until(Func<bool> done, string what, int frames = 1500)
    {
        for (var i = 0; i < frames && !done(); i++) await Frames(1);
        Expect(done(), what);
    }

    /// <summary>What a part of the picture allocates in a frame: the least of forty, because other threads are at work.</summary>
    protected void Allocations(string what, Action frame)
    {
        var least = long.MaxValue;
        for (var i = 0; i < 40; i++)
        {
            Step();
            var before = GC.GetAllocatedBytesForCurrentThread();
            frame();
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        GD.Print($"info {what}: {least} bytes per frame");
        Expect(least == 0, $"{what}: {least} bytes per frame");
    }
}
