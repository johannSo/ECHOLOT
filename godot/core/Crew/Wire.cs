namespace Echolot.Core.Crew;

/// <summary>TODO: port of src/crew/wire.ts, binary formats of the packets.</summary>
public static partial class Wire
{
    /// <summary>Largest object of a player in bytes of JSON (CAP).</summary>
    public const int Cap = 3900;
    public static string EncodeFigure(Figure f) => throw new NotImplementedException();
    public static Figure? DecodeFigure(string? text) => throw new NotImplementedException();
    public static string EncodeShip(ShipPacket u) => throw new NotImplementedException();
    public static ShipPacket? DecodeShip(string? text) => throw new NotImplementedException();
    public static string EncodeMachine(MachinePacket m) => throw new NotImplementedException();
    public static MachinePacket? DecodeMachine(string? text) => throw new NotImplementedException();
    public static string EncodeFight(StormPacket? storm, IcePacket? ice) => throw new NotImplementedException();
    public static (StormPacket? Storm, IcePacket? Ice)? DecodeFight(string? text) => throw new NotImplementedException();
    public static string EncodePieces(IReadOnlyList<IcePacketPiece> pieces) => throw new NotImplementedException();
    public static List<IcePacketPiece>? DecodePieces(string? text) => throw new NotImplementedException();
    public static string EncodeMore(IReadOnlyList<string> scanned, IReadOnlyList<string> log) => throw new NotImplementedException();
    public static MoreFound? DecodeMore(string? text) => throw new NotImplementedException();
    public static string EncodeCard(Card card) => throw new NotImplementedException();
    public static Card? DecodeCard(string? text) => throw new NotImplementedException();
}
