using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Ui;
using Echolot.Game.Dev;
using Echolot.Game.Ui;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>What only goes wrong at an odd moment: closing the photo mode while it saves, the sound below the main menu, keys of other layouts.</summary>
public sealed class Ui_Edges : Check
{
    private UiBench _bench = null!;
    private HudLab Lab => _bench.Lab;
    private GameUi Ui => _bench.Ui;

    protected override async Task Run()
    {
        var before = Loc.Lang;
        try
        {
            _bench = new UiBench(Root, 1280, 720);
            MainMenu();
            await LoadingScreen();
            await ClosedWhileSaving();
            KeyLabels();
            Pips();
        }
        finally
        {
            Loc.Lang = before;
            _bench.Close();
        }
        await NextFrame();
    }

    /// <summary>Behind the main menu the picture lives and its music sounds as it should; only a pause muffles it.</summary>
    private void MainMenu()
    {
        Lab.Set("menu");
        var paused = false;
        Lab.Game.Events.On<bool>("paused", on => paused |= on);
        _bench.Frames(3);
        Expect(!Lab.Game.Paused && !paused, "the main menu pauses the game");
        Expect(!Lab.Game.Input.Enabled, "keys in the main menu reach the ship");
        Lab.Set("pause");
        Expect(Lab.Game.Paused, "the pause does not pause the game");
    }

    /// <summary>Whoever chooses a language when loading ends stays there, or Enter would begin the game.</summary>
    private async Task LoadingScreen()
    {
        Loc.Lang = Lang.De;
        Lab.Set("boot");
        _bench.Frames(3);
        Lab.Keys("ArrowRight");
        Ui.OpenMainMenu();
        for (var i = 0; i < 2000 && Ui.Booting; i++) _bench.Frames(1);
        Expect(!Ui.Booting && Ui.TopScreen is Shell { OnExtra: true }, "the keys have left the choice of language at the end of loading");
        Lab.Keys("Enter");
        _bench.Frames(60);
        Expect(Lab.Asked.Count == 0, "Enter in the choice of language begins the game");

        Lab.Set("bootfail");
        _bench.Frames(3);
        Loc.Lang = Lang.En;
        Ui.Relabel();
        var texts = (await _bench.Look()).Select(t => t.Text).ToList();
        Expect(texts.Contains("Reload") && !texts.Contains("Neu laden"), "after a failure the button keeps its old language");
        Loc.Lang = Lang.De;
    }

    /// <summary>The picture is taken without the interface; it has to come back, whatever happens meanwhile.</summary>
    private async Task ClosedWhileSaving()
    {
        var folder = System.IO.Path.Combine(OS.GetUserDataDir(), "check-edges");
        PhotoScreen.Folder = folder;
        try
        {
            Lab.Set("photo");
            _bench.Frames(3);
            Lab.Keys("Enter");
            Expect(!Ui.Visible && Lab.Game.Pipeline.FullSize, "the picture is taken with the interface in it");
            Lab.Keys("P");
            _bench.Frames(2);
            await NextFrame(6);
            Expect(!Ui.MenuOpen, "P does not close the photo mode while it saves");
            Expect(Ui.Visible, "the interface stays away after the photo mode was closed while saving");
            Expect(!Lab.Game.Pipeline.FullSize, "the picture stays in full resolution after the photo mode was closed while saving");
            for (var i = 0; i < 100 && !Echolot.Game.Render.Assets.Idle; i++) await NextFrame();
        }
        finally
        {
            PhotoScreen.Folder = null;
            if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
        }
    }

    /// <summary>A hit fills its pip softly, 0.25 s long.</summary>
    private void Pips()
    {
        Lab.Set("eva");
        var g = Lab.Game;
        var hits = 0;
        var at = g.View.Pos + new DVec3(0, 0, -6).Rotate(g.View.Quat);
        ((IUi)Ui).Marker("ring", new MarkerDef(() => at, "Schürfer", "gauge") { Gauge = () => new MarkerGauge(0.4, true, hits, 3, 0.35) });
        _bench.Frames(3);
        var ring = Ui.FindChildren("*", "", true, false).OfType<GaugeRing>().Single();
        Expect(ring.PipFull(0) == 0, "a pip is full before the first hit");
        hits = 1;
        _bench.Frames(3);
        Expect(ring.PipFull(0) is > 0.2f and < 0.6f && ring.PipFull(1) == 0, $"after 0.1 s the first pip is filled to {ring.PipFull(0)}");
        _bench.Frames(6);
        Expect(ring.PipFull(0) == 1, "after 0.3 s the pip is not full");
    }

    private void KeyLabels()
    {
        // The key M of a French keyboard prints a comma, and Ü lies where [ is on a German one.
        foreach (var (label, text) in ((Key, string)[])[(Key.Comma, ","), (Key.Semicolon, ";"), (Key.Z, "Z"), ((Key)'Ü', "Ü"), (Key.F1, "F1")])
        {
            Expect(KeyCodes.Print(label) == text, $"the key {label} is called \"{KeyCodes.Print(label)}\" instead of \"{text}\"");
        }
    }
}
