using Echolot.Core.Game;

namespace Echolot.Core.Crew;

/// <summary>TODO: port of src/crew/body.ts: own figure and ship into packets, and those of others out of them.</summary>
public static class NetBody
{
    /// <summary>Writes the own figure or capsule into body; false = on board (null in the browser version).</summary>
    public static bool Read(GameCore g, CrewBody body, double dt = 0) => throw new NotImplementedException();
    public static Figure FigureOf(GameCore g, Member me, double t, bool joining) => throw new NotImplementedException();
    public static int Carried(string? kind) => throw new NotImplementedException();
    public static Sample<Figure> SampleOf(Figure f) => throw new NotImplementedException();
    /// <summary>Writes the state shown of somebody else into member; here = my reference body.</summary>
    public static Figure? Show(Track<Figure> track, double now, Member member, CrewBody body, string here) => throw new NotImplementedException();
    public static ShipPacket ShipOf(GameCore g, double t, int seat, int seq) => throw new NotImplementedException();
    public static Sample<ShipPacket> SampleOf(ShipPacket u) => throw new NotImplementedException();
    public static bool ShowShip(GameCore g, Track<ShipPacket> track, double now) => throw new NotImplementedException();
    public static void TakeShip(GameCore g, Track<ShipPacket> track, double now) => throw new NotImplementedException();
}
