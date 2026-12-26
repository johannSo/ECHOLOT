namespace Echolot.Core.Ui;

/// <summary>Label of a marker: the point (x, y downwards), size of the text, distance from the point to its lower edge. Up = so much higher, so that nothing overlaps.</summary>
public sealed class Tag
{
    public double X, Y, W, H, Gap, Up;
}

/// <summary>A part of the picture in px, y downwards.</summary>
public readonly record struct Area(double Left, double Right, double Top, double Bottom)
{
    public bool Meets(in Area o) => Left < o.Right && Right > o.Left && Top < o.Bottom && Bottom > o.Top;
}

/// <summary>Port of src/ui/stack.ts. From bottom to top every label moves up until it hides neither another one nor a foreign point.</summary>
public sealed class TagStack
{
    private struct Box
    {
        public double Left, Right, Top, Bottom;
    }

    private Box[] _boxes = new Box[64];

    /// <param name="tags">Sorted in place, lowest first.</param>
    /// <param name="dot">Radius of the points.</param>
    /// <param name="top">Upper edge of the picture.</param>
    /// <param name="max">A label that would have to move further stays where it is.</param>
    /// <param name="taken">What must not be covered either: left, right, upper and lower edge.</param>
    public void Arrange(List<Tag> tags, double dot, double top, double max, List<Area>? taken = null)
    {
        Sort(tags);
        var room = tags.Count * 2 + (taken?.Count ?? 0);
        if (_boxes.Length < room) _boxes = new Box[room * 2];
        var count = 0;
        foreach (var t in tags) _boxes[count++] = new Box { Left = t.X - dot, Right = t.X + dot, Top = t.Y - dot, Bottom = t.Y + dot };
        if (taken is not null) foreach (var a in taken) _boxes[count++] = new Box { Left = a.Left, Right = a.Right, Top = a.Top, Bottom = a.Bottom };
        var pad = dot * 0.6;
        for (var k = 0; k < tags.Count; k++)
        {
            var t = tags[k];
            double up = 0;
            for (var turn = 0; turn < 12; turn++)
            {
                double low = t.Y - t.Gap - up, high = low - t.H, push = 0;
                for (var i = 0; i < count; i++)
                {
                    ref readonly var b = ref _boxes[i];
                    if (i != k && b.Left < t.X + t.W / 2 && b.Right > t.X - t.W / 2 && b.Top < low + pad && b.Bottom > high - pad) push = Math.Max(push, low + pad - b.Top);
                }
                if (push == 0) break;
                up += push + 0.5;
            }
            t.Up = up > max || t.Y - t.Gap - up - t.H < top ? 0 : up;
            var bottom = t.Y - t.Gap - t.Up;
            _boxes[count++] = new Box { Left = t.X - t.W / 2, Right = t.X + t.W / 2, Top = bottom - t.H, Bottom = bottom };
        }
    }

    /// <summary>Insertion sort: keeps equal ones in order, as in the browser, and allocates nothing.</summary>
    private static void Sort(List<Tag> tags)
    {
        for (var i = 1; i < tags.Count; i++)
        {
            var t = tags[i];
            var k = i;
            while (k > 0 && (tags[k - 1].Y < t.Y || (tags[k - 1].Y == t.Y && tags[k - 1].X > t.X)))
            {
                tags[k] = tags[k - 1];
                k--;
            }
            tags[k] = t;
        }
    }
}
