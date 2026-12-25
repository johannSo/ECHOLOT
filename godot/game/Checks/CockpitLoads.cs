using System.Runtime.InteropServices;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Story;
using Echolot.Core.World;
using Echolot.Game.Entities.Ship;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// The cockpit loads and draws all its displays, the font of the displays is as wide as the tests of the core assume and has
/// every letter that can turn up, and the writing in the pictures of ship, suit, gear and sites follows the language, there
/// and back. Nothing is left behind. With --headless there is no device for the finished pictures of the displays: then their
/// pages are laid out, but the cabin itself is not loaded.
/// </summary>
public sealed class CockpitLoads : Check
{
    private const double Dt = 1 / 30.0;
    /// <summary>Letters Canvas2D builds from others, see its Advance.</summary>
    private const string Built = "₂₄∞\u2009\u00a0 ";
    /// <summary>All models of labelsEn.ts and how many of their pictures carry writing.</summary>
    private static readonly (string Path, int Pictures)[] Written =
    [
        ("ship/cockpit.glb", 1), ("ship/ship.glb", 2), ("ship/ship_lod1.glb", 1), ("astronaut/astronaut.glb", 3), ("astronaut/astronaut_lod1.glb", 3),
        ("astronaut/scanner.glb", 2), ("props/capsule.glb", 1), ("props/capsule_interior.glb", 1), ("props/daedalus_station.glb", 2), ("props/lot_camp.glb", 1),
        ("props/nereus.glb", 1), ("props/knocker.glb", 1),
    ];

    private readonly Lang _before = Loc.Lang;

    protected override async Task Run()
    {
        try
        {
            foreach (var language in (Lang[])[Lang.De, Lang.En]) await Displays(language);
            var before = await Objects();
            foreach (var language in (Lang[])[Lang.De, Lang.En]) await Displays(language);
            var after = await Objects();
            GD.Print($"info {before} objects of the engine after two cockpits, {after} after four");
            Expect(after <= before + 5, $"{after - before} objects are left over");
            await Writing();
        }
        finally
        {
            Loc.Lang = _before;
        }
    }

    private async Task<double> Objects()
    {
        for (var i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await NextFrame(2);
        }
        return Performance.GetMonitor(Performance.Monitor.ObjectCount);
    }

    private async Task Wait(TaskQueue tasks, Func<bool> done, string what)
    {
        for (var i = 0; i < 1500 && !done(); i++)
        {
            await NextFrame();
            tasks.Run();
        }
        Expect(done(), what);
    }

    // ---------- Displays ----------

    private async Task Displays(Lang language)
    {
        Loc.Lang = language;
        var g = new GameCore(new MemoryStorage(), 7) { Warn = (text, error) => Fail($"{text}: {error?.Message}") };
        var host = new RenderHost();
        Root.AddChild(host);
        host.Setup(g);
        TaskQueue.Current = g.Tasks;
        if (RenderingServer.GetRenderingDevice() is null)
        {
            GD.Print("info no graphics: only the pages of the displays");
            Pages(g, host);
        }
        else
        {
            await Cabin(g, host);
        }
        Letters(host);
        Root.RemoveChild(host);
        host.Free();
    }

    private void Pages(GameCore g, Node parent)
    {
        var (width, height) = CockpitPages.Size(0);
        var canvas = new Canvas2D(parent, new Vector2I((int)width, (int)height), "b612-mono-latin-400-normal.woff2");
        var pages = new CockpitPages(canvas);
        var telemetry = new ShipTelemetry(g, new ShipSystems(g));
        telemetry.Update(Dt, 0);
        pages.Step(Dt, telemetry);
        for (var i = 0; i < CockpitPages.Count; i++)
        {
            canvas.Begin(1);
            pages.Draw(i, telemetry);
            ulong print = 0;
            Expect(canvas.End(ref print), $"display {i} is not drawn");
        }
    }

    private async Task Cabin(GameCore g, RenderHost host)
    {
        var cockpit = new Cockpit(g, host, new ShipSystems(g));
        host.AddChild(cockpit.Root);
        var load = cockpit.Load();
        await Wait(g.Tasks, () => load.IsDone, "the cockpit does not load");
        if (load.IsDone) await Draw(cockpit);
    }

    private async Task Draw(Cockpit cockpit)
    {
        cockpit.Screens.Refresh();
        for (var i = 0; i < 60; i++)
        {
            cockpit.Update(Dt, true, default);
            await NextFrame();
        }
        Expect(cockpit.Screens.Drawings >= CockpitPages.Count, $"only {cockpit.Screens.Drawings} displays were drawn");
    }

