using Echolot.Core.Audio;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Crew;

/// <summary>
/// Port of src/crew/sound.ts: sounds of the crew (CREW.md 11). Signs are short, soft tones from the scale of the music (D E G A),
/// calculated here (<see cref="CrewTones"/>). In the world only that sounds which can sound there: steps of the others through the
/// ground (vacuum: up to 6 m, dull) or through the air (up to 60 m), their capsules through the water (CrewSound.World). In quiet scenes
/// all signs are silent, and while listening on Triton the steps too.
/// </summary>
public sealed partial class CrewSound(GameCore g) : ICrewSound
{
    private const double Never = -1e9;
    private const double Open = MediumPaths.Open;

    /// <summary>Voice of each person in the shared beat, by <see cref="Who"/>.</summary>
    private static readonly string[] Beat = ["pulse_lub", "pulse_third", "pulse_fourth", "pulse_deep"];
    private static readonly double[] BeatGain = [0.6, 0.9, 0.9, 0.5];
    /// <summary>Everybody beats at a place of their own.</summary>
    private static readonly double[] BeatPan = [0, 0.25, -0.25, 0.12];
    /// <summary>Every rope has its pitch.</summary>
    private static readonly double[] RopeRate = [0.84, 1, 1.22];

    private readonly record struct Deep(string Id, double Rate, double Lowpass, double Gain);

    /// <summary>Ignition: a deeper layer for everybody who holds.</summary>
    private static readonly Deep[] Layers =
        [new("engine_main_loop", 0.8, 1100, 0.95), new("engine_lift_loop", 0.62, 480, 1.05), new("engine_lift_loop", 0.48, 320, 1.15), new("engine_main_loop", 0.4, 230, 1.25)];
    private static readonly string[] LayerKeys = ["zuend0", "zuend1", "zuend2", "zuend3"];

    private static readonly Signal[] Votes = [Signal.Skip, Signal.Cruise];

    private readonly GameCore g = g;
    /// <summary>When a sign was last heard, by its name and whose it is.</summary>
    private readonly Dictionary<(string Name, int? From), double> _last = [];
    private Sound? _sound;
    private bool _made;

    /// <summary>Somebody has to keep the line, and Falk is heard only through noise; and whether it is heard now.</summary>
    private bool _noise, _noisy;

    /// <summary>Layers that were loud in the last frame are set once more.</summary>
    private int _layers;
    private double _fireT = Never, _heldT = Never;
    /// <summary>So many held at the last ignition, and so many hold now.</summary>
    private int _fired, _held;

    /// <summary>First number of the votes that have been heard, by <see cref="Votes"/> and slot; null = none.</summary>
    private readonly double?[,] _voted = new double?[Votes.Length, CrewTables.Max];
    private readonly bool[] _ready = new bool[CrewTables.Max];
    private int _count;

    public string Name => "crewsound";

    private ICrew C => g.Crew!;
    private Sound? S => _sound ??= g.Get<Sound>("sound");
    private double Now => S?.Engine.Now ?? 0;

    /// <summary>While listening on Triton everything the crew does is silent.</summary>
    public bool Hush => C.Quiet && S?.Score.Silent == true;

    public GameTask Init()
    {
        g.Events.On<CrewEvent>("crew", e =>
        {
            if (e.Kind is "join" or "back") Crew("join");
            else if (e.Kind == "lost") Crew("leave");
        });
        g.Events.On("story", _ =>
        {
            _noise = false;
            if (Now - _fireT > 5) _held = 0;
        });
        g.Events.On("dive:ping", _ => C.Event(EventKind.Sonar));
        C.OnEvent((from, kind, _) =>
        {
            if (kind == EventKind.Sonar && from != C.Me) Sonar(from);
        });
        return GameTask.Completed;
    }

    /// <summary>The sound direction while it runs; the first time it learns the calculated sounds.</summary>
    private Sound? Running()
    {
        if (S is not { Engine.Running: true } s) return null;
        if (_made) return s;
        _made = true;
        CrewTones.Define(s.Engine);
        return s;
    }

