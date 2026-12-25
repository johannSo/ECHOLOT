namespace Echolot.Core.World;

// Port of src/world/places.ts. The numbers live in Data/places.json.

/// <summary>A levelled or additive shape in the terrain. Lengths in m, angles in degrees.</summary>
public sealed record Pad
{
    public double Lat { get; init; }
    public double Lon { get; init; }
    public double R0 { get; init; }
    public double R1 { get; init; }
    public double? Raise { get; init; }
    public double? Rough { get; init; }
    /// <summary>Raises or lowers the ground by Raise instead of levelling it: a circle, or a rectangle with half edges Hx/Hz turned clockwise by Rot, falling off between R0 and R1.</summary>
    public bool Add { get; init; }
    public double? Hx { get; init; }
    public double? Hz { get; init; }
    public double? Rot { get; init; }
    /// <summary>Offset east and north.</summary>
    public double[]? Off { get; init; }
    /// <summary>Width of the edge on the "south" side (−Hz before turning) if steeper or flatter than R1.</summary>
    public double? Front { get; init; }
    /// <summary>Raggedness of the edge, 0…1.</summary>
    public double? Jag { get; init; }
    /// <summary>Shifts the brightness channel (−1…1) out to AlbR times the edge.</summary>
    public double? Alb { get; init; }
    public double? AlbR { get; init; }
    /// <summary>Edge displaced irregularly by this many metres.</summary>
    public double? Rag { get; init; }
    /// <summary>A net of closed ridges with this mesh width instead of a smooth step; Raise is the ridge height.</summary>
    public double? Cell { get; init; }
}

public sealed record Place
{
    public required string Id { get; init; }
    public required string Body { get; init; }
    public required LText Name { get; init; }
    public double Lat { get; init; }
    public double Lon { get; init; }
    /// <summary>Wanted height of the sun on arrival in degrees, null = any.</summary>
    public double? SunEl { get; init; }
    /// <summary>1 = sun in the east on arrival, −1 = in the west, 0 = any.</summary>
    public int SunSide { get; init; }
    public required Pad[] Pads { get; init; }
    public string? Mission { get; init; }
    public bool Hidden { get; init; }
}

public static class Places
{
    public static readonly IReadOnlyList<Place> All = WorldData.Read<Place[]>("places.json");
    private static readonly Dictionary<string, Place> ById = All.ToDictionary(p => p.Id);

    public static Place Get(string id) => ById[id];
    public static Place? Find(string id) => ById.GetValueOrDefault(id);
}
