using System.Diagnostics;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Entities;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Runs the ship frame by frame: seen from outside and flying it allocates nothing, in the cockpit only when a display is
/// laid out, never more than one display per frame, and none while nothing on them changes. With --headless no display is
/// laid out; everything else is measured.
/// </summary>
public sealed class ShipFrames : Check
{
    private const double Dt = 1 / 60.0;

    protected override async Task Run()
    {
        var g = new GameCore(new MemoryStorage(), 1) { Warn = (text, e) => Fail($"{text}: {e}") };
        g.Settings.DynamicRes = false;
        var flight = g.Add(new Flight(g));
        var host = Main.BuildPicture(Root, g);
        Main.AddPictureSystems(Root, g, host);
        var ship = g.Get<ShipView>("shipView")!;
        g.SetRef("earth");
        g.SetMode("flight");
        flight.Place(new DVec3(-0.96, 0.14, 0.24), 412000);
        _ = g.Init();
        while (!ship.Ready)
        {
            g.Step(Dt);
            await NextFrame();
        }

        // Cockpit, flying a curve: everything moves
        flight.Cam = "cockpit";
        var screens = ship.Cockpit.Screens;
        g.Input.Virtual["yaw"] = 0.3;
        g.Input.Virtual["forward"] = 1;
        await Frames(60);
        var (idle, drawing, most, drawings) = await Measure(240, () => screens.Layouts);
        Expect(idle == 0, $"cockpit: {idle} bytes in a frame without drawing");
        if (RenderingServer.GetRenderingDevice() is not null) Expect(drawings is > 150 and <= 240, $"cockpit: {drawings} displays laid out in 4 s");
        Expect(most <= 1, $"cockpit: {most} displays in one frame");
        GD.Print($"cockpit, flying: {drawings / 4.0:0} displays per second, {drawing / 1024.0:0.0} KB each");

        // Outside, engines burning
        flight.Cam = "chase";
        await Frames(60);
        (idle, _, _, drawings) = await Measure(240, () => screens.Layouts);
        Expect(idle == 0, $"outside: {idle} bytes per frame");
        Expect(drawings == 0, $"outside: {drawings} displays drawn");
        g.Input.Virtual.Clear();

        // Entry: skin and gas glow
        (idle, _, _, _) = await Measure(60, () => screens.Layouts, () =>
        {
            ship.Systems.HullT = 1800;
            g.Ship.HeatFlux = 1e6;
        });
        Expect(idle == 0, $"entry: {idle} bytes per frame");

        // Somebody else has the camera, the ship is far away
        g.SetMode("cinematic");
        await Frames(10);
        (idle, _, _, _) = await Measure(60, () => screens.Layouts);
        Expect(idle == 0, $"far away: {idle} bytes per frame");
        // The next check builds a picture of its own.
        host.QueueFree();
        await Root.ToSignal(Root.GetTree(), SceneTree.SignalName.ProcessFrame);

        async Task Frames(int n)
        {
            for (var i = 0; i < n; i++)
            {
                g.Step(Dt);
                await NextFrame();
            }
        }

        // Smallest and largest allocation, because the runtime itself allocates now and then
        async Task<(long Idle, long Drawing, int Most, int Drawings)> Measure(int n, Func<int> count, Action? prepare = null)
        {
            long idle = long.MaxValue, drawing = 0;
            int most = 0, first = count();
            var clock = new Stopwatch();
            TimeSpan total = default, longest = default;
            for (var i = 0; i < n; i++)
            {
                prepare?.Invoke();
                var drawn = count();
                var before = GC.GetAllocatedBytesForCurrentThread();
                clock.Start();
                ship.Update(Dt);
                ship.Late(Dt);
                clock.Stop();
                if (clock.Elapsed - total > longest) longest = clock.Elapsed - total;
                total = clock.Elapsed;
                var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                var now = count() - drawn;
                most = Math.Max(most, now);
                if (now == 0) idle = Math.Min(idle, bytes);
                else drawing = Math.Max(drawing, bytes);
                g.Host!.FrameDone(Dt);
                await NextFrame();
            }
            GD.Print($"processor: {clock.Elapsed.TotalMicroseconds / n:0} µs per frame on average, longest {longest.TotalMicroseconds:0} µs");
            return (idle, drawing, most, count() - first);
        }
    }
}
