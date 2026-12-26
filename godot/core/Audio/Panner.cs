namespace Echolot.Core.Audio;

/// <summary>StereoPannerNode: -1 left … 1 right with equal power. A mono sound is placed, a stereo sound is folded to one side.</summary>
public static class Panner
{
    /// <summary>Adds the sound to a bus. right is empty for a mono sound.</summary>
    public static void Add(Bus to, ReadOnlySpan<float> left, ReadOnlySpan<float> right, Param pan, long frame, Span<float> scratch)
    {
        to.Silent = false;
        if (pan.Fill(frame, scratch) is { } still)
        {
            var (l, r) = Gains(still, right.IsEmpty);
            for (var i = 0; i < left.Length; i++) Place(to, i, left[i], right.IsEmpty ? 0 : right[i], right.IsEmpty, still, l, r);
            return;
        }
        for (var i = 0; i < left.Length; i++)
        {
            var (l, r) = Gains(scratch[i], right.IsEmpty);
            Place(to, i, left[i], right.IsEmpty ? 0 : right[i], right.IsEmpty, scratch[i], l, r);
        }
    }

    private static (float Left, float Right) Gains(double pan, bool mono)
    {
        pan = Math.Clamp(pan, -1, 1);
        var x = mono ? (pan + 1) / 2 : pan <= 0 ? pan + 1 : pan;
        var (sin, cos) = Math.SinCos(x * Math.PI / 2);
        return ((float)cos, (float)sin);
    }

    private static void Place(Bus to, int i, float left, float right, bool mono, double pan, float l, float r)
    {
        if (mono)
        {
            to.Left[i] += left * l;
            to.Right[i] += left * r;
        }
        else if (pan <= 0)
        {
            to.Left[i] += left + right * l;
            to.Right[i] += right * r;
        }
        else
        {
            to.Left[i] += left * l;
            to.Right[i] += right + left * r;
        }
    }
}
