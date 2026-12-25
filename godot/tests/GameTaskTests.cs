using Echolot.Core;
using Echolot.Core.Game;

namespace Echolot.Tests;

public class GameTaskTests
{
    private readonly TaskQueue _queue = new();
    private readonly List<string> _log = [];
    private readonly List<Exception> _unhandled = [];

    public GameTaskTests()
    {
        TaskQueue.Current = _queue;
        _queue.Unhandled = _unhandled.Add;
    }

    private async GameTask Say(string name, GameTask? wait, int turns = 1)
    {
        _log.Add(name + "0");
        for (var i = 1; i <= turns; i++)
        {
            await (wait ?? GameTask.Completed);
            _log.Add(name + i);
        }
    }

    [Fact]
    public void GameTask_OrderIsFifo()
    {
        // The same program in JavaScript logs a0 b0 end a1 b1 a2 b2.
        _ = Say("a", null, 2);
        _ = Say("b", null, 2);
        _log.Add("end");
        _queue.Run();
        Assert.Equal(["a0", "b0", "end", "a1", "b1", "a2", "b2"], _log);
    }

    [Fact]
    public void ReturningTakesOneTurn()
    {
        // JavaScript: async function f(){}; f().then(()=>log('f')); Promise.resolve().then(()=>log('p')) logs f p,
        // and awaiting a function that itself awaited comes after what was queued in between.
        async GameTask Inner() { await GameTask.Completed; _log.Add("inner"); }
        async GameTask Outer() { await Inner(); _log.Add("outer"); }
        async GameTask Other() { await GameTask.Completed; _log.Add("x1"); await GameTask.Completed; _log.Add("x2"); }
        _ = Outer();
        _ = Other();
        _queue.Run();
        Assert.Equal(["inner", "x1", "outer", "x2"], _log);
    }

    [Fact]
    public void WaitersWakeInOrderAndNotEarly()
    {
        var gate = new GameTask();
        _ = Say("a", gate);
        _ = Say("b", gate);
        _queue.Run();
        Assert.Equal(["a0", "b0"], _log);
        gate.Resolve();
        _log.Add("resolved");
        _queue.Run();
        Assert.Equal(["a0", "b0", "resolved", "a1", "b1"], _log);
    }

    [Fact]
    public void ErrorsReachTheWaiterOrTheGame()
    {
        async GameTask<int> Fail() { await GameTask.Completed; throw new InvalidOperationException("x"); }
        async GameTask Catch()
        {
            try { await Fail(); }
            catch (InvalidOperationException) { _log.Add("caught"); }
            finally { _log.Add("finally"); }
        }
        async GameTask Cancelled() { await GameTask.Completed; throw new StageCancelled(); }
        _ = Catch();
        _ = Cancelled();
        _queue.Run();
        Assert.Equal(["caught", "finally"], _log);
        Assert.Empty(_unhandled);
        _ = Fail();
        _queue.Run();
        Assert.Equal("x", Assert.Single(_unhandled).Message);
    }

    [Fact]
    public void AllAndRace()
    {
        GameTask a = new(), b = new();
        GameTask all = GameTask.All(a, b), race = GameTask.Race(a, b);
        a.Resolve();
        _queue.Run();
        Assert.Equal((false, true), (all.IsDone, race.IsDone));
        b.Resolve();
        _queue.Run();
        Assert.True(all.IsDone);
    }

    [Fact]
    public async Task OtherThreadsArriveWithTheNextRun()
    {
        var work = Task.Run(() => 42);
        var task = GameTask.From(work);
        await work;
        await Task.Delay(50);
        Assert.False(task.IsDone);
        _queue.Run();
        Assert.Equal(42, task.Value);
    }
}

public class GameCoreTests
{
    private sealed class Probe(GameCore g, string name, List<string> log) : IGameSystem
    {
        public string Name => name;
        public void Update(double dt)
        {
            log.Add($"{name} update");
            _ = Later();
        }
        private async GameTask Later() { await GameTask.Completed; log.Add($"{name} later"); }
        public void Late(double dt) => log.Add($"{name} late {(g.World.Camera == g.View.Pos ? "camera" : "")}");
        public void OnRef(string from, string to) => log.Add($"{name} {from}>{to} while {g.World.Ref.Id}");
    }

    [Fact]
    public void Step_KeepsTheOrderOfTheBrowserVersion()
    {
        var g = new GameCore(new MemoryStorage(), 1);
        var log = new List<string>();
        g.Add(new Probe(g, "a", log));
        g.Add(new Probe(g, "b", log));
        g.View.Pos = new(1, 2, 3e7);
        g.Step(0.1);
        Assert.Equal(["a update", "b update", "a late camera", "b late camera", "a later", "b later"], log);
        log.Clear();
        g.SetRef("moon");
        Assert.Equal(["a earth>moon while earth", "b earth>moon while earth"], log);
        Assert.Equal("moon", g.World.Ref.Id);
        Assert.NotNull(g.Get<IGameSystem>("b"));
        Assert.Null(g.Get<IUi>("b"));
    }

    [Fact]
    public void Paused_NothingMoves()
    {
        var g = new GameCore(new MemoryStorage(), 1) { Paused = true };
        var jd = g.World.Jd;
        g.Step(0.1);
        Assert.Equal((0.0, jd), (g.Time, g.World.Jd));
    }

    [Fact]
    public void Input_PressLastsOneFrame()
    {
        var input = new GameInput();
        input.BeginFrame(0.02);
        input.KeyDown("KeyG");
        Assert.True(input.Pressed("gear"));
        input.EndFrame();
        input.BeginFrame(0.02);
        Assert.False(input.Pressed("gear"));
        Assert.Equal(1, input.Held("gear"));
        input.ReleaseAll();
        Assert.Equal(0, input.Held("gear"));
        input.MouseButton(0, true);
        Assert.Equal(0, input.Held("scan"));
        input.SetLocked(true);
        input.MouseButton(0, true);
        Assert.Equal(1, input.Held("scan"));
        input.SetLocked(false);
        Assert.Equal(0, input.Held("scan"));
        input.Pad.Connected = true;
        input.Pad.Buttons[7] = 0.5;
        Assert.True(input.Pressed("up"));
        input.EndFrame();
        Assert.False(input.Pressed("up"));
        Assert.Equal(0.5, input.Held("up"));
    }
}
