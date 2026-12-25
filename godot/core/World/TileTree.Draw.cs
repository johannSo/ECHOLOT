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
    /// <summary>
    /// Allowed deviation in texels per split. Three times that of the browser version, twice in the last one: Godot draws
    /// all splits in every frame, and in the reference views this changes less than one pixel in a thousand.
    /// </summary>
    private static readonly double[] SplitTolerance = [1.5, 3, 2.4, 1.6];
    /// <summary>Groups of casters per mesh width, and tiles in one at most.</summary>
    public const int CasterGroups = 32, CastersPerGroup = 256;

    private readonly byte[] _visibleStep = new byte[MaxDrawn];
    private readonly short[] _casterGroup = new short[MaxCasters];
    private readonly int[] _casterKeys = new int[MaxCasters], _casterOrder = new int[MaxCasters];

    /// <summary>
    /// Picture, one group per mesh width. Texels: centre relative to the camera and layer · ground coordinates wrapped at
    /// 1024 m, edge, distance scale of the normals · ground coordinates wrapped at 2^21 m, mesh width, distance scale of the
    /// mesh · quadrant within the parent, layer of the parent, face.
    /// </summary>
    public DrawRows Rows { get; } = new(4, MaxDrawn, 4);

    /// <summary>Casters: <see cref="CasterGroups"/> groups per mesh width. Texels: centre and layer · distance scale of the mesh.</summary>
    public DrawRows CasterRows { get; } = new(2, MaxCasters, 4 * CasterGroups);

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

    /// <summary>
    /// Casters, also behind the camera: only tiles whose shadow reaches a split, as coarse as the finest of these splits
    /// allows. Tiles that are needed in the same splits, of the same size and in the same quarter around the camera form a
    /// group: its box is then tight enough for the engine to leave the group out of the other splits.
    /// </summary>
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
        var (side, north) = MathX.EastNorth(_up);
        var n = 0;
        for (var i = 0; i < _casters.Count && n < MaxCasters; i++)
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
            if (low < 0) continue;
            var step = StepFor(t, splits.Texel(low) * SplitTolerance[low] * CastTol);
            var quarter = (box.Center.Dot(side) > 0 ? 1 : 0) + (box.Center.Dot(north) > 0 ? 2 : 0);
            _casterKeys[n] = ((step * CasterRange.Count + CasterRange.Of(low, high)) * (MaxLevel + 1) + t.Level) * 4 + quarter;
            _casterOrder[n++] = i;
        }
        Array.Sort(_casterKeys, _casterOrder, 0, n);
        // First the sizes of the groups, then the rows.
        for (int i = 0, group = -1; i < n; i++)
        {
            var step = _casterKeys[i] / ((MaxLevel + 1) * 4 * CasterRange.Count);
            var first = step * CasterGroups;
            if (group < first) group = first;
            else if ((_casterKeys[i] != _casterKeys[i - 1] || CasterRows.Count[group] == CastersPerGroup) && group < first + CasterGroups - 1) group++;
            if (CasterRows.Count[group] == CastersPerGroup) group = -1;
            _casterGroup[i] = (short)group;
            if (group >= 0) CasterRows.Count[group]++;
        }
        CasterRows.Arrange();
        for (var i = 0; i < n; i++)
        {
            int group = _casterGroup[i];
            if (group < 0) continue;
            var t = _casters[_casterOrder[i]];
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