    /// <summary>Direction −1…1 and distance from the ear.</summary>
    private (double D, double Pan) Bearing(in DVec3 p)
    {
        var to = p - g.View.Pos;
        var d = to.Length;
        var pan = 0.8 * to.Dot(DVec3.UnitX.Rotate(g.View.Quat)) / Math.Max(d, 1.5);
        return (d, pan == 0 || double.IsNaN(pan) ? 0.001 : pan);
    }

    // ---------- Signs ----------

    /// <summary>Belongs to the scene and not to the interface: also heard when that is quiet.</summary>
    private static bool OfTheWorld(string name) => name is "creak" or "tap" or "pulse" or "help" or "air" or "private" or "line_noise" or "line_clear";

    /// <summary>Two messages of the same moment are one tone; coming and going may be reported by the interface as well.</summary>
    private static double Pause(string name) => name switch
    {
        "join" or "leave" => 1.5,
        "vote" or "ready" => 0.2,
        _ => 0.06,
    };

    public void Crew(string name, DVec3? pos = null, int? from = null)
    {
        var s = Running();
        if (name is "line_noise" or "line_clear")
        {
            _noise = name == "line_noise";
            return;
        }
        if (s is null || C.Fast || g.Mode == "boot" || Hush || (!OfTheWorld(name) && (C.Quiet || C.At.Quiet))) return;
        var t = s.Engine.Now;
        if (_last.TryGetValue((name, from), out var last) && t - last < Pause(name)) return;
        _last[(name, from)] = t;
        var f = s.Foley;
        var (d, pan) = pos is { } p ? Bearing(p) : (0, 0);
        switch (name)
        {
            case "creak":
                // The pitch and the direction tell which one it is.
                s.Action.World("mast_creak", pos, 1.15, 26, new ActionSounds.Way { Rate = Rope(s, pos) });
                break;
            case "tap" or "pulse":
                var who = (int)WhoIs(from);
                if (pan == 0) pan = BeatPan[who];
                f.One(Beat[who], BeatGain[who], 1, 5400, pan, t, Category.Signal);
                if (name == "pulse") f.One("pulse_dub", 0.45, 1, 5400, pan, t + 0.4, Category.Signal);
                break;
            case "air":
                f.One("crew_air", 0.8);
                f.One("switch", 0.3, 0.8, 2600, 0, null, Category.Suit);
                break;
            case "help":
                f.One("suit_cloth", 0.7, 0.85);
                if (!C.Quiet) f.One("crew_help", CrewTones.Gain("help"));
                break;
            case "private":
                f.One("crew_private", 0.85);
                break;
            default:
                f.One("crew_" + name, CrewTones.Gain(name) * (pos is null ? 1 : 1 / (1 + d / 400)), 1, Open, pan);
                break;
        }
    }

    private Who WhoIs(int? from) => from is not { } slot ? C.My.Who : MemberAt(slot)?.Who ?? Who.Mika;

    private Member? MemberAt(int slot)
    {
        var members = C.Members;
        for (var i = 0; i < members.Count; i++) if (members[i].Slot == slot) return members[i];
        return null;
    }

    /// <summary>Pitch of the rope whose anchor is the nearest one.</summary>
    private static double Rope(Sound s, DVec3? pos)
    {
        var nearest = 0;
        if (pos is { } p)
        {
            var anchors = s.Ear.Anchors;
            var least = double.PositiveInfinity;
            for (var i = 0; i < anchors.Count; i++)
            {
                var d = (anchors[i] - p).LengthSq;
                if (!(d < least)) continue;
                least = d;
                nearest = i;
            }
        }
        return RopeRate[nearest % 3];
    }

