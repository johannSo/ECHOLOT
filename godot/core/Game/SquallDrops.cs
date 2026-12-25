namespace Echolot.Core.Game;

/// <summary>
/// The drops of methane in the gust front on Titan (build() in src/render/squall.ts): they hang in a box around the camera
/// that wraps around, and the vertex shader moves them (<see cref="Squall.DropOffset"/>, <see cref="Squall.DropSpeed"/>).
/// </summary>
public static class SquallDrops
{
    public const int Count = 3200;

    /// <summary>aR: four random numbers per drop, place in the box and kind.</summary>
    public static float[] Numbers()
    {
        var numbers = new float[Count * 4];
        long q = 4711;
        for (var i = 0; i < numbers.Length; i++)
        {
            q = q * 48271 % 2147483647;
            numbers[i] = (float)(q / 2147483647.0);
        }
        return numbers;
    }
}
