using Echolot.Core.Maths;

namespace Echolot.Core.World;

/// <summary>A rock for figures and machines: centre (true position), radius for collisions, height of its top above the ground.</summary>
public readonly record struct RockHit(DVec3 Pos, double R, double Top, double DistanceSq);

/// <summary>A circle without scattered rocks (places). Call <see cref="RockField.Refresh"/> after a change.</summary>
public sealed class RockCircle(DVec3 center, double radius)
{
    public DVec3 Center = center;
    public double Radius = radius;
}

/// <summary>Reach (factor), smallest size drawn, and from which size on the finest and the middle mesh are used, in pixels.</summary>
public readonly record struct RockDetail(double Reach, double MinPixels, double HighPixels, double LowPixels);

/// <summary>
/// Port of the part of src/render/rocks.ts that needs no graphics: cells of rocks around the camera per size class, built by
/// the terrain workers; which rocks are drawn with which mesh; which of them cast shadows into which split; and the rocks
/// as obstacles. The Godot side (Render/Rocks) draws <see cref="Rows"/> and <see cref="CasterRows"/>, moved by
/// <see cref="Anchor"/> minus the camera.
/// </summary>
public sealed class RockField
{
    /// <summary>Meshes: full, coarse, icosahedron.</summary>
    public const int Meshes = 3;
    private const int Classes = 4;
    /// <summary>Cosine of the turn after which rocks are chosen again (8°); the choice reaches further than that.</summary>
    private const double TurnLimit = 0.9903;
    private const double TurnMargin = 0.14, ViewMargin = 0.175;
    /// <summary>A rock casts into a split if it is larger than this many texels.</summary>
    private const double TexelsToCast = 1.6, TexelsForMiddleMesh = 14;

    private sealed class Cell
    {
        public int Class, Ix, Iy, Face;
        public DVec3 Origin;
        public Rock[]? Rocks;
        /// <summary>Position relative to Center with sinking, diameter, rotation: 8 numbers per rock.</summary>
        public float[] Baked = [];
        public DVec3 Center;
        public double Radius;
        public int Used;
        public bool Waiting;
        /// <summary>May be shown: the terrain below stands at its final level.</summary>
        public bool Settled;
    }

    private readonly record struct Entry(Cell Cell, int Index, int Group, float X, float Y, float Z);

    private readonly Dictionary<(int Face, int Ix, int Iy), Cell>[] _cells = [[], [], [], []];
    private readonly int[] _levels = new int[Classes];
    private readonly RockLook _look;
    private readonly TileTree _tree;
    private readonly int _variants, _seed;
    private readonly int[] _most = new int[Meshes], _used = new int[Meshes], _casterUsed = new int[Meshes];
    private readonly Entry[] _entries, _casterEntries;
    private int _entryCount, _casterCount;
    private readonly List<RockHit> _hits = [];
    private static readonly Comparison<RockHit> Nearer = (a, b) => a.DistanceSq.CompareTo(b.DistanceSq);

    private DVec3 _look0, _lastScan = new(1e99, 0, 0);
    private double _fov, _farEnd;
    private bool _dirty, _waiting;
    private int _frame;

    public List<RockCircle> Excluded { get; } = [];
    /// <summary>Rocks in the picture.</summary>
    public int Count { get; private set; }
    /// <summary>Cells still to come.</summary>
    public int Pending { get; private set; }
    /// <summary>Some rocks are not shown yet because the ground below them is still coarse.</summary>
    public bool Waiting => _waiting || _dirty;
    /// <summary>Most rocks with a mesh, in the picture and as casters.</summary>
    public int Most(int mesh) => _most[mesh];
    /// <summary>True position the rows are relative to.</summary>
    public DVec3 Anchor { get; private set; } = new(1e99, 0, 0);
    /// <summary>Counts up whenever the rows have changed.</summary>
    public int Version { get; private set; }

    /// <summary>One group per mesh. Texels: position relative to Anchor and diameter · rotation · variant, brightness, random number, reach.</summary>
    public DrawRows Rows { get; }
    /// <summary>The same for casters; group = range of splits · 3 + mesh.</summary>
    public DrawRows CasterRows { get; }

    /// <param name="tree">The terrain; its workers build the cells.</param>
    /// <param name="look">Amount and sizes.</param>
    /// <param name="variants">Number of different rocks in the model.</param>
    /// <param name="bodyId">Gives the seed.</param>
    /// <param name="half">Only half as many at once (lowest quality).</param>
    public RockField(TileTree tree, RockLook look, int variants, string bodyId, bool half)
    {
        _tree = tree;
        _look = look;
        _variants = variants;
        var seed = 17;
        foreach (var c in bodyId) seed = unchecked(seed * 31 + c);
        _seed = seed;
        var face = tree.R * Math.PI / 2;
        for (var k = 0; k < Classes; k++) _levels[k] = (int)Math.Max(1, MathX.Round(Math.Log2(face / RockScatter.Classes[k].Cell)));
        int[] most = [48, 520, 8000];
        for (var i = 0; i < Meshes; i++) _most[i] = half ? most[i] / 2 : most[i];
        _entries = new Entry[_most.Sum()];
        _casterEntries = new Entry[_most.Sum()];
        Rows = new DrawRows(3, _entries.Length, Meshes);
        CasterRows = new DrawRows(3, _casterEntries.Length, CasterRange.Count * Meshes);
    }