    /// <summary>Signs nobody reports: somebody votes for skipping, is ready in the lobby, the countdown runs.</summary>
    private void Signs()
    {
        bool vote = false, ready = false;
        for (var n = 0; n < Votes.Length; n++)
        {
            var votes = C.Signals(Votes[n]);
            for (var slot = 0; slot < CrewTables.Max; slot++)
            {
                double? now = votes.TryGetValue(slot, out var v) ? v.Length > 0 ? v[0] : double.NaN : null;
                // Another place on the map is another vote.
                if (now is { } value && !(_voted[n, slot] is { } before && before.Equals(value))) vote = true;
                _voted[n, slot] = now;
            }
        }
        var lobby = !C.Lobby.Started;
        for (var slot = 0; slot < CrewTables.Max; slot++)
        {
            var now = lobby && MemberAt(slot) is { Ready: true, Lost: false };
            ready |= now && !_ready[slot];
            _ready[slot] = now;
        }
        // Several at the same moment are one tone.
        if (vote) Crew("vote");
        if (ready) Crew("ready");
        var left = C.At.Launch is { } t ? (int)Math.Clamp(Math.Ceiling(t - C.Now()), 0, int.MaxValue) : 0;
        if (left == _count) return;
        _count = left;
        if (left > 0) Crew(left > 1 ? "tick" : "tick_last");
    }

    // ---------- Shared ignition ----------

    public void Ignition(int holding)
    {
        var s = Running();
        if (s is null || C.Fast) return;
        _fired = Math.Clamp(holding, 1, Layers.Length);
        _fireT = s.Engine.Now;
        _held = 0;
        var f = s.Foley;
        f.One("impact_hull", 0.75 + 0.12 * _fired, 0.5, 200 + 50 * _fired, 0, null, Category.Structure);
        f.One("spool_up", 0.4, 0.7);
        f.One("creak", 0.25, 0.75, Open, 0.3, s.Engine.Now + 0.5);
    }

    /// <summary>It rumbles already while they hold, more with everybody; at the ignition it breaks loose and dies away.</summary>
    private void Burn(Sound s)
    {
        var t = s.Engine.Now;
        var n = Math.Max(C.Claims("ignite").Count, C.Claims("ignite2").Count);
        if (n > 0)
        {
            _held = n;
            _heldT = t;
        }
        else if (t - _heldT > 12) _held = 0;
        var a = t - _fireT;
        var on = a < 9;
        if (!on && _held == 0 && _layers == 0) return;
        var busy = s.Engine.IsVoicePlaying ? 0.7 : 1;
        var swell = false;
        for (var i = 0; i < Layers.Length; i++)
        {
            var layer = Layers[i];
            var up = on && i < _fired ? a < 2.6 ? 1 : Math.Exp(-(a - 2.6) / 1.7) : 0;
            var wait = !on && i < _held ? 0.16 : 0;
            var k = Math.Max(up, wait);
            if (k == 0 && i >= _layers) continue;
            var heard = k > 0.01;
            swell |= heard;
            var burns = up != 0;
            s.Engine.Loop(layer.Id, LayerKeys[i]).Set(new LoopSettings
            {
                Gain = heard ? layer.Gain * k * (burns ? 1 : busy) : 0,
                Rate = layer.Rate * (burns ? 0.9 + 0.1 * Math.Min(1, a / 1.5) : 0.8),
                Lowpass = burns ? layer.Lowpass : layer.Lowpass * 0.45,
                T = burns ? a < 0.5 ? 0.12 : 0.5 : 0.8,
            });
        }
        _layers = swell ? Layers.Length : 0;
    }

    /// <summary>To keep the line: it is noisy only as long as Falk speaks.</summary>
    private void Line(Sound s, bool quiet)
    {
        var on = _noise && !quiet && s.Ear.FalkSpeaks;
        if (!on && !_noisy) return;
        _noisy = on;
        // The file is very quiet.
        s.Engine.Loop("radio_static_loop", "crew_line").Set(new LoopSettings { Gain = on ? 5.5 : 0, Rate = 1, Lowpass = 5200, T = 0.3 });
    }

    public void Update(double dt)
    {
        if (S is not { Engine.Running: true } s) return;
        Signs();
        if (dt <= 0) return;
        Burn(s);
        var quiet = Hush || C.Fast || g.Paused;
        Line(s, quiet);
        Others(s, dt, quiet);
    }
}
