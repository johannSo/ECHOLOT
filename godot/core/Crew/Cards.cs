using Echolot.Core.Game;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>TODO: port of the first half of src/crew/card.ts: the state of the story as a card, and back.</summary>
public static class Cards
{
    /// <summary>Johanna's letter: if Mika keeps it, the others learn nothing about it from the log either.</summary>
    public const string Letter = "pers_johanna_brief";
    public static CrewSave NewBook() => new();
    public static string NewId() => throw new NotImplementedException();
    public static Card Read(GameCore g, string id = "ohne0000", CrewSave? book = null) => throw new NotImplementedException();
    public static void Apply(GameCore g, Card card, CrewSave? book = null) => throw new NotImplementedException();
    public static void TakeBook(CrewSave mine, CrewSave other) => throw new NotImplementedException();
    /// <summary>Save game made of what host and pilot send right now: how somebody gets in who was not there from the beginning.</summary>
    public static SaveFile SaveOf(Card card, StagePacket stage, ShipPacket ship) => throw new NotImplementedException();
}