    /// <summary>Chooses anew with the next Update (after changing <see cref="Excluded"/> or the quality).</summary>
    public void Refresh() => _dirty = true;

    /// <summary>One frame: requests cells and chooses the rocks anew if the camera has moved or turned enough.</summary>
    public void Update(in TileView view, ShadowSplits splits, in RockDetail detail)
    {
        _frame++;
        var altitude = _tree.Altitude(view.Position);
        if (Pending > 0 || _lastScan.DistanceToSq(view.Position) > 4) Scan(view.Position, altitude, detail.Reach);
        if (_waiting && _frame % 6 == 0) _dirty = true;
        var forward = (-DVec3.UnitZ).Rotate(view.Orientation);
        var farEnd = splits.Count == 0 ? 0 : splits.Ends[splits.Count - 1];
        if (_dirty || Anchor.DistanceTo(view.Position) > Math.Max(0.4, Math.Min(20, altitude * 0.03)) || forward.Dot(_look0) < TurnLimit
            || Math.Abs(view.Fov - _fov) > 2 || farEnd != _farEnd)
        {
            _farEnd = farEnd;
            Choose(view, forward, altitude, splits, detail);
        }
    }

    /// <summary>Finds the cells that are needed and requests the missing ones.</summary>
    private void Scan(in DVec3 camera, double altitude, double reach)
    {
        _lastScan = camera;
        var up = camera.Normalized();
        var (east, north) = MathX.EastNorth(up);
        double R = _tree.R;
        var open = 0;
        var total = 0;
        for (var k = 0; k < Classes; k++)
        {
            var c = RockScatter.Classes[k];
            int level = _levels[k], n = 1 << level;
            double edge = R * Math.PI / 2 / n, range = c.Range * reach;
            if (altitude > range) continue;
            var r = Math.Sqrt(range * range - altitude * altitude) + edge * 0.7;
            var s = (int)Math.Ceiling(r / (edge * 0.7));
            for (var i = -s; i <= s; i++)
            {
                for (var j = -s; j <= s; j++)
                {
                    double a = i * edge * 0.7, b = j * edge * 0.7;
                    if (a * a + b * b > r * r) continue;
                    var (face, u, v) = CubeSphere.FromDir(up.AddScaled(east, a / R).AddScaled(north, b / R).Normalized());
                    int ix = Math.Min(n - 1, (int)Math.Floor((u + 1) / 2 * n)), iy = Math.Min(n - 1, (int)Math.Floor((v + 1) / 2 * n));
                    if (!_cells[k].TryGetValue((face, ix, iy), out var cell))
                    {
                        cell = new Cell { Class = k, Face = face, Ix = ix, Iy = iy, Origin = CubeSphere.Dir(face, -1 + (ix + 0.5) * 2 / n, -1 + (iy + 0.5) * 2 / n) * R };
                        _cells[k].Add((face, ix, iy), cell);
                    }
                    if (cell.Used < _frame - 600) cell.Settled = false;
                    cell.Used = _frame;
                    if (cell.Rocks is null && !cell.Waiting) Request(cell, level);
                    if (cell.Rocks is null) open++;
                }
            }
        }
        Pending = open;
        foreach (var cells in _cells) total += cells.Count;
        if (total <= 500) return;
        foreach (var cells in _cells)
        {
            foreach (var (key, cell) in cells) if (cell.Used < _frame - 200) cells.Remove(key);
        }
    }

    private void Request(Cell cell, int level) =>
        cell.Waiting = _tree.RequestRocks(new RockJob(cell.Face, level, cell.Ix, cell.Iy, cell.Class, _look.K, _look.Exp, _look.Clump, _variants, _seed), rocks =>
        {
            cell.Rocks = [.. rocks];
            cell.Waiting = false;
            Bake(cell);
            _dirty = true;
        });

