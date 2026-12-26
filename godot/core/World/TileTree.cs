using Echolot.Core.Maths;

namespace Echolot.Core.World;

/// <summary>A node of the quadtree on one face of the cube.</summary>
public sealed class Tile
{
    public enum Phase : byte { Absent, Building, Loaded }

    public readonly TileJob Job;
    public readonly Tile? Parent;
    /// <summary>Edge in m.</summary>
    public readonly double Edge;
    /// <summary>Corner and edge in the parameters of the face.</summary>
    public readonly double U0, V0, Size;
    /// <summary>Axes of the tile: along u, across, up.</summary>
    public readonly DVec3 Tangent, Bitangent, Up;
    /// <summary>Box around Center in these axes in m.</summary>
    public readonly double[] Box = new double[6];
    /// <summary>Deviation in m of the meshes with 2, 4 and 8 times the spacing.</summary>
    public readonly double[] Error = new double[3];

    public Phase State;
    /// <summary>Layer of the texture arrays, −1 = none.</summary>
    public int Layer = -1;
    /// <summary>True position of the centre.</summary>
    public DVec3 Center;
    public double Radius, CenterHeight, MinHeight, MaxHeight;
    /// <summary>Last frame in which it was looked at; in which it was shown or replaced by its children; and in which it was shown.</summary>
    public int Used, Reached, Shown;
    /// <summary>Last frame in which it belonged to the ground below the camera, the ship or the figure.</summary>
    internal int Chained;
    /// <summary>Distance to the camera, or urgency while it is waiting.</summary>
    public double Priority;
    internal Tile[]? Children, Neighbours;

    public int Level => Job.Level;

    internal Tile(Tile? parent, in TileJob job, double radius)
    {
        Parent = parent;
        Job = job;
        Size = 2.0 / (1 << job.Level);
        U0 = -1 + job.Ix * Size;
        V0 = -1 + job.Iy * Size;
        Up = CubeSphere.Dir(job.Face, U0 + Size / 2, V0 + Size / 2);
        (Tangent, Bitangent) = CubeSphere.Tangents(job.Face, Up);
        Edge = Size * Math.PI * radius / 4;
        Radius = Edge * 0.72;
        if (parent is not null) (CenterHeight, MinHeight, MaxHeight) = (parent.CenterHeight, parent.MinHeight, parent.MaxHeight);
        Center = Up * (radius + CenterHeight);
    }

    /// <summary>The box relative to the camera.</summary>
    internal OrientedBox BoxFrom(in DVec3 camera)
    {
        var b = Box;
        return new OrientedBox
        {
            Center = Center - camera + Tangent * ((b[0] + b[1]) / 2) + Bitangent * ((b[2] + b[3]) / 2) + Up * ((b[4] + b[5]) / 2),
            AxisX = Tangent, AxisY = Bitangent, AxisZ = Up,
            HalfX = (b[1] - b[0]) / 2, HalfY = (b[3] - b[2]) / 2, HalfZ = (b[5] - b[4]) / 2,
        };
    }
}

/// <summary>Where the tree puts finished meshes and shadow maps: the texture arrays of the graphics card.</summary>
public interface ITileStore
{
    void Tile(int layer, TileData data);
    void Shade(int map, float[] data);
}

/// <summary>What the tree needs to know of the camera. Position is true; Height is that of the picture in pixels.</summary>
public readonly record struct TileView(DVec3 Position, DQuat Orientation, double Fov, double Aspect, double Near, double Height)
{
    /// <summary>Size of a pixel at a distance of 1 m.</summary>
    public double PixelSize => 2 * Math.Tan(Fov * Math.PI / 360) / Height;
}

