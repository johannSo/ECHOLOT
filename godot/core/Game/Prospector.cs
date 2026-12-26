using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Game;

/// <summary>What a prospector is doing ("schlaf", "fahrt", "anker", "schlag", "horcht", "aus" in the browser version).</summary>
public enum MachinePhase { Sleep, Drive, Anchor, Hammer, Listen, Off }

/// <summary>
/// Port of the class Prospector in src/game/machines.ts: one machine, the state of the rules and everything the picture reads
/// from it (src/entities/schuerfer.ts).
/// </summary>
/// <remarks>
/// The picture needs, per frame: Pos, Quat, Nrm, Way, V, Turn, HornYaw, Phase, T, ListenTime, Fill, Lit, Hits, Need, Off,
/// Dead, Battery, Mute, Held, Plus, Placed; for the ring of dust Ring (seconds, −1 = none; radius = Ring · RingSpeed) and RingAt.
/// Blows and rings are also announced by the event "machine" (blow with N, ring), the overload by "scan:jam".
/// </remarks>
public sealed class Prospector(MachineOrder order) : IMachine
{
    private double _offTime;
    private bool _battery = true;

    /// <summary>What the story has ordered.</summary>
    public MachineOrder Order { get; internal set; } = order;
    public string Id => Order.Id;

    // ---------- Place ----------

    public DVec3 Pos { get; internal set; }
    /// <summary>Its place: the middle of the area it drives in.</summary>
    public DVec3 Home;
    public DVec3 Up = DVec3.UnitY;
    /// <summary>Slope below it, smoothed.</summary>
    public DVec3 Nrm { get; internal set; } = DVec3.UnitY;
    public DVec3 Fwd { get; internal set; } = new(0, 0, -1);
    public DQuat Quat { get; private set; } = DQuat.Identity;
    public DVec3 Horn { get; private set; }
    public bool Placed { get; internal set; }

    // ---------- State ----------

    public int Hits { get; internal set; }
    /// <summary>How often it has hit the player.</summary>
    public int Struck { get; internal set; }
    public bool Off { get; internal set; }
    public bool Awake { get; internal set; }
    public MachinePhase Phase { get; internal set; }
    /// <summary>Seconds in this phase.</summary>
    public double T { get; internal set; }
    /// <summary>Progress of the beam, 0…1.</summary>
    public double Fill { get; internal set; }
    /// <summary>The beam is on it right now.</summary>
    public bool Lit { get; internal set; }
    public bool Open { get; internal set; }
    /// <summary>Awake, but LOT is still talking.</summary>
    public bool Mute { get; internal set; }
    /// <summary>Seconds since it was switched off, −1 = it is not.</summary>
    public double Dead
    {
        get => Off ? _offTime : -1;
        internal set => _offTime = value;
    }

    /// <summary>The battery is still in (the story may take it out).</summary>
    public bool Battery
    {
        get => _battery;
        set
        {
            if (_battery == value) return;
            _battery = value;
            Changed();
        }
    }

    /// <summary>Called when the story has changed the battery.</summary>
    internal Action Changed = () => { };
    internal void LoadBattery(bool on) => _battery = on;

    // ---------- Driving ----------

    /// <summary>Speed and turning rate.</summary>
    public double V { get; internal set; }
    public double Turn { get; internal set; }
    /// <summary>Way of the left and the right wheels in m.</summary>
    public double WayLeft { get; internal set; }
    public double WayRight { get; internal set; }
    /// <summary>Angle of the horn, clockwise from ahead.</summary>
    public double HornYaw { get; internal set; }
    /// <summary>Stands before an obstacle.</summary>
    public bool Held { get; internal set; }

    // ---------- Ring of dust ----------

