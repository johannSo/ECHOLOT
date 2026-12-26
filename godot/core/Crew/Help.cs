using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>TODO: port of src/crew/help.ts. Only an empty frame so far.</summary>
public sealed class Help(GameCore g) : IHelp
{
    private readonly GameCore g = g;

    public string Name => "help";
    public bool Down => false;
    public bool Fall() => false;
    public bool Fallen(int slot) => false;
    public bool Join() => false;
}
