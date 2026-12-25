using System.Runtime.InteropServices;

namespace Echolot.Core.Creatures;

/// <summary>Points with any number of attributes, and triangles. Surfaces: end of each surface in <see cref="Indices"/>.</summary>
public sealed class MeshData(IReadOnlyDictionary<string, (int Size, float[] Values)> attributes, int[] indices, int[] surfaces)
{
    public IReadOnlyDictionary<string, (int Size, float[] Values)> Attributes => attributes;
    public int[] Indices => indices;
    public int[] Surfaces => surfaces;

    public float[] this[string attribute] => attributes[attribute].Values;
}

/// <summary>
/// Port of GeoBuilder in src/entities/creatures/flesh.ts: collects points and triangles. A point is given as all its numbers in
/// a row, in the order of the layout.
/// </summary>
public sealed class GeoBuilder
{
    /// <summary>Writes the numbers of the point at u, v (0…1), which is number i, j of the grid.</summary>
    public delegate void GridPoint(double u, double v, int i, int j, Span<double> point);

    private readonly (string Name, int Size)[] _layout;
    private readonly List<float>[] _values;
    private readonly List<int> _indices = [];
    private readonly List<int> _surfaces = [];
    private readonly int _stride;

    public int Count { get; private set; }

    public GeoBuilder(params (string Name, int Size)[] layout)
    {
        _layout = layout;
        _values = [.. layout.Select(_ => new List<float>())];
        _stride = layout.Sum(l => l.Size);
    }

    /// <summary>Returns the number of the point.</summary>
    public int Add(params ReadOnlySpan<double> point)
    {
        if (point.Length != _stride) throw new ArgumentException($"a point has {_stride} numbers, got {point.Length}");
        var at = 0;
        for (var a = 0; a < _layout.Length; a++)
        {
            for (var i = 0; i < _layout[a].Size; i++) _values[a].Add((float)point[at++]);
        }
        return Count++;
    }

    public void Triangle(int a, int b, int c)
    {
        _indices.Add(a);
        _indices.Add(b);
        _indices.Add(c);
    }

    /// <summary>What follows belongs to the next surface.</summary>
    public void EndSurface() => _surfaces.Add(_indices.Count);

    /// <summary>(nu + 1) x (nv + 1) points; the first and the last column stay separate, for seams of pictures.</summary>
    public void Grid(int nu, int nv, GridPoint make, bool flip = false)
    {
        var first = Count;
        Span<double> point = stackalloc double[_stride];
        for (var j = 0; j <= nv; j++)
        {
            for (var i = 0; i <= nu; i++)
            {
                make(i / (double)nu, j / (double)nv, i, j, point);
                Add(point);
            }
        }
        for (var j = 0; j < nv; j++)
        {
            for (var i = 0; i < nu; i++)
            {
                int a = first + j * (nu + 1) + i, b = a + 1, c = a + nu + 1, d = c + 1;
                if (flip)
                {
                    Triangle(a, c, b);
                    Triangle(b, c, d);
                }
                else
                {
                    Triangle(a, b, c);
                    Triangle(b, d, c);
                }
            }
        }
    }

    /// <summary>A strip of quads between pairs of points that follow each other.</summary>
    public void Strip(int first, int segments)
    {
        for (var j = 0; j < segments; j++)
        {
            var q = first + j * 2;
            Triangle(q, q + 1, q + 2);
            Triangle(q + 1, q + 3, q + 2);
        }
    }

    public MeshData Build()
    {
        if (_surfaces.Count == 0 || _surfaces[^1] < _indices.Count) EndSurface();
        var attributes = new Dictionary<string, (int, float[])>();
        for (var a = 0; a < _layout.Length; a++) attributes[_layout[a].Name] = (_layout[a].Size, CollectionsMarshal.AsSpan(_values[a]).ToArray());
        return new MeshData(attributes, [.. _indices], [.. _surfaces]);
    }
}
