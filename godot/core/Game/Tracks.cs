using Echolot.Core.Maths;

namespace Echolot.Core.Game;

/// <summary>Port of src/render/tracks.ts without its shader: marks of the wheels of all prospectors in one ring of rows.</summary>
/// <remarks>The picture draws Rows at <see cref="Anchor"/>: Count of them, while <see cref="Visible"/>.</remarks>
public sealed class Tracks(GameCore g)
{
    public const int Most = 360;
    /// <summary>Way between two marks of a wheel, and width of a mark, in m.</summary>
    public const double Step = 0.16, Width = 0.17;

    private int _next;
    private string _body = "";

    /// <summary>Rows: position relative to Anchor (3), direction (3), normal of the ground (3), way of the wheel, strength (2).</summary>
    public InstanceRing Rows { get; } = new(Most, 11);
    public int Count { get; private set; }
    public DVec3 Anchor { get; private set; }
    public bool Visible { get; private set; }

    /// <param name="p">True position; the height comes from the ground.</param>
    /// <param name="dir">Direction of driving.</param>
    /// <param name="way">Way of the wheel in m: the ribs go on from one mark to the next.</param>
    /// <param name="strength">0…1.</param>
    public void Add(in DVec3 p, in DVec3 dir, double way, double strength)
    {
        if (g.Ground is not { } ground) return;
        var body = g.World.Ref;
        if (_body != body.Id || Count == 0 || Anchor.DistanceToSq(p) > 9e4)
        {
            _body = body.Id;
            Anchor = p;
            Count = _next = 0;
        }
        var i = _next;
        _next = (i + 1) % Most;
        Count = Math.Min(Most, Count + 1);
        var place = p.WithLength(body.R + ground.HeightAt(p));
        var normal = ground.NormalAt(place, 0.25);
        var row = Rows.Write(i);
        Put(row, 0, place - Anchor);
        Put(row, 3, dir);
        Put(row, 6, normal);
        row[9] = (float)(way % 5.2);
        row[10] = (float)strength;
    }

    private static void Put(Span<float> row, int at, in DVec3 v) => (row[at], row[at + 1], row[at + 2]) = ((float)v.X, (float)v.Y, (float)v.Z);

    public void Late() => Visible = Count > 0 && _body == g.World.Ref.Id && g.SurfaceReady && g.World.Camera.DistanceTo(Anchor) < 900;
}