/// <summary>
/// Port of the part of Terrain in src/render/terrain.ts that needs no graphics: a quadtree per face of the cube, what is
/// loaded, what is shown and with which mesh, which tiles cast shadows into which split. The Godot side (Render/Terrain)
/// uploads and draws <see cref="Rows"/> and <see cref="CasterRows"/>. Allocates nothing per frame once loaded.
/// </summary>
public sealed partial class TileTree : IDisposable
{
    public const int DefaultLayers = 1536;
    public const int MaxLevel = 21;
    /// <summary>Most tiles in the picture.</summary>
    public const int MaxDrawn = 768;
    /// <summary>The finest spacing of the normals is between this and twice this, in m.</summary>
    private const double FinestSpacing = 0.3;
    /// <summary>A tile that has not been used for so many frames may be given up.</summary>
    private const int IdleFrames = 30;
    /// <summary>Jobs per worker that may be on their way: few, so that the order stays up to date, but enough for one frame.</summary>
    private const int FewestJobs = 3, MostJobs = 40;
    /// <summary>Uploads per frame while loading and afterwards at 60 frames per second; longer frames may take more, up to a limit.</summary>
    private const int LoadingUploads = 16, SteadyUploads = 6, MostUploads = 64;

    private static readonly Comparison<Tile> ByPriority = (a, b) =>
    {
        var c = a.Priority.CompareTo(b.Priority);
        if (c != 0) return c;
        c = a.Level.CompareTo(b.Level);
        return c != 0 ? c : (a.Job.Face, a.Job.Ix, a.Job.Iy).CompareTo((b.Job.Face, b.Job.Ix, b.Job.Iy));
    };

    private readonly Tile[] _roots = new Tile[6];
    private readonly TileWorkers _workers;
    private readonly Stack<int> _free;
    private readonly List<Tile> _loaded = [], _queue = [], _visible = [], _casters = [], _rough = [];
    private readonly List<(Tile Tile, TileData Data)> _uploads = [];
    private static readonly Comparison<(Tile Tile, TileData Data)> UploadOrder = (a, b) => ByPriority(a.Tile, b.Tile);
    private readonly Dictionary<RockJob, Action<List<Rock>>> _rockRequests = [];
    private readonly DVec3[] _sides = new DVec3[4];
    private int _frame, _busy, _jobsPerWorker = FewestJobs;
    /// <summary>Adjustment in case the layers do not suffice, and its lowest value.</summary>
    private double _fit = 1;
    private readonly double _leastFit;
    /// <summary>The graphics card has fewer layers than planned. Only then the ground may lack layers for good; see Displace.</summary>
    private readonly bool _scarce;
    private bool _loading = true, _hole, _disposed;

    // Values of the running frame, so that the recursion does not carry them along.
    private DVec3 _camera, _up, _forward;
    private double _near, _lod, _horizon;

    /// <summary>For the main thread only; the workers have their own.</summary>
    public HeightField Field { get; }
    public FarShadows Far { get; }
    public double R { get; }
    public int Layers { get; }

    /// <summary>A tile is split when it is closer than Lod times its edge.</summary>
    public double Lod { get; set; } = 1.8;
    /// <summary>Allowed deviation of the mesh in the picture, in pixels.</summary>
    public double Tol { get; set; } = 2.2;
    /// <summary>Coarser meshes in the shadow maps: factor on the allowed deviation in texels.</summary>
    public double CastTol { get; set; } = 1;
    /// <summary>More places whose ground is loaded first (ship, expected landing point; true positions).</summary>
    public List<DVec3> Focus { get; } = [];

    public int Drawn { get; private set; }
    /// <summary>Tiles and rock cells that are waiting, being built or not yet uploaded.</summary>
    public int Pending { get; private set; }
    /// <summary>The surroundings of the camera are complete.</summary>
    public bool NearReady { get; private set; }
    /// <summary>0…1: how much the look from a height applies (from a few km up to orbit).</summary>
    public double Aerial { get; private set; }
    public int LayersInUse => _loaded.Count;
    /// <summary>Waiting tiles that had to make room so far; always 0 with DefaultLayers.</summary>
    internal int Displaced { get; private set; }
    /// <summary>Tiles the present view needs.</summary>
    public int LayersNeeded => _loaded.Count - IdleTiles();
    /// <summary>In this frame every piece of ground has a tile, however coarse.</summary>
    public bool Complete => !_hole;
    public Exception? WorkerError => _workers.Error;
    public int WorkersAlive => _workers.Alive;