    /// <summary>Blows of this hammering so far.</summary>
    public int Blow { get; internal set; }
    /// <summary>Seconds since the ring was set off, −1 = none.</summary>
    public double Ring { get; internal set; } = -1;
    public DVec3 RingAt { get; internal set; }
    /// <summary>The ring has passed the player, or reached nobody.</summary>
    internal bool Passed = true;
    /// <summary>The last ring reached nobody.</summary>
    internal bool Missed;
    public bool Rolling => Ring >= 0 && !Passed;

    // ---------- Only for the rules ----------

    /// <summary>Hint to jump for this ring: 0 none, 1 get ready, 2 now.</summary>
    internal int Cue;
    /// <summary>Seconds until the jump when the hint appeared, and now.</summary>
    internal double Span = 1, Ready;
    /// <summary>Seconds of beam while it hammered.</summary>
    internal double Over;
    /// <summary>Frames for which the beam still counts.</summary>
    internal int Beamed;
    /// <summary>Seconds until the course is planned again.</summary>
    internal double Plan;
    /// <summary>Side on which it passes obstacles.</summary>
    internal double Side = 1;
    /// <summary>Direction it wants to drive in, and whether it wants to.</summary>
    internal DVec3 Want;
    internal bool Go;
    /// <summary>Where the ground ahead was checked last.</summary>
    internal DVec3 Probe = new(1e99, 0, 0);
    internal RockCircle? Rock;

    // ---------- Only with a crew (Brawl) ----------

    /// <summary>Hits needed by so many players; null = as ordered.</summary>
    internal int? Many;
    /// <summary>Length of the listening as whoever computes the machine announces it.</summary>
    internal double? Told;
    /// <summary>Somebody holds it from behind; so many seconds longer it listens, 0 = nobody.</summary>
    public double Plus { get; internal set; }

    public int Need => Many ?? Order.Need;
    public double ListenTime => Told ?? (Struck >= MachineRules.MercyAfter ? MachineRules.Mercy : MachineRules.Listen) + (Missed ? MachineRules.Miss : 0) + Plus;

    private static string Jump => Loc.L("Kurz vor dem Staubring springen oder mehr als 10 m Abstand halten", "Jump just before the dust ring, or stay more than 10 m away");

    public string Hint
    {
        get
        {
            if (Rolling) return Jump;
            return Phase switch
            {
                MachinePhase.Anchor => Loc.L("Gleich schlägt der Hammer: bereit zum Springen", "The hammer is about to strike: get ready to jump"),
                MachinePhase.Hammer => Jump,
                MachinePhase.Listen => Loc.L("R  oder linke Maustaste halten, Trichter in der Bildmitte", "R  or left mouse button: hold, horn in the centre"),
                MachinePhase.Off => Loc.L("Die Maschine ist aus", "The machine is off"),
                _ => Order.Fixed
                    ? Loc.L("Bis auf 8 m heran und warten, bis der Trichter aufgeht", "Get within 8 m and wait for the horn to open")
                    : Loc.L("Etwa 5 m Abstand halten und warten, bis der Trichter aufgeht", "Keep about 5 m away and wait for the horn to open"),
            };
        }
    }

    /// <summary>Orientation and mouth of the horn from place, direction and slope.</summary>
    internal void Pose()
    {
        var ahead = Fwd.AddScaled(Nrm, -Fwd.Dot(Nrm)).Normalized();
        Quat = MathX.LookQuat(ahead, Nrm);
        var horn = ahead.RotateAxisAngle(Nrm, -HornYaw);
        Horn = Pos.AddScaled(Nrm, MachineRules.HornHeight).AddScaled(ahead, MachineRules.HornAhead).AddScaled(horn, MachineRules.HornReach);
    }

    internal void Enter(MachinePhase phase, double t = 0)
    {
        Phase = phase;
        T = t;
        Blow = 0;
        if (phase == MachinePhase.Hammer)
        {
            Missed = false;
            Cue = 0;
        }
        Over = 0;
        Open = phase == MachinePhase.Listen;
        if (phase != MachinePhase.Listen) Fill = 0;
    }
}
