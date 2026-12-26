using System.Diagnostics;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Story;
using Echolot.Core.Story.Missions;
using Echolot.Core.Ui;
using Echolot.Game.Ui;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// The bot plays the whole story in the real session: ground, places, creatures, dive, sound and interface together, from the
/// first line to the last page. The unit test Story_Full_MatchesWeb compares every step with the browser version, but with
/// smooth balls as ground and without places. Works with --headless. ECHOLOT_STYLE=normal|auto|ruhig|eilig, ECHOLOT_ENDING=answer|listen.
/// </summary>
public sealed class StoryPlays : Check
{
    /// <summary>Steps of a 30th of a second per frame. More would leave the threads that load no time.</summary>
    private const int Speed = 4;
    /// <summary>Seconds on the clock until it gives up, for a busy computer.</summary>
    private const double Limit = 800;

    private readonly List<string> _stages = [];
    private bool _credits;

    protected override async Task Run()
    {
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        var clock = Stopwatch.StartNew();
        var result = await Play(clock);
        if (result is null)
        {
            Fail($"not at the end after {Limit} s, last stage {_stages.LastOrDefault()}");
            return;
        }
        Expect(result.Result == "ok", $"{result.Result}\n{string.Join("\n", result.Log.TakeLast(12).Select(n => $"{n.T,8:0.0}  {n.Kind} {n.What} {n.More}"))}");
        foreach (var error in result.Errors) Fail($"story: {error}");
        var all = MissionList.All.SelectMany(m => m.Stages.Select(s => $"{m.Id}/{s.Id}")).Append("free/").ToList();
        Expect(all.SequenceEqual(_stages), $"stages {string.Join(" ", _stages)}");
        Expect(_credits, "the credits did not roll");
        GD.Print($"info {_stages.Count} stages, {result.T / 60:0.0} min of play in {clock.Elapsed.TotalSeconds:0} s");
    }

    private async Task<BotResult?> Play(Stopwatch clock)
    {
        BotResult? result = null;
        var session = new GameSession
        {
            Name = "Session", Storage = new MemoryStorage(), Seed = 12345, Leave = () => { }, Quit = () => { }, Manual = true, BotSpeed = Speed,
            Autoplay = new BotOptions
            {
                Style = System.Environment.GetEnvironmentVariable("ECHOLOT_STYLE") ?? "auto", Choice = System.Environment.GetEnvironmentVariable("ECHOLOT_ENDING") ?? "answer",
                Brave = true, Until = "free",
            },
            BotDone = r => result = r,
        };
        Root.AddChild(session);
        session.G.Events.On<StoryStep>("story", s => _stages.Add($"{s.Step}/{s.Stage}"));
        while (result is null && clock.Elapsed.TotalSeconds < Limit)
        {
            session.Step(1 / 60.0);
            await NextFrame();
            if (session.Ui.TopScreen is not RollScreen roll || roll.Roll is null || _credits) continue;
            // They roll in real time, far too slowly for the bot. Closed as with Esc.
            _credits = true;
            roll.Back();
        }
        for (var i = 0; i < 600 && result is not null && session.Ui.TopScreen is null; i++)
        {
            session.Step(1 / 60.0);
            await NextFrame();
        }
        if (result is { Result: "ok" }) Expect(session.Ui.TopScreen is not null, "the last page does not appear");
        foreach (var failure in session.Failures) Fail(failure);
        Root.RemoveChild(session);
        session.QueueFree();
        await NextFrame(3);
        return result;
    }
}
