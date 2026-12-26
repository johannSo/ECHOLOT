using System.Text.Json;
using Echolot.Core.Audio;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Tests.Audio;

/// <summary>What the sound direction reads, set from the entries ["s", {…}] of goldens/sound-….json.gz.</summary>
internal sealed class ScriptedEar(GameCore g) : GameEar(g)
{
    private readonly GameCore g = g;
    private readonly Dictionary<string, JsonElement> _now = [];
    private readonly List<DVec3> _anchors = [];
    private HeardMachine? _machine;

    private double D(string key) => _now.TryGetValue(key, out var v) ? v.GetDouble() : 0;
    private bool B(string key) => _now.TryGetValue(key, out var v) && v.GetBoolean();
    private string? S(string key) => _now.TryGetValue(key, out var v) ? v.GetString() : null;
    private DVec3? V(string key) => _now.TryGetValue(key, out var v) && v.ValueKind == JsonValueKind.Array ? v.V() : null;

    public void Set(string key, JsonElement value)
    {
        var s = g.Ship;
        switch (key)
        {
            // Without an event: that is an entry of its own.
            case "mode": typeof(GameCore).GetProperty(nameof(GameCore.Mode))!.SetValue(g, value.GetString()); break;
            case "paused": g.Paused = value.GetBoolean(); break;
            case "body": g.World.SetRef(value.GetString()!); break;
            case "ship.pressure": s.Pressure = value.GetDouble(); break;
            case "ship.speed": s.Speed = value.GetDouble(); break;
            case "ship.hullHeat": s.HullHeat = value.GetDouble(); break;
            case "ship.gLoad": s.GLoad = value.GetDouble(); break;
            case "ship.thrMain": s.ThrMain = value.GetDouble(); break;
            case "ship.thrLift": s.ThrLift = value.GetDouble(); break;
            case "ship.rcs": s.Rcs = value.V(); break;
            case "ship.rcsRot": s.RcsRot = value.V(); break;
            case "ship.landed": s.Landed = value.GetBoolean(); break;
            case "ship.radarAlt": s.RadarAlt = value.GetDouble(); break;
            case "ship.alt": s.Alt = value.GetDouble(); break;
            case "ship.warnings":
                s.Warnings.Clear();
                foreach (var w in value.EnumerateArray()) s.Warnings.Add(w.GetString()!);
                break;
            case "view.pos": g.View.Pos = value.V(); break;
            case "view.quat": g.View.Quat = value.Q(); break;
            case "anchors":
                _anchors.Clear();
                foreach (var a in value.EnumerateArray()) _anchors.Add(a.V());
                break;
            case "machine":
                _machine = value.ValueKind == JsonValueKind.Null ? null : new HeardMachine(value.V("pos"), value.GetProperty("drives").GetBoolean(), value.D("v"), value.D("turn"));
                break;
            default: _now[key] = value; break;
        }
    }

    public override bool Outside => B("outside");
    public override double O2 => D("o2");
    public override double Exertion => D("exertion");
    public override double Jet => D("jet");
    public override double FootHeight => D("footHeight");
    /// <summary>Not on the tapes of the sound direction, only on those of the crew (goldens/crewsound.json.gz).</summary>
    public override Surface Floor => Enum.Parse<Surface>((S("floorSurface") == "metal" ? S("surface") : S("floorSurface")) ?? "regolith", true);
    public override bool FalkSpeaks => S("who") == "falk";
    public override bool Chase => B("chase");
    public override bool Cruising => B("cruising");
    public override double CruiseProgress => D("cruiseProgress");
    public override string? CruiseTarget => S("cruiseTarget");
    public override bool Diving => B("diving");
    public override bool InWater => B("inWater");
    public override double DiveSpeed => D("diveSpeed");
    public override double? DiveThrust => D("diveThrust");
    public override DVec3 DivePos => V("divePos") ?? DVec3.Zero;
    public override DVec3? DiveAnchor(string name) => V("dive." + name);
    public override string? Mission => S("mission");
    public override bool StoryDone => B("storyDone");
    public override bool Cine => B("cine");
    public override bool Recovering => B("recovering");
    public override bool Says(string line) => S("line") == line;
    public override bool ListenerOn => B("listenerOn");
    public override bool Tone => B("tone");
    public override double Level => D("level");
    public override int Voices => (int)D("voices");
    public override double Plume => D("plume");
    public override double Geiger => D("geiger");
    public override DVec3? Place(string site, string anchor) => V($"place.{site}.{anchor}");
    public override double Heat => D("heat");
    public override HeardMachine? Machine => _machine;
    public override bool IceAround => B("iceAround");
    public override string? StormPhase => S("stormPhase");
    public override double StormHeat => D("stormHeat");
    public override double Gust => D("gust");
    public override DVec3 Mast => V("mast") ?? DVec3.Zero;
    public override bool MastFallen => B("mastFallen");
    public override IReadOnlyList<DVec3> Anchors => _anchors;
    public override bool AnchorMissing => B("anchorMissing");
    public override bool Beaming => B("beaming");
    public override double BeamProgress => D("beamProgress");
}
