using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Audio;

/// <summary>The prospector the player is dealing with, as far as one hears it.</summary>
/// <param name="Drives">Awake, switched on and on its way.</param>
/// <param name="V">Speed in m/s, null = it just drives.</param>
/// <param name="Turn">rad/s</param>
public readonly record struct HeardMachine(DVec3 Pos, bool Drives, double? V, double Turn);

/// <summary>
/// What the sound direction reads of the other systems. It looks them up by the names of the browser version and does without those
/// that do not exist (yet), so a system is heard as soon as it is there. Tests put scripted values in its place.
/// </summary>
public class GameEar(GameCore g)
{
    private Eva? _eva;
    private IDive? _dive;
    private Cruise? _cruise;
    private Flight? _flight;
    private StorySystem? _story;
    private Receiver? _receiver;
    private IPlumes? _plumes;
    private Jolts? _jolts;
    private Machines? _machines;
    private IceFight? _ice;
    private Storm? _storm;
    private Scan? _scan;

    private Eva? Eva => _eva ??= g.Get<Eva>("eva");
    private IDive? Dive => _dive ??= g.Get<IDive>("dive");
    private Cruise? Cruise => _cruise ??= g.Get<Cruise>("cruise");
    private Flight? Flight => _flight ??= g.Get<Flight>("flight");
    private StorySystem? Story => _story ??= g.Get<StorySystem>("story");
    private Receiver? Receiver => _receiver ??= g.Get<Receiver>("receiver");
    private IPlumes? Plumes => _plumes ??= g.Get<IPlumes>("plumes");
    private Jolts? Jolts => _jolts ??= g.Get<Jolts>("jolts");
    private Machines? Machines => _machines ??= g.Get<Machines>("machines");
    private IceFight? Ice => _ice ??= g.Get<IceFight>("ice");
    private Storm? Storm => _storm ??= g.Get<Storm>("storm");
    private Scan? Scan => _scan ??= g.Get<Scan>("scan");

    // ---------- Suit ----------

    /// <summary>The player is on foot.</summary>
    public virtual bool Outside => Eva?.Active == true;
    /// <summary>0…1</summary>
    public virtual double O2 => Eva?.O2 ?? 1;
    /// <summary>0…1</summary>
    public virtual double Exertion => Eva?.Exertion ?? 0;
    /// <summary>Thrust of the suit in m/s².</summary>
    public virtual double Jet => Eva?.Jet.Length ?? 0;
    /// <summary>Height of the soles above the ground in m.</summary>
    public virtual double FootHeight => Eva?.FootH ?? 0;

    /// <summary>The ground of this place: below the boots, or around the metal one stands on.</summary>
    public virtual Surface Floor => Eva is not { } eva ? Surface.Regolith : eva.FloorSurface == Surface.Metal ? eva.Surface : eva.FloorSurface;

    // ---------- Ship ----------

    /// <summary>The ship is seen from outside.</summary>
    public virtual bool Chase => Flight?.Cam == "chase";
    public virtual bool Cruising => Cruise?.Active == true;
    /// <summary>0…1</summary>
    public virtual double CruiseProgress => Cruise?.Progress ?? 0;
    public virtual string? CruiseTarget => Cruise?.Target?.Body;

    // ---------- Dive ----------

    public virtual bool Diving => Dive?.Active == true;
    /// <summary>The capsule is free, neither in the shaft of its way down nor in that of its way up.</summary>
    public virtual bool InWater => Dive is Dive dive ? dive.Phase == DivePhase.Water : Diving;
    /// <summary>m/s</summary>
    public virtual double DiveSpeed => Dive?.Vel.Length ?? 0;
    /// <summary>0…1, null = not known.</summary>
    public virtual double? DiveThrust => Dive is Dive dive ? dive.Thrust : null;
    public virtual DVec3 DivePos => Dive?.Pos ?? DVec3.Zero;
    public virtual DVec3? DiveAnchor(string name) => Dive?.Anchor(name);

