using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Scenery;

/// <summary>
/// Port of src/entities/sites/index.ts: builds a place when the camera comes closer than 40 km and takes it down beyond
/// 60 km, on another body or when the terrain changes. There is one object per place for the whole game.
/// </summary>
public sealed class Sites : ISites, IRenderPart
{
    private const double Near = 40000, Far = 60000;

    private sealed class Slot(string id, Func<SiteBase> make)
    {
        public readonly string Id = id;
        public readonly string Body = Places.Get(id).Body;
        public readonly DVec3 Dir = MathX.LatLonToDir(Places.Get(id).Lat, Places.Get(id).Lon);
        public readonly Func<SiteBase> Make = make;
        /// <summary>For everybody who waits for it to stand; made anew after it was taken down.</summary>
        public GameTask<ISite>? Wait;
        public SiteBase? Site;
        public bool Busy;
        /// <summary>Failures in a row, and when to try again.</summary>
        public int Fails;
        public double Next;
    }

    private readonly GameCore g;
    private readonly RenderHost _host;
    private readonly Slot[] _slots;

    /// <summary>The light from the surroundings is weaker than outside.</summary>
    private bool _dim;

    public string Name => "sites";
    public double OpenSky { get; private set; } = 1;

    public Sites(GameCore game, RenderHost host)
    {
        (g, _host) = (game, host);
        _slots =
        [
            new Slot("daedalus", () => new Daedalus(g, host)), new Slot("candor", () => new Candor(g, host)), new Slot("ligeia", () => new Ligeia(g, host)),
            new Slot("conamara", () => new Conamara(g, host)), new Slot("damascus", () => new Damascus(g, host)), new Slot("verona", () => new Verona(g, host)),
            new Slot("triton_feld", () => new TritonFeld(g, host)),
        ];
        g.Events.On("surface", _ => DropAll());
    }

    /// <summary>Compiling takes too long for a frame in flight, so it is done now. Without it the places work as well.</summary>
    public async GameTask Init()
    {
        foreach (var prepare in (Func<RenderHost, GameTask>[])[Daedalus.Prepare, Candor.Prepare, Ligeia.Prepare, Conamara.Prepare, Damascus.Prepare, Verona.Prepare, TritonFeld.Prepare])
        {
            try
            {
                await prepare(_host);
            }
            catch (Exception e)
            {
                g.Warn("places", e);
            }
        }
    }

    private static double Seconds => Time.GetTicksMsec() / 1000.0;

    /// <summary>Terrain of the reference body if it is complete.</summary>
    private Terrain? Ground => g.SurfaceReady ? g.Ground as Terrain : null;

    private double Distance(Slot s, Terrain? terrain) =>
        terrain is not null && s.Body == g.World.Ref.Id && g.Mode != "cruise" ? g.View.Pos.DistanceTo(s.Dir * terrain.Tree.R) : double.PositiveInfinity;

    /// <summary>Reference pictures wait for the places around the camera.</summary>
    public bool Ready
    {
        get
        {
            foreach (var s in _slots) if (s.Site?.Ready != true && Distance(s, Ground) < Near) return false;
            return true;
        }
    }

    public GameTask<ISite> WhenReady(string placeId)
    {
        if (Find(placeId) is not { } s)
        {
            var none = new GameTask<ISite>();
            none.Reject(new ArgumentException("kein Schauplatz: " + placeId));
            return none;
        }
        return s.Site is { Ready: true } site ? GameTask.FromResult<ISite>(site) : s.Wait ??= new GameTask<ISite>();
    }

    public ISite? Site(string placeId) => Find(placeId)?.Site is { Ready: true } site ? site : null;

    private Slot? Find(string id)
    {
        foreach (var s in _slots) if (s.Id == id) return s;
        return null;
    }

    private void DropAll()
    {
        foreach (var s in _slots)
        {
            if (s.Site is { Ready: true } site) site.Clear();
            s.Fails = 0;
            s.Next = 0;
        }
    }

    public void OnRef(string from, string to) => DropAll();

    public void Update(double dt)
    {
        var terrain = Ground;
        foreach (var s in _slots)
        {
            var d = Distance(s, terrain);
            if (s.Site is { Ready: true } site)
            {
                if (d > Far || site.Terrain != terrain) site.Clear();
                else site.Update(dt);
            }
            else if (d > Far) (s.Fails, s.Next) = (0, 0);
            else if (!s.Busy && d < Near && Seconds >= s.Next) Load(s, terrain!);
        }
    }

    private async void Load(Slot s, Terrain terrain)
    {
        s.Busy = true;
        var site = s.Site;
        try
        {
            if (site is null)
            {
                s.Site = site = s.Make();
                _host.AddChild(site.Root);
            }
            await site.Load(terrain);
            if (g.Terrain != terrain || g.World.Ref.Id != s.Body)
            {
                site.Clear();
                return;
            }
            site.Show();
            s.Fails = 0;
            g.Events.Emit("site", new IdEvent(s.Id));
            var wait = s.Wait;
            s.Wait = null;
            wait?.Resolve(site);
        }
        catch (Exception e)
        {
            s.Next = Seconds + Math.Min(30, Math.Pow(2, ++s.Fails));
            if (s.Fails == 2) g.Ui?.Notify(Loc.L("Spieldaten nicht lesbar. Ist das Spiel vollständig?", "Game data unreadable. Is the game complete?"), "warn");
            g.Warn("Schauplatz " + s.Id, e);
            site?.Clear();
        }
        finally
        {
            s.Busy = false;
        }
    }

    public void Late(double dt)
    {
        OpenSky = 1;
        foreach (var s in _slots)
        {
            if (s.Site is not { Ready: true } site) continue;
            _host.Place(site.Root, site.Origin, site.Quat);
            site.Late(dt);
            OpenSky = Math.Min(OpenSky, site.Indoor);
        }
        // Light from the surroundings on figure and ship follows the share of the sky at the player.
        if (_host.Sky is not { } sky || (OpenSky >= 0.999 && !_dim)) return;
        sky.Intensity += (OpenSky - sky.Intensity) * Math.Min(1, dt * 5);
        _dim = OpenSky < 0.999 || sky.Intensity < 0.995;
        if (!_dim) sky.Intensity = 1;
    }
}
