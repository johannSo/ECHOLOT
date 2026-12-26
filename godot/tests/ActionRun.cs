using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Tests;

/// <summary>A piece of the story played by the bot, with a look at every frame (play and run in tests/action_story*.ts).</summary>
internal sealed class ActionRun
{
    private Bot _bot = null!;

    public required StoryBench B { get; init; }
    /// <summary>"ok", "FAIL …", "halt" (each has stopped it) or "TIME".</summary>
    public string Result { get; private set; } = "TIME";
    /// <summary>What the bot has noted.</summary>
    public IReadOnlyList<BotNote> Notes { get; private set; } = [];
    public GameCore G => B.G;
    public StorySystem Story => B.Story;
    public Eva Eva => G.Get<Eva>("eva")!;
    /// <summary>The save game that lies on the disk now.</summary>
    public string Disk => G.Storage.Get(SaveGame.Key)!;

    /// <param name="bench">A game that is prepared already; null = a new one.</param>
    /// <param name="from">Mission and stage to begin with, "m1/anflug".</param>
    /// <param name="until">Mission or stage to stop at.</param>
    /// <param name="snap">Save game to go on with instead.</param>
    /// <param name="each">Asked after every frame; true = stop.</param>
    public static ActionRun Play(StoryBench? bench = null, string? from = null, string? until = null, string style = "normal", bool brave = false, string? snap = null,
        double limit = 200, double max = 900, Func<ActionRun, bool>? each = null, Action<StoryBench>? setup = null, IReadOnlyList<string>? without = null)
    {
        bench ??= new StoryBench(without: without);
        bench.G.Settings.Resist = "normal";
        setup?.Invoke(bench);
        if (snap is not null) bench.G.Storage.Set(SaveGame.Key, snap);
        var r = new ActionRun { B = bench };
        var start = from?.Split('/');
        r._bot = new Bot(bench.G, bench.Story);
        var played = r._bot.Run(new BotOptions { From = start?[0], Stage = start is { Length: > 1 } ? start[1] : null, Until = until, Style = style, Brave = brave, Limit = limit, Fresh = snap is null });
        if (snap is not null) _ = bench.Story.ContinueGame();
        bench.RunUntil(() =>
        {
            if (!played.IsDone && each?.Invoke(r) == true) r._bot.End("halt");
            return played.IsDone;
        }, max);
        if (!played.IsDone) return r;
        r.Result = played.Value.Result;
        r.Notes = played.Value.Log;
        return r;
    }

    public void Ok()
    {
        Assert.True(Result == "ok", $"{Result} {Story.Step}/{Story.Stage?.Id} {Story.Goal.Kind} {Story.Goal.Id}\n{string.Join("\n", B.Warnings)}");
        Assert.Empty(Story.Errors);
    }

    public IEnumerable<string> Say => Ids("say");
    public IEnumerable<string> Ids(string name) => B.Events.Where(e => e.Name == name).Select(e => (string)e.Data!["id"]!);

    private static bool Fits(StoryBench.Entry e, string name, string? id, string? kind) =>
        e.Name == name && (id is null || (string?)e.Data?["id"] == id) && (kind is null || (string?)e.Data?["kind"] == kind);

    public int Count(string name, string? id, string? kind) => B.Events.Count(e => Fits(e, name, id, kind));

    public StoryBench.Entry? First(string name, string? id = null, string? kind = null)
    {
        foreach (var e in B.Events) if (Fits(e, name, id, kind)) return e;
        return null;
    }

    public static DVec3 Pos(StoryBench.Entry e)
    {
        var p = e.Data!["pos"]!;
        return new DVec3((double)p[0]!, (double)p[1]!, (double)p[2]!);
    }

    public int StageTick(string step, string stage) => B.Events.First(e => e.Name == "story" && (string)e.Data!["step"]! == step && (string)e.Data["stage"]! == stage).Tick;

    /// <summary>The first save game of a stage.</summary>
    public string SaveOf(string stage) => B.Saves.First(s => s.Name == stage).Data!.ToJsonString();

    /// <summary>Tick at which a line began, −1 = never.</summary>
    public int Said(string id) => First("say", id)?.Tick ?? -1;

    public void InOrder(params string[] lines)
    {
        var said = lines.Select(Said).ToList();
        Assert.True(said.All(t => t >= 0) && said.SequenceEqual(said.Order()), $"{string.Join(" ", lines)} in {string.Join(" ", Say)}");
    }
}