    private void Letters(Node parent)
    {
        var canvas = new Canvas2D(parent, new Vector2I(64, 64), "b612-mono-latin-400-normal.woff2") { FontSize = 1 };
        var used = new SortedSet<char>(Enumerable.Range(' ', '~' - ' ' + 1).Select(i => (char)i));
        foreach (var line in Lines.All) used.UnionWith(line.Text.ToString()!);
        foreach (var body in Bodies.All) used.UnionWith(body.Name.ToString()!);
        foreach (var place in Places.All) used.UnionWith(place.Name.ToString()!);
        foreach (var c in used)
        {
            if (Built.Contains(c)) continue;
            if (!canvas.Knows(c)) Fail($"the displays have no '{c}' (U+{(int)c:x4})");
            else Near(0.65, canvas.MeasureText(c.ToString()), 1e-3, $"width of '{c}'");
        }
    }

    // ---------- Writing in pictures ----------

    private async Task Writing()
    {
        var g = new GameCore(new MemoryStorage(), 7) { Warn = (text, error) => Fail($"{text}: {error?.Message}") };
        TaskQueue.Current = g.Tasks;
        IRenderPart labels = new LabelsView(g);
        // Without graphics the engine keeps the first picture of a texture for ever, so its contents say nothing.
        var graphics = RenderingServer.GetRenderingDevice() is not null;
        foreach (var (path, count) in Written)
        {
            Loc.Lang = Lang.De;
            var load = ModelMaterials.Load(path, path == "ship/cockpit.glb" ? CockpitRig.ShaderFor : null);
            await Wait(g.Tasks, () => load.IsDone, path + " does not load");
            if (!load.IsDone) continue;
            var pictures = Pictures(load.Value);
            Expect(pictures.Count == count, $"{path}: {pictures.Count} pictures with writing instead of {count}");
            await Shown(Lang.De);
            var german = pictures.ConvertAll(Print);
            await Shown(Lang.En);
            var english = pictures.ConvertAll(Print);
            for (var i = 0; i < pictures.Count; i++)
            {
                using Image de = Labels.Read(pictures[i], Lang.De), en = Labels.Read(pictures[i], Lang.En);
                Expect(de.GetSize() == en.GetSize() && de.HasMipmaps() && en.HasMipmaps() && en.IsCompressed(), $"{path}: picture {i} differs in kind");
                Expect(Print(de) != Print(en), $"{path}: picture {i} has the same writing in both languages");
                if (graphics) Expect(german[i] == Print(de) && english[i] == Print(en), $"{path}: picture {i} does not show its file");
            }
            // Back and forth at once: the last word counts
            Loc.Lang = Lang.De;
            labels.FrameDone(Dt);
            Loc.Lang = Lang.En;
            labels.FrameDone(Dt);
            await Shown(Lang.En);
            Expect(pictures.ConvertAll(Print).SequenceEqual(english), path + ": wrong after a quick change");
            await Shown(Lang.De);
            Expect(pictures.ConvertAll(Print).SequenceEqual(german), path + ": the German pictures do not come back");
            load.Value.Free();

            async Task Shown(Lang language)
            {
                Loc.Lang = language;
                labels.FrameDone(Dt);
                await Wait(g.Tasks, () =>
                {
                    labels.FrameDone(Dt);
                    return pictures.TrueForAll(p => Labels.Language(p) == language);
                }, $"{path}: the pictures do not change to {language}");
            }
        }
    }

    private static List<ImageTexture> Pictures(Node root)
    {
        var found = new List<ImageTexture>();
        foreach (var node in root.FindChildren("*", nameof(MeshInstance3D), true, false))
        {
            var mesh = ((MeshInstance3D)node).Mesh;
            for (var i = 0; i < mesh.GetSurfaceCount(); i++)
            {
                foreach (var picture in Labels.Pictures(mesh.SurfaceGetMaterial(i)))
                    if (!found.Contains(picture)) found.Add(picture);
            }
        }
        return found;
    }

    private static ulong Print(ImageTexture picture)
    {
        using var image = picture.GetImage();
        return Print(image);
    }

    private static ulong Print(Image image)
    {
        var hash = 14695981039346656037ul;
        foreach (var word in MemoryMarshal.Cast<byte, uint>(image.GetData())) hash = (hash ^ word) * 1099511628211ul;
        return hash;
    }
}
