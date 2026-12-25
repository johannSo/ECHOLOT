using System.Diagnostics;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Game.Render;
using Echolot.Game.Render.Post;
using Godot;
using Surface = Echolot.Game.Render.Surface;

namespace Echolot.Game.Checks;

/// <summary>
/// "To the main menu" at every possible moment: sessions end while models, Earth or ground are still loading, and the next
/// one still loads everything. Meanwhile quality, window and body change. The last sessions leave no memory and no threads.
/// </summary>
public sealed class SessionsComeAndGo : Check
{
    /// <summary>
    /// A race inside Godot 4.8: now and then the main thread meets something that a loading thread is just creating. Seen in
    /// about every seventh run, always without a crash and without lasting effect, and never in a whole game. Loading models on the
    /// main thread makes it rarer but not impossible, and stops the picture at every new place. See section 10 of the plan.
    /// </summary>
    protected override string KnownError => "Attempting to use an uninitialized RID";

    private readonly List<WeakReference<GameCore>> _games = [];

    private GameSession Open() => new()
    {
        Name = "Session", Storage = new MemoryStorage(), Seed = 12345, Leave = () => { }, Quit = () => { }, Manual = true, Autoplay = new BotOptions { Fresh = false },
    };

    /// <summary>Loads the game, stands on the Moon and waits for the ground; stops after so many seconds.</summary>
    private async Task<bool> Play(GameSession session, double seconds, bool disturb)
    {
        var clock = Stopwatch.StartNew();
        var window = Root.GetWindow();
        var g = session.G;
        _games.Add(new WeakReference<GameCore>(g));
        for (var i = 0; clock.Elapsed.TotalSeconds < seconds; i++)
        {
            session.Step(1 / 60.0);
            await NextFrame();
            if (!session.Loaded) continue;
            if (g.World.Ref.Id != "moon" && !(disturb && i % 40 > 30))
            {
                g.SetRef("moon");
                g.SetMode("cinematic");
                var up = MathX.LatLonToDir(-5.7, 179.3);
                g.View.Pos = up * (g.World.Ref.R + 6000);
                g.View.Quat = MathX.LookQuat(-up, DVec3.UnitY);
            }
            if (disturb)
            {
                if (i % 7 == 0) g.Settings.Quality = (i / 7 % 3) switch { 0 => "niedrig", 1 => "mittel", _ => "hoch" };
                if (i % 11 == 0) window.Size = i % 22 == 0 ? new Vector2I(900, 500) : new Vector2I(1280, 720);
                if (i % 50 == 25) window.Mode = i % 100 == 25 ? Window.ModeEnum.Fullscreen : Window.ModeEnum.Windowed;
                if (i % 40 == 30)
                {
                    g.SetRef("mars");
                    g.View.Pos = new DVec3(0, 0, g.World.Ref.R + 5000);
                }
            }
            else if (g.SurfaceReady && g.SurfaceId == "moon" && session.Host.AllReady)
            {
                return true;
            }
        }
        return disturb;
    }

    private async Task Close(GameSession session)
    {
        var tree = session.Host.Part<Surface>().Terrain?.Tree;
        Root.RemoveChild(session);
        session.QueueFree();
        await NextFrame(3);
        Expect(tree is null || tree.WorkersAlive == 0, "threads of the ground are still running");
    }

    /// <summary>What is really in use. The total of the engine also counts what its allocator holds in reserve.</summary>
    private static double Megabytes() => (Gpu.Rd.GetMemoryUsage(RenderingDevice.MemoryType.Textures) + Gpu.Rd.GetMemoryUsage(RenderingDevice.MemoryType.Buffers)) / 1048576.0;

    protected override async Task Run()
    {
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        // Cut off at ever later moments of loading, then twice in full
        foreach (var seconds in (double[])[0.02, 0.15, 0.5, 1.2])
        {
            var short_ = Open();
            Root.AddChild(short_);
            await Play(short_, seconds, false);
            await Close(short_);
        }
        var memory = new List<double>();
        for (var i = 0; i < 3; i++)
        {
            // In a method of its own, so that nothing here still holds the session when memory is counted
            await Whole(i);
            // Always the same window, or the size of the picture's own buffers would count as a leak.
            var window = Root.GetWindow();
            window.Mode = Window.ModeEnum.Windowed;
            await NextFrame(5);
            window.Size = new Vector2I(1280, 720);
            await NextFrame(10);
            // Loading that the session has begun runs to its end on its thread, and holds the game until then.
            var waited = 0;
            for (; !Assets.Idle && waited < 600; waited++) await NextFrame();
            var after = "";
            // A material that .NET lets go of releases its pictures only for the next round.
            for (var round = 0; round < 4; round++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                await NextFrame(3);
                after += $" {Megabytes():0}";
            }
            GD.Print($"info session {i + 1}: MB on the graphics card after each collection:{after}; {Performance.GetMonitor(Performance.Monitor.ObjectCount)} objects, {_games.Count(w => w.TryGetTarget(out _))} of {_games.Count} games still in memory, {waited} frames until all threads had finished loading");
            memory.Add(Megabytes());
        }
        Expect(memory[^1] < memory[0] + 20, $"sessions leave {memory[^1] - memory[0]:0} MB behind");
    }

    /// <summary>To the moment when the rocks of Mars are being loaded, which no later session asks for.</summary>
    private async Task LeaveWhileLoading(GameSession session)
    {
        var g = session.G;
        g.SetRef("moon");
        for (var i = 0; i < 900 && g.SurfaceId != "mars"; i++)
        {
            if (g.World.Ref.Id != "mars" && i > 5)
            {
                g.SetRef("mars");
                g.View.Pos = new DVec3(0, 0, g.World.Ref.R + 5000);
            }
            session.Step(1 / 60.0);
            await NextFrame();
        }
        Expect(g.SurfaceId == "mars", "the ground of Mars has not loaded");
        GD.Print($"info the session ends {(Assets.Idle ? "after everything has loaded" : "while something is loading")}");
    }

    private async Task Whole(int i)
    {
        var session = Open();
        Root.AddChild(session);
        Expect(await Play(session, 30, false), $"session {i + 1}: not everything has loaded after 30 s (ground {session.G.SurfaceReady})");
        if (i == 1)
        {
            await Play(session, 6, true);
            await LeaveWhileLoading(session);
        }
        foreach (var failure in session.Failures) Fail(failure);
        await Close(session);
    }
}
