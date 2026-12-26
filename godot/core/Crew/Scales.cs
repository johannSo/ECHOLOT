namespace Echolot.Core.Crew;

/// <summary>Port of src/crew/scale.ts: numbers by head count, 1 to 4 active players (CREW.md 3.3).</summary>
public static class Scales
{
    private static readonly double[] Beams = [1, 1.6, 2.1, 2.5];
    private static readonly Scale[] ByCount =
    [
        new(2, 3, 3, 11, 40, 0, Beams), new(3, 4, 4, 14, 34, 2, Beams), new(3, 5, 5, 18, 28, 3, Beams), new(4, 5, 5, 22, 28, 3, Beams),
    ];

    public static Scale Of(double count) => ByCount[(int)Math.Clamp(Math.Floor(count + 0.5) - 1, 0, 3)];
}