    /// <summary>Position and rotation of the rocks once and for all: partly sunken, half aligned to the slope.</summary>
    private static void Bake(Cell cell)
    {
        var rocks = cell.Rocks!;
        cell.Baked = new float[rocks.Length * 8];
        if (rocks.Length == 0) return;
        var center = DVec3.Zero;
        foreach (ref readonly var r in rocks.AsSpan()) center += r.Pos;
        cell.Center = center / rocks.Length;
        for (var i = 0; i < rocks.Length; i++)
        {
            ref readonly var r = ref rocks[i];
            var up = r.Pos.Normalized();
            var p = r.Pos - cell.Center - up * Sinking(r);
            var q = DQuat.FromUnitVectors(DVec3.UnitY, r.Normal.Lerp(up, 0.35).Normalized()) * DQuat.FromAxisAngle(DVec3.UnitY, r.Angle);
            var o = cell.Baked.AsSpan(i * 8, 8);
            (o[0], o[1], o[2], o[3]) = ((float)p.X, (float)p.Y, (float)p.Z, (float)r.D);
            (o[4], o[5], o[6], o[7]) = ((float)q.X, (float)q.Y, (float)q.Z, (float)q.W);
            cell.Radius = Math.Max(cell.Radius, p.Length + r.D);
        }
    }

    private static double Sinking(in Rock r) => r.D * (0.06 + 0.2 * r.Sink);

    private bool IsExcluded(in Rock r)
    {
        foreach (var q in Excluded)
        {
            var reach = q.Radius + r.D * 0.4;
            if (r.Pos.DistanceToSq(q.Center) < reach * reach) return true;
        }
        return false;
    }

    private void Choose(in TileView view, in DVec3 forward, double altitude, ShadowSplits splits, in RockDetail detail)
    {
        _dirty = _waiting = false;
        Anchor = view.Position;
        _look0 = forward;
        _fov = view.Fov;
        Array.Clear(_used);
        Array.Clear(_casterUsed);
        _entryCount = _casterCount = 0;
        var tan = Math.Tan(view.Fov * Math.PI / 360);
        var pixels = view.Height / (2 * tan);
        // Cone of the picture: half its diagonal and 10° more.
        var angle = Math.Min(1.5, Math.Atan(tan * MathX.Hypot(1, view.Aspect)) + ViewMargin);
        double cos = Math.Cos(angle), sin = Math.Sin(angle), corner = Math.Sqrt(1 + tan * tan * (1 + view.Aspect * view.Aspect));
        // The choice stays while the camera turns and moves a little, so the splits are taken larger by that.
        Span<double> margin = stackalloc double[ShadowSplits.Max];
        for (var k = 0; k < splits.Count; k++) margin[k] = splits.Ends[k] * corner * TurnMargin + 1;

        for (var cls = Classes - 1; cls >= 0; cls--)
        {
            var range = RockScatter.Classes[cls].Range * detail.Reach;
            if (altitude > range) continue;
            foreach (var cell in _cells[cls].Values)
            {
                if (cell.Rocks is not { Length: > 0 } rocks) continue;
                if (!cell.Settled)
                {
                    if (!_tree.Settled(cell.Center, cell.Radius))
                    {
                        _waiting = true;
                        continue;
                    }
                    cell.Settled = true;
                }
                var o = cell.Center - view.Position;
                var distance = o.Length;
                if (distance - cell.Radius > range) continue;
                var along = o.Dot(forward);
                var seen = along * sin - Math.Sqrt(Math.Max(0, distance * distance - along * along)) * cos > -cell.Radius;
                var reached = 0;
                for (var k = Math.Min(cls, splits.Count - 1); k >= 0; k--) if (splits.Reaches(k, o, cell.Radius + margin[k])) reached |= 1 << k;
                if (!seen && reached == 0) continue;
                for (var i = 0; i < rocks.Length; i++)
                {
                    var b = cell.Baked.AsSpan(i * 8, 4);
                    var p = new DVec3(o.X + b[0], o.Y + b[1], o.Z + b[2]);
                    double r2 = p.LengthSq, D = b[3];
                    if (r2 > range * range) continue;
                    var size = D / Math.Sqrt(r2) * pixels;
                    if (size < detail.MinPixels || Excluded.Count > 0 && IsExcluded(rocks[i])) continue;
                    var mesh = size > detail.HighPixels ? 0 : size > detail.LowPixels ? 1 : 2;
                    if (seen)
                    {
                        var a = p.Dot(forward);
                        if (a * sin - Math.Sqrt(Math.Max(0, r2 - a * a)) * cos > -D) Put(new Entry(cell, i, 0, (float)p.X, (float)p.Y, (float)p.Z), mesh);
                    }
                    if (reached != 0) Cast(cell, i, p, D, mesh, reached, splits, margin);
                }
            }
        }
        Fill(Rows, _entries.AsSpan(0, _entryCount), detail.Reach, boxes: false);
        Fill(CasterRows, _casterEntries.AsSpan(0, _casterCount), detail.Reach, boxes: true);
        Count = _entryCount;
        Version++;
        // Entries must not keep cells of a former place alive.
        Array.Clear(_entries, _entryCount, _entries.Length - _entryCount);
        Array.Clear(_casterEntries, _casterCount, _casterEntries.Length - _casterCount);
    }

