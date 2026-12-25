using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.World.Lake;

/// <summary>
/// Port of Ceiling.update in src/entities/dive/ceiling.ts: which tiles of ice hang around the camera, four fine ones and 25
/// coarse ones. A frame shapes at most one fine and three coarse tiles.
/// </summary>
public sealed class IceTiles
{
    private const int Reach = 2;
    private const double Side = IceUnderside.Side, Half = Side / 2, FineWithin = 29.5;
    private const int Nowhere = 1_000_000_000;

    public sealed class Slot
    {
        /// <summary>Number among all slots: the fine ones first.</summary>
        public int Index { get; init; }
        public bool Fine { get; init; }
        /// <summary>Column and row of the tile, and its kind (0 = a, 1 = b, −1 = none yet).</summary>
        public int I { get; internal set; } = Nowhere;
        public int J { get; internal set; } = Nowhere;
        public int Kind { get; internal set; } = -1;
        public bool Visible { get; internal set; }
        internal bool Used;
        /// <summary>Middle of the tile, local.</summary>
        public DVec3 Middle => new(I * Side, 0, J * Side);
        /// <summary>The shaft comes out here.</summary>
        public bool Hole => I == 0 && J == 0;
    }

    public Slot[] Full { get; } = [.. Enumerable.Range(0, 4).Select(i => new Slot { Index = i, Fine = true })];
    public Slot[] Coarse { get; } = [.. Enumerable.Range(4, (2 * Reach + 1) * (2 * Reach + 1)).Select(i => new Slot { Index = i })];
    public int Count => Full.Length + Coarse.Length;

    /// <summary>This slot shows another tile now.</summary>
    public event Action<Slot>? Shaped;

    private static double Away(in DVec3 camera, int i, int j) =>
        MathX.Hypot(Math.Max(0, Math.Abs(camera.X - i * Side) - Half), Math.Max(0, Math.Abs(camera.Z - j * Side) - Half));

    private static Slot? At(Slot[] slots, int i, int j)
    {
        foreach (var s in slots) if (s.I == i && s.J == j) return s;
        return null;
    }

    /// <param name="camera">Local.</param>
    /// <param name="sync">All at once, however long it takes.</param>
    public void Update(in DVec3 camera, bool sync = false)
    {
        int ci = (int)MathX.Round(camera.X / Side), cj = (int)MathX.Round(camera.Z / Side);
        int fine = sync ? 99 : 1, coarse = sync ? 99 : 3;
        foreach (var s in Full) s.Used = false;
        foreach (var s in Coarse) s.Used = false;
        for (var j = cj - Reach; j <= cj + Reach; j++)
        {
            for (var i = ci - Reach; i <= ci + Reach; i++)
            {
                var full = At(Full, i, j);
                if (Away(camera, i, j) < FineWithin)
                {
                    if (full is null && fine > 0)
                    {
                        full = FreeFine(camera);
                        if (full is not null)
                        {
                            Shape(full, i, j);
                            fine--;
                        }
                    }
                    if (full is not null) full.Used = true;
                }
                var low = At(Coarse, i, j);
                if (low is null && coarse > 0)
                {
                    low = FreeCoarse(ci, cj);
                    if (low is not null)
                    {
                        Shape(low, i, j);
                        coarse--;
                    }
                }
                if (low is null) continue;
                low.Used = true;
                low.Visible = full is not { Used: true };
            }
        }
        foreach (var s in Full) s.Visible = s.Used;
        foreach (var s in Coarse) if (!s.Used) s.Visible = false;
    }

    private Slot? FreeFine(in DVec3 camera)
    {
        foreach (var s in Full) if (!s.Used && Away(camera, s.I, s.J) >= FineWithin) return s;
        return null;
    }

    private Slot? FreeCoarse(int ci, int cj)
    {
        foreach (var s in Coarse) if (!s.Used && (Math.Abs(s.I - ci) > Reach || Math.Abs(s.J - cj) > Reach)) return s;
        return null;
    }

    private void Shape(Slot s, int i, int j)
    {
        (s.I, s.J, s.Kind) = (i, j, IceUnderside.Which(i, j));
        Shaped?.Invoke(s);
    }
}
