using Echolot.Core.Maths;

namespace Echolot.Core.World;

/// <summary>
/// The rows the shaders read, four floats per texel, and where each group begins. All rows of a group are drawn with one
/// call.
/// </summary>
public sealed class DrawRows(int texels, int capacity, int groups)
{
    /// <summary>Texels per row.</summary>
    public int Texels { get; } = texels;
    public int Capacity { get; } = capacity;
    public float[] Data { get; } = new float[texels * capacity * 4];
    public int[] Start { get; } = new int[groups];
    public int[] Count { get; } = new int[groups];
    /// <summary>Boxes of the groups relative to the camera; only filled for casters.</summary>
    public Bounds[] Box { get; } = new Bounds[groups];
    public int Total { get; private set; }

    /// <summary>Lays the groups out one after the other by their counts and clears the counts for filling.</summary>
    internal void Arrange()
    {
        Total = 0;
        for (var i = 0; i < Count.Length; i++)
        {
            Start[i] = Total;
            Total += Count[i];
            Count[i] = 0;
            Box[i] = Bounds.Empty;
        }
    }

    /// <summary>The next row of a group.</summary>
    internal Span<float> Next(int group) => Data.AsSpan((Start[group] + Count[group]++) * Texels * 4, Texels * 4);

    internal void Clear()
    {
        Array.Clear(Count);
        Total = 0;
    }
}

public sealed partial class TileTree
{
    /// <summary>
    /// Mesh widths: the same tile is drawn more coarsely as long as the deviation stays below a pixel (shadow: a texel).
    /// </summary>
    public static readonly int[] Steps = [1, 2, 4, 8];
    /// <summary>Coordinates of the ground wrap after this many metres: for grain, and for large patterns.</summary>
    private const double FineWrap = 1024, CoarseWrap = 1 << 21;
    /// <summary>Distance at which nothing is morphed.</summary>
    private const double Never = 1e12;
    private const int MaxCasters = 1024;
    /// <summary>Splits that end further away than this only need casters for visible ground; things on it are at most StandingHeight tall.</summary>
    private const double FarSplit = 100, StandingHeight = 40;
    /// <summary>Allowed deviation in texels per split: strictest close up, as in the browser version.</summary>
    private static readonly double[] SplitTolerance = [0.5, 1, 0.8, 0.8];

    private readonly byte[] _visibleStep = new byte[MaxDrawn];
    private readonly short[] _casterGroup = new short[MaxCasters];

    /// <summary>
    /// Picture, one group per mesh width. Texels: centre relative to the camera and layer · ground coordinates wrapped at
    /// 1024 m, edge, distance scale of the normals · ground coordinates wrapped at 2^21 m, mesh width, distance scale of the
    /// mesh · quadrant within the parent, layer of the parent, face.
    /// </summary>
    public DrawRows Rows { get; } = new(4, MaxDrawn, 4);

    /// <summary>Casters, group = range of splits (<see cref="CasterRange"/>) · 4 + mesh width. Texels: centre and layer · distance scale of the mesh.</summary>
    public DrawRows CasterRows { get; } = new(2, MaxCasters, CasterRange.Count * 4);

    /// <summary>The coarsest mesh whose deviation stays below the limit.</summary>
    private static int StepFor(Tile t, double limit) => t.Error[2] < limit ? 3 : t.Error[1] < limit ? 2 : t.Error[0] < limit ? 1 : 0;

    /// <summary>Triangles of a tile with the mesh of this step, with skirt.</summary>
    public static int Triangles(int step)
    {
        var quads = TileData.Quads / Steps[step] + 2;
        return quads * quads * 2;
    }

    private static double Wrap(double a, double m) => (a % m + m) % m;

    /// <summary>Per tile the coarsest mesh that deviates by less than a pixel; normals and colour are not touched by it.</summary>
    private void FillRows(double pixelSize)
    {
        _visible.Sort(ByPriority);
        var n = Drawn = Math.Min(MaxDrawn, _visible.Count);
        var limit = Tol * pixelSize;
        Rows.Clear();
        for (var i = 0; i < n; i++)
        {
            var t = _visible[i];
            var step = StepFor(t, limit * Math.Max(1, t.Priority));
            _visibleStep[i] = (byte)step;
            Rows.Count[step]++;
        }
        Rows.Arrange();
        for (var i = 0; i < n; i++)
        {
            var t = _visible[i];
            int step = _visibleStep[i];
            var row = Rows.Next(step);
            var parent = t.Parent is { State: Tile.Phase.Loaded } p ? p : null;
            double u = t.U0 * Math.PI / 4 * R, v = t.V0 * Math.PI / 4 * R, ownScale = parent is null ? Never : t.Edge * _lod;
            var c = t.Center - _camera;
            row[0] = (float)c.X;
            row[1] = (float)c.Y;
            row[2] = (float)c.Z;
            row[3] = t.Layer;
            row[4] = (float)Wrap(u, FineWrap);
            row[5] = (float)Wrap(v, FineWrap);
            row[6] = (float)t.Edge;
            row[7] = (float)ownScale;
            row[8] = (float)Wrap(u, CoarseWrap);
            row[9] = (float)Wrap(v, CoarseWrap);
            row[10] = Steps[step];
            // Odd points glide onto the next coarser mesh before that takes over; the full mesh also onto the parent.
            row[11] = (float)Math.Min(step > 0 ? Never : ownScale, step < 3 ? t.Error[step] / (limit * 1.92) : Never);
            row[12] = t.Job.Ix & 1;
            row[13] = t.Job.Iy & 1;
            row[14] = (parent ?? t).Layer;
            row[15] = t.Job.Face;
        }
    }

    /// <summary>Casters, also behind the camera: only tiles whose shadow reaches a split, as coarse as the finest of these splits allows.</summary>
    private void FillCasters(ShadowSplits? splits)
    {
        CasterRows.Clear();
        if (splits is null || splits.Count == 0) return;
        // Close up also ship and figure receive shadows, so only the far splits are limited to the ground in view.
        for (var k = 0; k < splits.Count; k++)
        {
            if (splits.Ends[k] < FarSplit) continue;
            splits.LimitToReceivers(k);
            foreach (var t in _visible) splits.AddReceiver(k, t.BoxFrom(_camera), StandingHeight);
        }
        var n = Math.Min(MaxCasters, _casters.Count);
        for (var i = 0; i < n; i++)
        {
            var t = _casters[i];
            var box = t.BoxFrom(_camera);
            int low = -1, high = -1;
            for (var k = 0; k < splits.Count; k++)
            {
                if (!splits.Reaches(k, box)) continue;
                if (low < 0) low = k;
                high = k;
            }
            _casterGroup[i] = -1;
            if (low < 0) continue;
            var step = StepFor(t, splits.Texel(low) * SplitTolerance[low] * CastTol);
            var group = CasterRange.Of(low, high) * 4 + step;
            _casterGroup[i] = (short)group;
            CasterRows.Count[group]++;
        }
        CasterRows.Arrange();
        for (var i = 0; i < n; i++)
        {
            int group = _casterGroup[i];
            if (group < 0) continue;
            var t = _casters[i];
            var row = CasterRows.Next(group);
            var c = t.Center - _camera;
            row[0] = (float)c.X;
            row[1] = (float)c.Y;
            row[2] = (float)c.Z;
            row[3] = t.Layer;
            row[4] = (float)(t.Parent is { State: Tile.Phase.Loaded } ? t.Edge * _lod : Never);
            CasterRows.Box[group].Add(t.BoxFrom(_camera));
        }
    }
}