    public TileTree(HeightInit init, int workers, int layers = DefaultLayers)
    {
        R = init.R;
        Layers = layers;
        // Fewer layers than planned: the number of tiles goes with the square of the distance at which they are split.
        _leastFit = 0.6 * Math.Min(1, Math.Sqrt((double)layers / DefaultLayers));
        _scarce = layers < DefaultLayers;
        Field = new HeightField(init);
        Far = new FarShadows(R);
        _free = new Stack<int>(layers);
        for (var i = layers - 1; i >= 0; i--) _free.Push(i);
        for (var f = 0; f < 6; f++) _roots[f] = new Tile(null, new TileJob(f, 0, 0, 0), R);
        _workers = new TileWorkers(init, workers);
    }

    /// <summary>
    /// One frame: uploads, choice of tiles, new jobs. splits = null leaves out the casters. real = duration of the frame in
    /// s: the browser version uploads a fixed number per frame (16 while loading, 6 afterwards), which starves the ground at
    /// low frame rates. budget = most uploads, null = by duration.
    /// </summary>
    public void Update(WorldModel world, in TileView view, ShadowSplits? splits, ITileStore store, double real = 1 / 60.0, int? budget = null)
    {
        _frame++;
        // Workers that have run dry while there was more to do need more jobs per frame; otherwise fewer keep the order fresh.
        if (_workers.InFlight == 0 && _queue.Count > 0) _jobsPerWorker = Math.Min(MostJobs, _jobsPerWorker * 2);
        else if (_workers.InFlight > _workers.Count * FewestJobs) _jobsPerWorker = Math.Max(FewestJobs, _jobsPerWorker - 1);
        Collect(store);
        var usual = NearReady ? SteadyUploads : LoadingUploads;
        Upload(store, budget ?? Math.Clamp((int)Math.Ceiling(usual * real * 60 - 1e-6), usual, MostUploads));

        _camera = view.Position;
        var distance = _camera.Length;
        _up = _camera / distance;
        _near = view.Near;
        var height = distance - R;
        Aerial = GroundLook.AerialShare(height, R);
        // From a height only 30 to 50 tiles are in the picture and each normal would cover 4 to 8 pixels: there is room for more.
        _lod = Lod * _fit * (1 + 0.8 * Aerial);
        _horizon = Math.Acos(Math.Min(1, (R - 12000 * Math.Min(1, R / 1e6)) / Math.Max(distance, R)));
        SetFrustum(view);

        _queue.Clear();
        _visible.Clear();
        _casters.Clear();
        _rough.Clear();
        _hole = false;
        foreach (var root in _roots) Visit(root);
        var ready = !_hole;
        foreach (var t in _rough) ready &= t.Priority >= 60 && t.Edge * _lod <= t.Priority * 3;
        NearReady = ready;
        _loading = !ready || _rough.Count > 0;

        FillRows(view.PixelSize);
        FillCasters(splits);
        Dispatch(height);
        Far.Update(world, _camera, _workers);
        Pending = _queue.Count + _uploads.Count + _busy;
    }

    private void Collect(ITileStore store)
    {
        while (_workers.TryTake(out TileData data))
        {
            _busy--;
            _uploads.Add((Find(data.Job), data));
        }
        while (_workers.TryTake(out RockData rocks))
        {
            _busy--;
            if (_rockRequests.Remove(rocks.Job, out var done)) done(rocks.Rocks);
            _workers.Recycle(rocks);
        }
        while (_workers.TryTake(out ShadeData shade))
        {
            Far.Take(shade);
            store.Shade(shade.Job.K, shade.Data);
        }
    }

