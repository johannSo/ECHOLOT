using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story;

/// <summary>Port of src/story/schuerfer.ts: the prospectors of the story and of free exploration. Their id is the world they stand on.</summary>
public static class Schuerfer
{
    private static readonly Dictionary<string, MachineOrder> Known = new()
    {
        // Can no longer drive and stands on the way back; the long Near gives LOT time for its sentence.
        ["moon"] = new("moon", "moon", 2, Fixed: true, Near: 34),
        ["mars"] = new("mars", "mars", 3),
        // Free exploration.
        ["callisto"] = new("callisto", "callisto", 3, Near: 25),
        ["ganymede"] = new("ganymede", "ganymede", 3, Near: 25),
    };

    /// <summary>
    /// Orders a machine. One that is saved stands again where it stood. asleep: does not wake by itself. need: another number of hits (crew).
    /// </summary>
    public static IMachine? Order(GameCore g, string id, Func<DVec3?>? at = null, Func<bool>? wait = null, bool asleep = false, int? need = null)
    {
        var known = Known[id];
        var order = known with { At = at, Wait = wait, Need = need ?? known.Need };
        return g.Get<IMachines>("machines")?.Spawn(asleep ? order with { Near = null } : order);
    }

    /// <summary>After loading: everything the save game knows stands in the terrain again, shut down ones as wrecks.</summary>
    public static void Restore(GameCore g, IEnumerable<string> saved)
    {
        foreach (var id in saved) if (Known.ContainsKey(id)) Order(g, id);
    }

    /// <summary>Sentence for the line of keys. If the horn is open but out of reach of the beam: closer first.</summary>
    public static string Hint(GameCore g, IMachine m)
    {
        if (g.Crew is { } crew) return crew.Brawl.Hint(m);
        return m.Open && !m.Rolling && g.Get<IEva>("eva") is { } eva && m.Horn.DistanceTo(eva.Eye) > 8
            ? Loc.L("Bis auf 8 m heran, der Trichter ist offen", "Get within 8 m, the horn is open")
            : m.Hint;
    }
}
