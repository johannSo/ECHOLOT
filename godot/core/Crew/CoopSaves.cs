using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>TODO: port of the second half of src/crew/card.ts: saved journeys with crews, apart from the own one (echolot.coop.v1).</summary>
public sealed class CoopSaves(IStorage storage)
{
    public const string NewestKey = "echolot.coop.v1", OthersKey = "echolot.coop.v1.alt";
    /// <summary>Can anything be saved here?</summary>
    public bool CanStore => throw new NotImplementedException();
    public IReadOnlyList<CoopFile> All() => throw new NotImplementedException();
    /// <summary>This journey, otherwise the newest.</summary>
    public CoopFile? Load(string? id = null) => throw new NotImplementedException();
    /// <summary>False = only in memory.</summary>
    public bool Store(CoopFile file) => throw new NotImplementedException();
    /// <summary>Copy of the solo journey, the original stays.</summary>
    public SaveFile? SoloCopy() => throw new NotImplementedException();
    private readonly IStorage _storage = storage;
}