    private Tile Find(in TileJob job)
    {
        var t = _roots[job.Face];
        while (t.Level < job.Level)
        {
            var shift = job.Level - t.Level - 1;
            t = ChildrenOf(t)[(job.Ix >> shift & 1) + 2 * (job.Iy >> shift & 1)];
        }
        return t;
    }

    private void Upload(ITileStore store, int budget)
    {
        if (_uploads.Count > budget)
        {
            // What the last frame no longer asked for comes last.
            foreach (var (t, _) in _uploads) t.Priority = Distance(t) / t.Edge + t.Level * 0.03 + (t.Used >= _frame - 1 ? 0 : 1000);
        }
        if (_uploads.Count > 1) _uploads.Sort(UploadOrder);
        var n = Math.Min(budget, _uploads.Count);
        for (var i = 0; i < n; i++)
        {
            var (tile, data) = _uploads[i];
            if (_free.TryPop(out var layer) || Evict(out layer) || _scarce && Displace(tile, out layer))
            {
                store.Tile(layer, data);
                Load(tile, data, layer);
            }
            else
            {
                tile.State = Tile.Phase.Absent;
                _fit = Math.Max(_leastFit, _fit * 0.985);
            }
            _workers.Recycle(data);
        }
        if (n > 0) _uploads.RemoveRange(0, n);
        // Layers are never freed, only taken over. The browser version waits for free ones here, so a pool that was full once
        // stays at the coarser setting until the body changes.
        if (_fit < 1 && _free.Count + IdleTiles() > Layers / 6) _fit = Math.Min(1, _fit + 0.002);
    }

    /// <summary>Loaded tiles that may be given up.</summary>
    private int IdleTiles()
    {
        var idle = 0;
        foreach (var t in _loaded) if (t.Used < _frame - IdleFrames) idle++;
        return idle;
    }

    /// <summary>Gives up the leaf that has not been used for the longest time.</summary>
    private bool Evict(out int layer)
    {
        var oldest = -1;
        for (var i = 0; i < _loaded.Count; i++)
        {
            var q = _loaded[i];
            if (q.Used >= _frame - IdleFrames || q.Level <= 2 || oldest >= 0 && q.Used >= _loaded[oldest].Used || HasLoadedChild(q)) continue;
            oldest = i;
        }
        return GiveUp(oldest, out layer);
    }

    /// <summary>
    /// Every layer is in use, but some tiles only wait for their brothers. If families wait for each other like that, none ever
    /// gets complete and the ground stays coarse for good. So the least urgent one that waits makes room for a more urgent one.
    /// It is not in the picture, so no hole appears. The browser version can get stuck here. The planned
    /// number has room to spare (measured at one place of every world from 2 m to 20 km up: at most 1309 needed at a time);
    /// there a jump of the camera fills it only until what it leaves behind has been idle for IdleFrames.
    /// </summary>
    private bool Displace(Tile wanted, out int layer)
    {
        var urgency = Urgency(wanted);
        var last = -1;
        for (var i = 0; i < _loaded.Count; i++)
        {
            var q = _loaded[i];
            if (q.Shown >= _frame - 1 || q.Level <= 2 || HasLoadedChild(q)) continue;
            var u = Urgency(q);
            if (u <= urgency) continue;
            urgency = u;
            last = i;
        }
        if (last >= 0) Displaced++;
        return GiveUp(last, out layer);
    }

    /// <summary>As in Dispatch, without the difference between visible and invisible.</summary>
    private double Urgency(Tile t) => t.Chained >= _frame - 1 ? ChainUrgency(t) : Distance(t) / t.Edge + t.Level * 0.03;
    private static double ChainUrgency(Tile t) => -1 + t.Level * 0.02;

    /// <summary>Frees the layer of a loaded tile; false if there is none (index below 0).</summary>
    private bool GiveUp(int index, out int layer)
    {
        layer = -1;
        if (index < 0) return false;
        var old = _loaded[index];
        layer = old.Layer;
        old.State = Tile.Phase.Absent;
        old.Layer = -1;
        _loaded[index] = _loaded[^1];
        _loaded.RemoveAt(_loaded.Count - 1);
        return true;
    }

