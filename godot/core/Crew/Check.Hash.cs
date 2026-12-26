using System.Text.Json.Nodes;
using Echolot.Core.Game;
using Echolot.Core.Story;
using Echolot.Core.Story.Coop;
using Echolot.Core.Story.Missions;
using Echolot.Core.World;

namespace Echolot.Core.Crew;

public static partial class Check
{
    private static readonly Lazy<string> Hash = new(() => HashOf(ContentText()));

    /// <summary>Six hex digits over everything that has to be the same for all, the same value as in the browser version.</summary>
    public static string ContentHash => Hash.Value;

    /// <summary>
    /// Every content hash a published version ever had, the oldest first. Whoever changes the content adds the new one at the end (a test
    /// reminds them): only so can the game say who of two has to update.
    /// </summary>
    internal static readonly IReadOnlyList<string> Editions = ["fda046"];

    /// <summary>Who has the older game: I know the hash of an older version, but not that of a newer one.</summary>
    public static bool Older(VersionInfo other) =>
        other.Proto != CrewTables.Proto ? other.Proto < CrewTables.Proto : !other.Same && Editions.Contains(other.Hash);

    private static string HashOf(string text)
    {
        var a = 0x811c9dc5;
        foreach (var c in text) a = (a ^ c) * 0x01000193;
        a ^= a >> 15;
        return (a & 0xffffff).ToString("x6");
    }

    /// <summary>Stages, keys, lines, numbers, places and tables as the browser version writes them, order and all.</summary>
    internal static string ContentText()
    {
        var parts = new JsonArray(
            (double)CrewTables.Proto, (double)Wire.Cap,
            new JsonArray([.. MissionList.All.Select(m => new JsonArray(m.Id, List(m.Stages.Select(s => s.Id))))]),
            List(CrewStages.Names), List(Lines.Ids), List(Wire.Logs), List(Scans.All), List(Bodies.All.Select(b => b.Id)), PlaceList(), Machines(), Ice(), Storm());
        return JsJson.Write(parts);
    }

    private static JsonArray List(IEnumerable<string> texts) => [.. texts.Select(t => (JsonNode)t)];
    private static JsonArray List(IEnumerable<double> numbers) => [.. numbers.Select(x => (JsonNode)x)];

    /// <summary>From the file itself: a pad may have fields the game does not read.</summary>
    private static JsonArray PlaceList()
    {
        var list = new JsonArray();
        foreach (var place in WorldData.Read<JsonArray>("places.json"))
        {
            var row = new JsonArray();
            foreach (var name in new[] { "id", "body", "lat", "lon", "pads" }) row.Add(place![name]?.DeepClone());
            list.Add((JsonNode)row);
        }
        return list;
    }

    private static JsonObject Machines() => new()
    {
        ["drive"] = MachineRules.Drive, ["anchor"] = MachineRules.Anchor, ["hammer"] = MachineRules.Hammer, ["listen"] = MachineRules.Listen,
        ["mercy"] = MachineRules.Mercy, ["mercyAfter"] = (double)MachineRules.MercyAfter, ["miss"] = MachineRules.Miss, ["blows"] = List(MachineRules.Blows),
        ["stun"] = MachineRules.Stun, ["start"] = MachineRules.Start, ["grace"] = MachineRules.Grace, ["beam"] = MachineRules.Beam, ["reach"] = MachineRules.Reach,
        ["jam"] = MachineRules.Jam, ["fall"] = MachineRules.Fall, ["speed"] = MachineRules.Speed, ["accel"] = MachineRules.Accel, ["turn"] = MachineRules.Turn,
        ["near"] = MachineRules.Near, ["horn"] = MachineRules.Horn, ["hornListen"] = MachineRules.HornListen, ["ringV"] = MachineRules.RingSpeed,
        ["ringR"] = MachineRules.RingReach, ["ringH"] = MachineRules.RingHeight, ["lead"] = MachineRules.Lead, ["late"] = MachineRules.Late,
        ["knock"] = MachineRules.Knock, ["knockUp"] = MachineRules.KnockUp, ["o2"] = MachineRules.Oxygen, ["leash"] = MachineRules.Leash, ["ship"] = MachineRules.Ship,
        ["flat"] = MachineRules.Flat, ["slope"] = MachineRules.Slope, ["far"] = MachineRules.Far, ["fight"] = MachineRules.Fight,
        ["near0"] = MachineRules.WakeDistance, ["half"] = MachineRules.Half, ["rad"] = MachineRules.Radius,
    };

    private static JsonObject Ice() => new()
    {
        ["fill"] = IceRules.Fill, ["rush"] = IceRules.Rush, ["cap"] = IceRules.Cap, ["eta"] = IceRules.Eta, ["far"] = IceRules.Far, ["cone"] = IceRules.Cone,
        ["small"] = IceRules.Small, ["big"] = IceRules.Big, ["rs"] = IceRules.SmallRadius, ["rb"] = IceRules.BigRadius, ["cost"] = IceRules.Cost,
        ["out"] = IceRules.Out, ["back"] = IceRules.Back, ["speed"] = IceRules.Speed, ["aim"] = IceRules.Aim,
        ["plan"] = new JsonArray([.. IceRules.Plan.Select(p => new JsonArray(p.T, p.Big ? 1.0 : 0.0))]), ["waves"] = List(IceRules.Waves.Select(i => (double)i)),
    };

    private static JsonObject Storm() => new()
    {
        ["wait"] = StormRules.Wait, ["pass"] = StormRules.Pass, ["haste"] = StormRules.Haste, ["soon"] = StormRules.Soon, ["speed"] = StormRules.Speed,
        ["wind"] = StormRules.Wind, ["ring"] = StormRules.Ring, ["creak"] = StormRules.Creak, ["yield"] = StormRules.Yield, ["raise"] = StormRules.Raise,
        ["tip"] = StormRules.Tip, ["eye"] = StormRules.Eye, ["push"] = StormRules.Push,
    };
}
