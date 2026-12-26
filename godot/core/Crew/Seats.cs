using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>TODO: port of src/crew/seats.ts. Only an empty frame so far.</summary>
public sealed class Seats(GameCore g) : ISeats
{
    private readonly GameCore g = g;

    public string Name => "seats";
    public bool Free => false;
    public void Wish() { }
    public GameTask Rotate() => GameTask.Completed;
}