    private static bool HasLoadedChild(Tile t)
    {
        if (t.Children is null) return false;
        foreach (var k in t.Children) if (k.State == Tile.Phase.Loaded) return true;
        return false;
    }

    private void Load(Tile t, TileData d, int layer)
    {
        t.Layer = layer;
        t.State = Tile.Phase.Loaded;
        t.Center = d.Center;
        t.Radius = d.Radius;
        t.CenterHeight = d.CenterHeight;
        t.MinHeight = d.MinHeight;
        t.MaxHeight = d.MaxHeight;
        d.Box.CopyTo(t.Box, 0);
        d.Error.CopyTo(t.Error, 0);
        t.Used = _frame;
        _loaded.Add(t);
    }

    private Tile[] ChildrenOf(Tile t)
    {
        if (t.Children is { } known) return known;
        var children = new Tile[4];
        for (var k = 0; k < 4; k++) children[k] = new Tile(t, new TileJob(t.Job.Face, t.Level + 1, t.Job.Ix * 2 + (k & 1), t.Job.Iy * 2 + (k >> 1)), R);
        return t.Children = children;
    }

    private Tile TileAt(int face, double u, double v, int level)
    {
        var n = 1 << level;
        return Find(new TileJob(face, level, Math.Clamp((int)Math.Floor((u + 1) / 2 * n), 0, n - 1), Math.Clamp((int)Math.Floor((v + 1) / 2 * n), 0, n - 1)));
    }

    /// <summary>Distance of the camera to the box of a tile.</summary>
    private double Distance(Tile t)
    {
        var d = _camera - t.Center;
        var half = t.Edge * 0.5;
        double a = Math.Max(0, Math.Abs(d.Dot(t.Tangent)) - half), b = Math.Max(0, Math.Abs(d.Dot(t.Bitangent)) - half);
        double w = d.Dot(t.Up), high = t.MaxHeight - t.CenterHeight, low = t.MinHeight - t.CenterHeight - t.Edge * t.Edge * 0.25 / R;
        var c = w > high ? w - high : w < low ? low - w : 0;
        return Math.Sqrt(a * a + b * b + c * c);
    }

    private static bool CanSplit(Tile t) => t.Level < MaxLevel && t.Edge / (TileData.Quads * 2) > FinestSpacing;

    /// <summary>Should the tile be split at this distance?</summary>
    private bool WantsSplit(Tile t, double distance) =>
        distance < t.Edge * _lod && CanSplit(t)
        && (t.Level < 2 || Math.Acos(MathX.Clamp(t.Up.Dot(_up), -1, 1)) < _horizon + t.Radius / R + 0.12);

    /// <summary>
    /// Shows finer tiles only when everything around that is to be refined as well has come as far. Otherwise tiles
    /// several levels apart meet while loading: hilltops, craters and landing pads are missing in the coarse one, and
    /// steps many metres high with bare skirts appear. Stricter than the browser version, which only asks whether the
    /// neighbours are loaded and not whether they are shown: there gaps of two levels occur for moments.
    /// </summary>
    private bool Balanced(Tile t)
    {
        if (t.Level < 2) return true;
        if (t.Neighbours is not { } neighbours)
        {
            neighbours = t.Neighbours = new Tile[8];
            var n = 0;
            for (var j = -1; j < 2; j++)
            {
                for (var i = -1; i < 2; i++)
                {
                    if (i == 0 && j == 0) continue;
                    var (face, u, v) = CubeSphere.FromDir(CubeSphere.Dir(t.Job.Face, t.U0 + t.Size * (0.5 + i), t.V0 + t.Size * (0.5 + j)));
                    neighbours[n++] = TileAt(face, u, v, t.Level);
                }
            }
        }
        foreach (var n in neighbours)
        {
            // Goes up to what stands there now; if that is not to be split, it is as coarse as it should be.
            var there = n;
            while (there.Reached < _frame - 1 && there.Parent is { } parent) there = parent;
            if (there != n && WantsSplit(there, Distance(there))) return false;
        }
        return true;
    }