    // ---------- Story and radio ----------

    public virtual string? Mission => Story?.Mission?.Id;
    public virtual bool StoryDone => Story?.Done == true;
    /// <summary>A scene is running that nobody shall talk into.</summary>
    public virtual bool Cine => Story?.Cine == true;
    /// <summary>The sequence after a crash is running.</summary>
    public virtual bool Recovering => Story?.Recovering == true;
    /// <summary>This line is what the radio is saying now.</summary>
    public virtual bool Says(string line) => Story?.Radio.Current?.Id == line;

    /// <summary>Falk is talking on the radio.</summary>
    public virtual bool FalkSpeaks => Story?.Radio.Current?.Who == "falk";

    // ---------- Listener ----------

    public virtual bool ListenerOn => Receiver?.On == true;
    /// <summary>It plays a carrier tone instead of heartbeats.</summary>
    public virtual bool Tone => Receiver?.Tone == true;
    /// <summary>0…1</summary>
    public virtual double Level => Receiver?.Level ?? 0;
    public virtual int Voices => Receiver?.Voices ?? 1;

    // ---------- World ----------

    /// <summary>Density of a plume at the camera, 0…1.</summary>
    public virtual double Plume => Plumes?.Here ?? 0;
    /// <summary>Clicks per s of the Geiger counter.</summary>
    public virtual double Geiger => Jolts?.Geiger ?? 0;

    /// <summary>True position of a named point, or null while its place is not there. The clouds of Jupiter count as a place.</summary>
    public virtual DVec3? Place(string site, string anchor) =>
        g.Get<ISites>("sites")?.Site(site)?.Anchor(anchor) ?? (site == "jupiter_wolken" ? g.Get<IClouds>("clouds")?.Scene(site)?.Anchor(anchor) : null);

    // ---------- Fights ----------

    /// <summary>How close the fight is, 0…1: prospector, ice or storm.</summary>
    public virtual double Heat => Math.Max(Math.Max(Machines?.Heat ?? 0, Ice?.Heat ?? 0), Storm?.Heat ?? 0);

    public virtual HeardMachine? Machine => Machines?.Active is { } m
        ? new HeardMachine(m.Pos, !m.Off && m.Awake && m.Phase == MachinePhase.Drive, m.V, m.Turn)
        : null;

    /// <summary>The ice has begun, also in its breaks.</summary>
    public virtual bool IceAround => Ice is { State: not "aus" };

    /// <summary>"aus", "zieht auf", "da" or "vorbei"; null = no storm in this game.</summary>
    public virtual string? StormPhase => Storm?.Phase;
    public virtual double StormHeat => Storm?.Heat ?? 0;
    /// <summary>0…1</summary>
    public virtual double Gust => Storm?.Gust ?? 0;
    /// <summary>True position of the foot of the mast; zero before the storm.</summary>
    public virtual DVec3 Mast => Storm?.Mast ?? DVec3.Zero;
    public virtual bool MastFallen => Storm?.Fallen == true;
    /// <summary>True positions; empty before the storm.</summary>
    public virtual IReadOnlyList<DVec3> Anchors => Storm?.Anchors ?? [];
    /// <summary>An anchor is missing or loose.</summary>
    public virtual bool AnchorMissing
    {
        get
        {
            if (Storm is not { } storm) return false;
            if (storm.Loose is not null) return true;
            for (var i = 0; i < storm.Fixed.Count; i++) if (!storm.Fixed[i]) return true;
            return false;
        }
    }

    // ---------- Beam ----------

    /// <summary>The beam is on something that answers to it, and nothing blocks it.</summary>
    public virtual bool Beaming => Scan is { Active: true, Jammed: false, Current.Beam: not null };
    /// <summary>0…1</summary>
    public virtual double BeamProgress => Scan?.Progress ?? 0;
}
