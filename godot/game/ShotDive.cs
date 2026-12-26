using System.Text.Json;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game;

/// <summary>
/// Brings the capsule under the ice to where a reference view was taken, the way E.dive() and E.capsule() of
/// tools/webscene.mjs did it: down through the shaft, then placed at an offset from an anchor and turned towards it.
/// </summary>
internal static class ShotDive
{
    private const double Dt = 1 / 30.0;
    private const double Clock = 100;
    private const int FadeSteps = 28;

    /// <param name="Anchor">Name for Dive.Anchor.</param>
    /// <param name="Off">The capsule beside it.</param>
    /// <param name="Frames">So long it floats there.</param>
    /// <param name="Reveal">Frames of the pulse of the wreck, 0 = without.</param>
    private sealed record Way(string Anchor, DVec3 Off, int Frames, int Reveal);

    /// <summary>The recording let the scene run on for so many steps while the exposure settled (FRAMES in tools/shots.mjs).</summary>
    private const int Settling = 120;

    /// <summary>As in godot/tools/views.mjs.</summary>
    private static readonly Dictionary<string, Way> Ways = new()
    {
        ["dive_grazers"] = new("graze", new DVec3(1.5, -3.6, 6.5), 40, 0),
        ["dive_reveal"] = new("nereus", new DVec3(-4.4, -4.4, 7.4), 0, 420),
    };

    public static bool Has(string view) => Ways.ContainsKey(view);

    /// <param name="g">The game; it runs meanwhile.</param>
    /// <param name="name">The view.</param>
    /// <param name="view">Its record.</param>
    /// <param name="quality">Level for this dive; the number of lamps with shadows hangs on it.</param>
    /// <param name="frame">Waits for the engine, for what is loaded on other threads.</param>
    public static async Task Go(GameCore g, string name, JsonElement view, string quality, Func<Task> frame)
    {
        var (anchor, off, frames, reveal) = Ways[name];
        var dive = g.Get<Dive>("dive")!;
        g.Settings.Quality = quality;
        g.SetRef("europa");
        g.SetMode("eva");
        g.Paused = false;
        dive.Unload(); // the animals begin where they began in the recording, also in the second view of a run
        var load = dive.Preload();
        while (!load.IsDone)
        {
            g.Step(1e-9);
            await frame();
        }
        if (load.IsFailed) throw new InvalidOperationException("the lake does not load");
        var begin = dive.Begin();
        while (dive.Phase == DivePhase.Off)
        {
            g.Step(Dt);
            await frame();
        }
        // The recording started its clock at 100 s, and the picture took 28 steps to become black. Then it stood still while
        // the materials were made. The animals pause for the beat, so where they are depends on both.
        g.Time = Clock + FadeSteps * Dt;
        for (var i = 0; i < 6 || dive.Scene is IRenderPart { Ready: false }; i++)
        {
            g.Step(1e-9);
            await frame();
        }
        while (!begin.IsDone) g.Step(Dt);

        g.Time = view.GetProperty("time").GetDouble() - (frames + reveal + Settling) * Dt;
        var at = dive.Anchor(anchor)!.Value;
        var from = at + off;
        var d = at - from;
        dive.Put(from, Math.Atan2(d.X, -d.Z), Math.Atan2(d.Y, MathX.Hypot(d.X, d.Z)));
        for (var i = 0; i < frames; i++) g.Step(Dt);
        if (reveal > 0) dive.Call("reveal");
        for (var i = 0; i < reveal; i++) g.Step(Dt);
        for (var i = 0; i < Settling; i++) g.Step(Dt);
        g.Paused = true;

        var recorded = view.GetProperty("dive");
        var pos = recorded.GetProperty("pos");
        var lead = recorded.GetProperty("lead");
        double Away(JsonElement web, DVec3 ours) => (new DVec3(web[0].GetDouble(), web[1].GetDouble(), web[2].GetDouble()) - ours).Length;
        GD.Print($"{name}: capsule {Away(pos, dive.Pos):0.000} m from the recorded place, first singer {Away(lead, dive.Singers.Lead):0.00} m");
    }
}