    private void Visit(Tile t)
    {
        t.Used = _frame;
        if (t.State == Tile.Phase.Loaded) t.Reached = _frame;
        var distance = t.Level < 2 ? 0 : Distance(t);
        var tooCoarse = false;
        if (WantsSplit(t, distance))
        {
            var children = ChildrenOf(t);
            var complete = true;
            foreach (var k in children)
            {
                k.Used = _frame;
                if (k.State == Tile.Phase.Loaded) continue;
                complete = false;
                if (k.State == Tile.Phase.Absent) _queue.Add(k);
            }
            // Too few layers for everything: the neighbours may never come as far, so nobody waits for them any more.
            if (complete && _loading && !(_scarce && _fit <= _leastFit) && !Balanced(t)) complete = false;
            if (complete || t.State != Tile.Phase.Loaded)
            {
                foreach (var k in children) if (k.State == Tile.Phase.Loaded) Visit(k);
                if (complete) return;
            }
            tooCoarse = true;
        }
        if (t.State == Tile.Phase.Loaded)
        {
            Show(t, distance);
            if (tooCoarse && (distance < 1500 || t.Edge * _lod > distance * 3)) _rough.Add(t);
        }
        else
        {
            _hole = true;
            if (t.State == Tile.Phase.Absent) _queue.Add(t);
        }
    }

    private void Show(Tile t, double distance)
    {
        t.Priority = distance;
        t.Shown = _frame;
        if (t.Level > 1)
        {
            var angle = Math.Acos(MathX.Clamp(t.Up.Dot(_up), -1, 1));
            if (angle > _horizon + t.Radius / R + Math.Acos(Math.Min(1, R / (R + Math.Max(0, t.MaxHeight)))) + 0.01) return;
        }
        if (distance < 2800) _casters.Add(t);
        if (InView(t)) _visible.Add(t);
    }

    private void SetFrustum(in TileView view)
    {
        double ty = Math.Tan(view.Fov * Math.PI / 360), tx = ty * view.Aspect;
        double cx = 1 / Math.Sqrt(1 + tx * tx), cy = 1 / Math.Sqrt(1 + ty * ty);
        // Normals of the four sides, pointing inwards; all of them pass through the camera.
        _sides[0] = new DVec3(cx, 0, -tx * cx).Rotate(view.Orientation);
        _sides[1] = new DVec3(-cx, 0, -tx * cx).Rotate(view.Orientation);
        _sides[2] = new DVec3(0, cy, -ty * cy).Rotate(view.Orientation);
        _sides[3] = new DVec3(0, -cy, -ty * cy).Rotate(view.Orientation);
        _forward = (-DVec3.UnitZ).Rotate(view.Orientation);
    }

    /// <summary>Box of the tile against the four sides of the view.</summary>
    private bool InView(Tile t)
    {
        var box = t.BoxFrom(_camera);
        foreach (ref readonly var n in _sides.AsSpan()) if (n.Dot(box.Center) < -box.Extent(n) - 0.5) return false;
        return true;
    }

    private bool BallInView(in DVec3 center, double radius)
    {
        foreach (ref readonly var n in _sides.AsSpan()) if (n.Dot(center) < -radius) return false;
        return _forward.Dot(center) >= _near - radius;
    }

    /// <summary>
    /// Requests the whole chain of tiles below a true position at once instead of level by level: so the ground below ship
    /// and figure is there first.
    /// </summary>
    private void Chain(in DVec3 pos)
    {
        var length = pos.Length;
        var dir = pos * (1 / length);
        var (face, u, v) = CubeSphere.FromDir(dir);
        var height = Math.Max(0, length - R - Field.Height(dir, 50));
        var t = _roots[face];
        while (t.Level < MaxLevel && (t.Level < 2 || height < t.Edge * _lod && CanSplit(t)))
        {
            var n = 2 << t.Level;
            int x = Math.Min(n - 1, (int)Math.Floor((u + 1) / 2 * n)), y = Math.Min(n - 1, (int)Math.Floor((v + 1) / 2 * n));
            var children = ChildrenOf(t);
            foreach (var k in children)
            {
                k.Used = k.Chained = _frame;
                if (k.State != Tile.Phase.Absent) continue;
                k.Priority = ChainUrgency(k);
                _queue.Add(k);
            }
            t = children[(x & 1) + 2 * (y & 1)];
        }
    }