    /// <summary>Shadows only in splits whose texels resolve the rock; from afar the coarse mesh is enough.</summary>
    private void Cast(Cell cell, int i, in DVec3 p, double D, int mesh, int reached, ShadowSplits splits, ReadOnlySpan<double> margin)
    {
        int low = -1, high = -1;
        for (var k = 0; k < splits.Count; k++)
        {
            if ((reached & 1 << k) == 0 || D <= splits.Texel(k) * TexelsToCast || !splits.Reaches(k, p, D + margin[k])) continue;
            if (low < 0) low = k;
            high = k;
        }
        if (low < 0) return;
        if (low > 0) mesh = D > splits.Texel(low) * TexelsForMiddleMesh && mesh < 2 ? 1 : 2;
        while (mesh < Meshes - 1 && _casterUsed[mesh] >= _most[mesh]) mesh++;
        if (_casterUsed[mesh] >= _most[mesh]) return;
        _casterUsed[mesh]++;
        _casterEntries[_casterCount++] = new Entry(cell, i, CasterRange.Of(low, high) * Meshes + mesh, (float)p.X, (float)p.Y, (float)p.Z);
    }

    /// <summary>A mesh that is used up is replaced by the next coarser one.</summary>
    private void Put(in Entry entry, int mesh)
    {
        while (mesh < Meshes - 1 && _used[mesh] >= _most[mesh]) mesh++;
        if (_used[mesh] >= _most[mesh]) return;
        _used[mesh]++;
        _entries[_entryCount++] = entry with { Group = mesh };
    }

    private static void Fill(DrawRows rows, ReadOnlySpan<Entry> entries, double reach, bool boxes)
    {
        rows.Clear();
        foreach (ref readonly var e in entries) rows.Count[e.Group]++;
        rows.Arrange();
        foreach (ref readonly var e in entries)
        {
            var row = rows.Next(e.Group);
            ref readonly var rock = ref e.Cell.Rocks![e.Index];
            row[0] = e.X;
            row[1] = e.Y;
            row[2] = e.Z;
            e.Cell.Baked.AsSpan(e.Index * 8 + 3, 5).CopyTo(row[3..]);
            row[8] = rock.Variant;
            row[9] = (float)rock.Alb;
            row[10] = (float)rock.Random;
            row[11] = (float)(RockScatter.Classes[e.Cell.Class].Range * reach);
            if (boxes) rows.Box[e.Group].Add(new DVec3(e.X, e.Y, e.Z), rock.D);
        }
    }

    /// <summary>
    /// Rocks from 0.3 m in diameter within r of a true position, the nearest first. The list is reused by the next call.
    /// </summary>
    public IReadOnlyList<RockHit> Nearest(in DVec3 pos, double r)
    {
        _hits.Clear();
        var ground = pos.WithLength(_tree.R);
        for (var cls = 1; cls < Classes; cls++)
        {
            var reach = r + RockScatter.Classes[cls].Cell * 1.3;
            foreach (var cell in _cells[cls].Values)
            {
                if (cell.Rocks is not { } rocks || cell.Origin.DistanceToSq(ground) > reach * reach) continue;
                foreach (ref readonly var rock in rocks.AsSpan())
                {
                    var D = rock.D;
                    var q = r + D * 0.5;
                    if (D < 0.3 || rock.Pos.DistanceToSq(pos) > q * q || Excluded.Count > 0 && IsExcluded(rock)) continue;
                    var sunken = Sinking(rock);
                    var center = rock.Pos * (1 + (D * 0.33 - sunken) / rock.Pos.Length);
                    _hits.Add(new RockHit(center, D * 0.42, D * 0.62 - sunken, center.DistanceToSq(pos)));
                }
            }
        }
        _hits.Sort(Nearer);
        return _hits;
    }

    /// <summary>
    /// Pushes a figure sideways out of rocks that are higher than a step; its speed glides along them.
    /// </summary>
    public void Push(ref DVec3 pos, ref DVec3 vel, in DVec3 up, double radius = 0.3)
    {
        Nearest(pos, radius);
        foreach (var hit in _hits)
        {
            if (hit.Top < 0.38) continue;
            var away = pos - hit.Pos;
            var y = away.Dot(up);
            if (y > hit.Top * 0.55) continue;
            away = away.AddScaled(up, -y);
            double d = away.Length, q = hit.R * 0.92 + radius;
            if (d >= q || d < 1e-4) continue;
            away /= d;
            pos = pos.AddScaled(away, q - d);
            var inwards = vel.Dot(away);
            if (inwards < 0) vel = vel.AddScaled(away, -inwards);
        }
    }
}
