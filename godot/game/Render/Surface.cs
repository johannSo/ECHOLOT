using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Port of surfaceLogic, loadSurface and dropSurface in src/core/game.ts: loads the terrain of the reference body, frees the
/// old one, and says when the ground stands (events "surface" and "surfaceReady").
/// </summary>
public sealed class Surface(GameCore g, RenderHost host, SunShadows shadows) : IRenderPart, IDisposable
{
    private readonly SurfaceRules _rules = new();
    private string? _loading;
    private Exception? _reported;

    public Terrain? Terrain { get; private set; }

    /// <summary>Loaded and kept up to date, but not drawn (measurements).</summary>
    public bool Hidden { get; set; }
    /// <summary>Time the last frame took on the processor.</summary>
    public double Milliseconds { get; private set; }

    private static double Seconds => Time.GetTicksMsec() / 1000.0;

    /// <summary>What the terrain is drawn for in this frame.</summary>
    public TileView View
    {
        get
        {
            var p = host.Projection;
            return new TileView(g.World.Camera, g.View.Quat, g.View.Fov, p.Y.Y / p.X.X, g.View.Near, g.Pipeline.Height);
        }
    }

    /// <summary>Reference pictures wait until the last tile and all far shadows are there.</summary>
    public bool Ready => g.Mode == "dive" || !SurfaceRules.IsNeeded(g) || !SurfaceRules.CanLoad(g.World.Ref)
        || g.SurfaceReady && g.SurfaceId == g.World.Ref.Id && Terrain is { Pending: 0 } t && t.Tree.Far.Settled;

    void IRenderPart.FrameDone(double real)
    {
        // Below the ice of Europa the terrain stays loaded but rests.
        if (g.Mode == "dive") return;
        var body = g.World.Ref;
        if (SurfaceRules.IsNeeded(g)) Load(body);
        else if (g.SurfaceId is { } old && old != body.Id) Drop();
        if (Terrain is not { } terrain) return;

        var here = g.SurfaceId == body.Id && SurfaceRules.IsNear(g);
        if (here)
        {
            SurfaceRules.FocusGround(g, terrain.Tree.R, terrain.Tree.Focus);
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            terrain.Update(g, View, shadows.Splits, host.Shift.ToGodot(), real);
            Milliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (terrain.Tree.WorkerError is { } error && error != _reported) g.Warn("terrain worker", _reported = error);
            if (!g.SurfaceReady && _rules.IsReady(terrain.NearReady, terrain.Pending, terrain.Drawn))
            {
                g.SurfaceReady = true;
                g.Events.Emit("surfaceReady", body.Id);
            }
        }
        terrain.Node.Visible = here && g.SurfaceReady && !Hidden;
        host.SunLit = here ? terrain.Tree.Far.SunLit(g.View.FocusOn ? g.View.Focus : g.View.Pos) : 1;
    }

    /// <summary>Loads heights, map and grain on a thread; replaces the old terrain when everything is there.</summary>
    private async void Load(BodyDef body)
    {
        var id = body.Id;
        if (g.SurfaceId == id || _loading == id || !SurfaceRules.CanLoad(body) || !_rules.MayTry(id, Seconds)) return;
        _loading = id;
        try
        {
            var look = Looks.Get(body.Style);
            var size = g.Settings.Quality == "niedrig" ? 512 : 1024;
            var warn = g.Warn;
            var heights = Assets.Run(() => HeightInit.Load(id, Assets.Bytes));
            var pictures = Assets.Run(() => SurfaceMaps.Load(id, look, size, warn));
            var init = await heights;
            var maps = await pictures;
            if (_loading != id)
            {
                maps.Free();
                return;   // meanwhile somewhere else
            }
            Drop();
            // As in the browser version: all but two processors, two or three threads.
            Terrain = new Terrain(init, look, maps, Math.Clamp(System.Environment.ProcessorCount - 2, 2, 3));
            host.AddChild(Terrain.Node);
            _rules.Loaded();
            g.Terrain = Terrain;
            g.SurfaceId = id;
            g.SurfaceReady = false;
            g.Events.Emit("surface", id);
        }
        catch (Exception e)
        {
            g.Warn("surface " + id, e);
            if (_rules.Failed(id, Seconds)) g.Ui?.Notify(Loc.L("Spieldaten nicht lesbar. Ist das Spiel vollständig?", "Game data unreadable. Is the game complete?"), "warn");
        }
        finally
        {
            if (_loading == id) _loading = null;
        }
    }

    private void Drop()
    {
        if (Terrain is not { } old) return;
        Terrain = null;
        g.Terrain = null;
        g.SurfaceId = null;
        g.SurfaceReady = false;
        host.SunLit = 1;
        old.Dispose();
    }

    public void Dispose()
    {
        _loading = null;
        Drop();
    }
}