    /// <summary>Jobs by urgency: nearest first in relation to their size, visible before invisible.</summary>
    private void Dispatch(double height)
    {
        foreach (var t in _queue) t.Priority = Distance(t) / t.Edge + t.Level * 0.03 + (BallInView(t.Center - _camera, t.Radius * 1.3) ? 0 : 1.6);
        if (height < 60000)
        {
            Chain(_camera);
            foreach (var p in Focus) Chain(p);
        }
        if (_queue.Count == 0) return;
        _queue.Sort(ByPriority);
        foreach (var t in _queue)
        {
            if (t.State != Tile.Phase.Absent) continue;
            if (!Idle) break;
            t.State = Tile.Phase.Building;
            _busy++;
            _workers.Request(t.Job);
        }
    }

    private bool Idle => _busy < _workers.Count * _jobsPerWorker;

    /// <summary>
    /// Has a cell of rocks computed; done gets the list during a later Update and must copy what it keeps. False = no
    /// capacity right now.
    /// </summary>
    public bool RequestRocks(in RockJob job, Action<List<Rock>> done)
    {
        if (_disposed || _queue.Count > 24 || !Idle) return false;
        _busy++;
        _rockRequests[job] = done;
        _workers.Request(job);
        return true;
    }

    /// <summary>Does the ground around a true position stand at its final level within radius?</summary>
    public bool Settled(in DVec3 pos, double radius)
    {
        foreach (var t in _rough)
        {
            var q = radius + t.Radius;
            if (t.Center.DistanceToSq(pos) < q * q) return false;
        }
        return NearReady;
    }

    /// <summary>The tile that stands for the ground in a direction in this frame, or null = hole.</summary>
    public Tile? ShownAt(in DVec3 dir)
    {
        var (face, u, v) = CubeSphere.FromDir(dir);
        for (var t = _roots[face]; ;)
        {
            if (t.State == Tile.Phase.Loaded && t.Shown == _frame) return t;
            if (t.Children is not { } children) return null;
            t = children[(u >= t.U0 + t.Size / 2 ? 1 : 0) + (v >= t.V0 + t.Size / 2 ? 2 : 0)];
        }
    }

    /// <summary>Terrain height in m over the reference radius below a true position.</summary>
    public double HeightAt(in DVec3 pos, double spacing = 0.3) => Field.Height(pos * (1 / pos.Length), spacing);

    public double Altitude(in DVec3 pos)
    {
        var length = pos.Length;
        return length - R - Field.Height(pos * (1 / length), 0.3);
    }

    public DVec3 NormalAt(in DVec3 pos, double eps = 0.5)
    {
        var up = pos * (1 / pos.Length);
        var east = new DVec3(up.Z, 0, -up.X);
        if (east.LengthSq < 1e-9) east = DVec3.UnitX;
        east = east.Normalized();
        var north = up.Cross(east);
        var k = eps / R;
        double dx = (Beside(up, east, k) - Beside(up, east, -k)) / (2 * eps), dy = (Beside(up, north, k) - Beside(up, north, -k)) / (2 * eps);
        return up.AddScaled(east, -dx).AddScaled(north, -dy).Normalized();
    }

    private double Beside(in DVec3 up, in DVec3 axis, double k)
    {
        var d = up + axis * k;
        return Field.Height(d * (1 / d.Length), 0.3);
    }

    /// <summary>Stops the threads. Rock requests under way are never answered.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _workers.Dispose();
        _rockRequests.Clear();
    }
}
