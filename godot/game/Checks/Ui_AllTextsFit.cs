using Echolot.Core;
using Echolot.Core.Ui;
using Echolot.Game.Dev;
using Echolot.Game.Ui;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Every screen of the interface in German and English in sizes of the window from a small laptop to 4K and very wide: no text is cut off, leaves its button or
/// lies over another one. Pages longer than the window can be scrolled to their end. Goes through all bodies of the map and
/// all pages of the logbook as well.
/// </summary>
public sealed class Ui_AllTextsFit : Check
{
    private static readonly (int Width, int Height)[] Sizes = [(1280, 720), (1920, 1080), (2560, 1080), (3840, 2160), (5120, 1440)];

    private int _texts, _pages;
    private readonly HashSet<string> _known = [];

    protected override async Task Run()
    {
        var before = Loc.Lang;
        try
        {
            foreach (var (width, height) in Sizes)
            {
                foreach (var language in (Lang[])[Lang.De, Lang.En])
                {
                    Loc.Lang = language;
                    var bench = new UiBench(Root, width, height);
                    var where = $"{width} × {height} {Loc.Code}";
                    foreach (var state in HudLab.States) await State(bench, state, $"{where} {state}");
                    await Map(bench, where);
                    await Log(bench, where);
                    bench.Close();
                    await NextFrame();
                }
            }
        }
        finally
        {
            Loc.Lang = before;
        }
        GD.Print($"{_pages} pages with {_texts} texts looked at");
        Expect(_texts > 5000, "too few texts were seen, the check does not work");
    }

    private async Task Look(UiBench bench, string where)
    {
        var texts = await bench.Look();
        _pages++;
        _texts += texts.Count;
        if (texts.Count == 0) Fail(where + ": nothing to be seen");
        foreach (var problem in bench.Problems(texts)) if (_known.Add($"{where} {problem}")) Fail($"{where}: {problem}");
    }

    private async Task State(UiBench bench, string state, string where)
    {
        bench.Lab.Set(state);
        bench.Frames(60);
        await Look(bench, where);
        // The hints in the main menu differ from entry to entry.
        if (state is not ("menu" or "menu1")) return;
        for (var i = 0; i < 8; i++)
        {
            bench.Lab.Keys("ArrowDown");
            bench.Frames(20);
            await Look(bench, $"{where} {i + 1}");
        }
    }

    private async Task Map(UiBench bench, string where)
    {
        foreach (var free in (bool[])[false, true])
        {
            bench.Lab.Set(free ? "mapfree" : "map");
            bench.Frames(20);
            foreach (var body in Echolot.Core.World.Bodies.All)
            {
                ((MapScreen)bench.Ui.TopScreen!).Map.Pick(body.Id);
                bench.Frames(1);
                await Look(bench, $"{where} map {body.Id}");
            }
        }
    }

    private async Task Log(UiBench bench, string where)
    {
        bench.Lab.Set("log");
        bench.Lab.Keys("Escape");
        bench.Lab.FillLog();
        LogPages.LastTab = LogTab.Places;
        bench.Ui.OpenLog();
        bench.Frames(20);
        var screen = (LogScreen)bench.Ui.TopScreen!;
        foreach (var tab in LogPages.Tabs)
        {
            Expect(screen.Tab == tab, $"{where}: Tab leads to {screen.Tab} instead of {tab}");
            for (var i = 0; i < screen.Items.Count; i++)
            {
                await Look(bench, $"{where} log {tab} {screen.CurrentId}");
                bench.Lab.Keys("ArrowDown");
                bench.Frames(1);
            }
            bench.Lab.Keys("Tab");
            bench.Frames(1);
        }
    }
}
