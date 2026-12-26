using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Crew;

/// <summary>Numbers of the creaking ropes (ROPE in src/crew/ropes.ts), in s and m.</summary>
public static class RopeRules
{
    /// <summary>First creaking after the front has arrived, quiet until the next one, after that none begins any more.</summary>
    public const double First = 1.2, Rest = 0.9, Last = 9.5;
    /// <summary>So long it still holds; if nobody is this near, the way there at a run (m/s) in addition, at most so long.</summary>
    public const double Hold = 4, Near = 5, Run = 2.6, Most = 9.5;
    /// <summary>In addition if somebody holds the mast.</summary>
    public const double Foot = 1.5;
    /// <summary>Extra time for the network; for somebody who is pulling already.</summary>
    public const double Late = 0.4, Pull = 1;
    /// <summary>After so many missed ones the mast falls.</summary>
    public const int Missed = 2;
}

/// <summary>
/// Port of src/crew/ropes.ts: creaking ropes at the mast on Titan (CREW.md 4, 6.2). The host keeps the clock of the storm, says
/// which rope creaks and whether the mast falls; whoever pulls claims "seil_i" (stage m7/mast). Everybody computes wind and swaying
/// from the same clock.
/// </summary>
/// <remarks>For the picture: <see cref="Creak"/> and <see cref="Stir"/>; <see cref="MastRig"/> already lets the rope flap.</remarks>
public sealed class Ropes : IRopes
{
    private readonly GameCore g;
    private int? _creak;
    /// <summary>Time left and full time of the creaking rope, s.</summary>
    private double _left, _full = RopeRules.Hold;
    private int _missed, _count;
    /// <summary>The next one creaks then at the earliest (s after the front).</summary>
    private double _next;
    /// <summary>These have creaked already.</summary>
    private readonly bool[] _used = new bool[3];
    /// <summary>So long the state here has differed from that of the host.</summary>
    private double _odd;
    /// <summary>Until the next creaking sound.</summary>
    private double _tick;
    private readonly double[] _shake = new double[3];
    private (int Rope, double Step)? _shown;
    private bool _on;
    private readonly Goal[] _goals;
    private readonly StormPacket _packet = new();
    /// <summary>To give each player outside a rope: whose it is, −1 = nobody's.</summary>
    private readonly int[] _of = new int[3];

    public Ropes(GameCore game)
    {
        g = game;
        _goals = [Rope(0), Rope(1), Rope(2), new Goal { Kind = "use", Id = "mast_halten", Pos = () => Foot(), R = 2.6, Close = true }];
    }

    public string Name => "ropes";
    public int? Creak => _creak;
    private Storm? Storm => g.Get<Storm>("storm");
    private ICrew Crew => g.Crew!;

    private Goal Rope(int i) => new() { Kind = "walk", Pos = () => Storm is { } storm && i < storm.Anchors.Count ? storm.Anchors[i] : null, R = 2.4, Close = true };

    /// <summary>Host: rope i has been tightened.</summary>
    public void Tighten(int i)
    {
        if (_creak == i && Crew.Host && Storm is { } storm) Quiet(storm, true);
    }

    /// <summary>The rope is quiet again.</summary>
    private void Quiet(Storm storm, bool held)
    {
        DVec3? at = _creak is { } i && i < storm.Anchors.Count ? storm.Anchors[i] : null;
        _creak = null;
        _next = storm.Since + RopeRules.Rest;
        if (!held) storm.Jerk(1);
        if (at is not { } p || g.Mode != "eva") return;
        if (!held || g.Get<IEva>("eva") is { } eva && eva.Pos.DistanceTo(p) < 5) Crew.Sound.Crew(held ? "repair_hit" : "repair_miss");
    }

    /// <summary>How much rope k flaps now, 0…1.</summary>
    public double Stir(int k) => _shake[k];

    // ---------- Clock and fall, from Storm ----------

    public void Begin()
    {
        _creak = null;
        _left = _next = _odd = 0;
        _missed = _count = 0;
        Array.Clear(_used);
        Array.Clear(_shake);
        Offer(true);
    }

    /// <summary>Takes over the time of the host; false = I keep it myself.</summary>
    public bool Sync(Storm storm, double dt)
    {
        if (Crew.Host || Crew.Feed(Feeds.Storm) is not { } p || p.Phase == "aus") return false;
        storm.SetTime(Crew.Now() - p.T);
        if (p.Creak != _creak)
        {
            if (_creak is not null) Quiet(storm, p.Missed <= _missed);
            _creak = p.Creak;
            _full = Math.Max(0.5, p.CreakT);
            _left = p.CreakT;
            if (_creak is not null) Start();
        }
        else if (_creak is not null)
        {
            _left = Math.Max(0, _left - dt);
        }
        _missed = p.Missed;
        var down = p.State is (int)MastPose.Falls or (int)MastPose.Lies;
        if (down && !storm.Toppled)
        {
            storm.Topple(new Storm.Told(p.Loose, p.FallX, p.FallY, p.Lean, p.State == (int)MastPose.Lies));
            _creak = null;
        }
        TakeOver(storm, p, down, dt);
        return true;
    }

    /// <summary>Whoever came later takes over what holds already.</summary>
    private void TakeOver(Storm storm, StormPacket p, bool down, double dt)
    {
        var same = p.Loose == storm.Loose && down == storm.Fallen;
        for (var k = 0; k < 3; k++) same &= p.Fixed[k] == storm.Fixed[k];
        _odd = same ? 0 : _odd + dt;
        if (_odd <= 1.5) return;
        _odd = 0;
        for (var k = 0; k < 3; k++) storm.SetFixed(k, p.Fixed[k]);
        storm.Loose = p.Loose;
        // Fell only here, while the connection was gone.
        if (storm.Fallen && !down) storm.Stand();
    }

    private static bool AllFixed(Storm storm) => storm.Fixed[0] && storm.Fixed[1] && storm.Fixed[2];

    /// <summary>Host: a = s after the front has arrived.</summary>
    public void Rule(Storm storm, double a, double dt)
    {
        if (storm.Fallen || storm.Toppled || a < 0 || !AllFixed(storm))
        {
            _creak = null;
            return;
        }
        if (_creak is not { } i)
        {
            if (_count < Crew.Scale.Ropes && a > Math.Max(RopeRules.First, _next) && a < RopeRules.Last && Crew.AnyOut()) Pick(storm);
            return;
        }
        // While packets are missing nobody counts: perhaps the other one is pulling already.
        if (Silent()) return;
        _left -= dt;
        if (_left > -(Pulled(storm.Anchors[i]) ? RopeRules.Pull : RopeRules.Late)) return;
        _missed++;
        Quiet(storm, false);
        if (_missed < RopeRules.Missed || g.Settings.Resist == "ruhig") return;
        storm.SetFixed(i, false);
        storm.Topple();
    }

    private bool Silent()
    {
        for (var i = 0; i < Crew.Members.Count; i++) if (Crew.Members[i] is { Me: false, Body: not null, Lost: false, Gap: > 1 }) return true;
        return false;
    }

    private bool Pulled(in DVec3 at)
    {
        for (var i = 0; i < Crew.Members.Count; i++)
        {
            var m = Crew.Members[i];
            if (m.Body is { } body && body.Pos.DistanceTo(at) < 3.4 && Holds(m)) return true;
        }
        return false;
    }

    private bool Holds(Member m) => m.Me ? g.Get<Interact>("interact")?.Progress > 0 : Crew.Figure(m.Slot)?.Hold == true;

    /// <summary>First where somebody stands near; none twice while others are left.</summary>
    private void Pick(Storm storm)
    {
        if (_used[0] && _used[1] && _used[2]) Array.Clear(_used);
        var best = 0;
        double least = 1e9, way = 0;
        for (var k = 0; k < 3; k++)
        {
            var d = double.PositiveInfinity;
            for (var i = 0; i < Crew.Active.Count; i++) d = Math.Min(d, Crew.Active[i].Body is { } body ? body.Pos.DistanceTo(storm.Anchors[k]) : 1e3);
            var s = (_used[k] ? 100 : 0) + (d < 14 ? 0 : d) + 8 * g.Rng.Next();
            if (s >= least) continue;
            least = s;
            best = k;
            way = d;
        }
        _used[best] = true;
        _creak = best;
        _left = _full = Math.Min(RopeRules.Most, RopeRules.Hold + Math.Max(0, way - RopeRules.Near) / RopeRules.Run) + (Steady ? RopeRules.Foot : 0);
        Start();
    }

    private void Start()
    {
        _tick = 0;
        _count++;
    }

    private DVec3? Foot() => Storm is { } storm ? storm.Mast.AddScaled(storm.Mast.Normalized(), 0.9) : null;

    /// <summary>Somebody holds the mast at its foot: it sways half as much.</summary>
    public bool Steady
    {
        get
        {
            if (Storm is not { Anchors.Count: > 0, Fallen: false } storm) return false;
            for (var i = 0; i < Crew.Members.Count; i++)
            {
                var m = Crew.Members[i];
                if (m.Body is not { } body || body.Pos.DistanceTo(storm.Mast) >= 3.4 || !Holds(m)) continue;
                if (!m.Me || g.Get<Interact>("interact")?.Current?.Id == "mast_halten") return true;
            }
            return false;
        }
    }

    /// <summary>So many pull at the lying mast; together it goes faster.</summary>
    public int Hands
    {
        get
        {
            if (Storm is not { } storm) return 1;
            var n = 0;
            for (var i = 0; i < Crew.Members.Count; i++)
            {
                var m = Crew.Members[i];
                if (m.Body is { } body && body.Pos.DistanceTo(storm.Mast) < 4.4 && (m.Me || Holds(m))) n++;
            }
            return Math.Max(1, n);
        }
    }

    // ---------- For the story (stage m7/mast) ----------

    private bool Ready => Storm is { Fallen: false, Toppled: false, Phase: "zieht auf" or "da" } storm && Crew.N > 1 && AllFixed(storm);

    /// <summary>My place: the rope whose anchor I have set; whoever has none, a free one; if none is left, the foot of the mast (3).</summary>
    private int Post()
    {
        Array.Fill(_of, -1);
        for (var k = 0; k < 3; k++)
        {
            if (Crew.Rec(AnchorKeys[k]) is { } rec && !HasRope(rec.Slot) && Outside(rec.Slot)) _of[k] = rec.Slot;
        }
        for (var i = 0; i < Crew.Members.Count; i++)
        {
            var m = Crew.Members[i];
            if (!Outside(m) || HasRope(m.Slot)) continue;
            var k = Array.IndexOf(_of, -1);
            if (k < 0) break;
            _of[k] = m.Slot;
        }
        var mine = Array.IndexOf(_of, Crew.Me);
        return mine < 0 ? 3 : mine;
    }

    private static readonly string[] AnchorKeys = ["anker_0", "anker_1", "anker_2"];

    private bool HasRope(int slot) => Array.IndexOf(_of, slot) >= 0;
    private static bool Outside(Member m) => m is { Body: not null, Away: false, Lost: false };

    private bool Outside(int slot)
    {
        for (var i = 0; i < Crew.Members.Count; i++) if (Crew.Members[i].Slot == slot) return Outside(Crew.Members[i]);
        return false;
    }

    public Goal? Goal() => Ready ? _goals[Post()] : null;

    public string? Text()
    {
        if (!Ready) return null;
        return Post() == 3
            ? Loc.L("Den Mast am Fuß festhalten: Er schwankt nur halb so viel", "Hold the foot of the mast: it sways only half as much")
            : Loc.L("An deinem Seil bleiben und hinhören", "Stay by your rope and listen");
    }

    public string? Hint()
    {
        if (!Ready) return null;
        var pad = g.Input.OnPad;
        if (_creak is not null)
        {
            return pad
                ? Loc.L("A  am knarrenden Seil halten", "A  hold at the creaking rope")
                : Loc.L("F  am knarrenden Seil halten", "F  hold at the creaking rope");
        }
        if (Post() == 3) return pad ? Loc.L("A  gedrückt halten", "A  keep holding") : Loc.L("F  gedrückt halten", "F  keep holding");
        return pad
            ? Loc.L("Wenn es knarrt: hin und A halten", "When it creaks: go there and hold A")
            : Loc.L("Wenn es knarrt: hin und F halten", "When it creaks: go there and hold F");
    }

    // ---------- Every frame ----------

    private void Offer(bool on)
    {
        if (on == _on) return;
        _on = on;
        var things = g.Get<Interact>("interact");
        if (!on)
        {
            things?.Remove("mast_halten");
            return;
        }
        things?.Add(new Interactable("mast_halten", Foot, 2.8, () => Loc.L("Mast festhalten", "Hold the mast"), () => { })
        {
            Hold = 1e4, Anywhere = true, Modes = ["eva"],
            Enabled = () => Ready && (Storm!.Phase == "da" || Storm.Left < 8),
        });
    }

    public void Update(double dt)
    {
        if (dt <= 0 || Storm is not { } storm) return;
        if (storm.Phase == "aus")
        {
            if (_on)
            {
                Offer(false);
                _creak = null;
                Array.Clear(_shake);
                Sign();
            }
            Crew.Put(Feeds.Storm, null);
            return;
        }
        for (var k = 0; k < 3; k++) _shake[k] = MathX.Damp(_shake[k], _creak == k ? 1 : 0, _creak == k ? 5 : 9, dt);
        if (_creak is { } i && (_tick -= dt) <= 0)
        {
            _tick = 1 + 0.5 * g.Rng.Next();
            if (i < storm.Anchors.Count) Crew.Sound.Crew("creak", storm.Anchors[i]);
        }
        Sign();
        if (!Crew.Host) return;
        Pack(storm);
        Crew.Put(Feeds.Storm, _packet);
    }

    private void Pack(Storm storm)
    {
        var p = _packet;
        p.Phase = storm.Phase;
        for (var k = 0; k < 3; k++) p.Fixed[k] = storm.Fixed[k];
        p.Loose = storm.Loose;
        p.State = (int)storm.Pose;
        p.T = Math.Max(0, Crew.Now() - storm.Since);
        p.Lean = MathX.Clamp(storm.Lean, -4, 4);
        (p.FallX, p.FallY) = storm.Falling;
        p.Creak = _creak;
        p.Missed = _missed;
        p.CreakT = Math.Max(0, _left);
    }

    /// <summary>The time it still holds, for all outside.</summary>
    private void Sign()
    {
        var i = g.Mode == "eva" ? _creak : null;
        var f = i is null ? 0 : MathX.Clamp(_left / _full, 0, 1);
        (int, double)? now = i is { } rope ? (rope, MathX.Round(f * 40)) : null;
        if (now == _shown) return;
        _shown = now;
        g.Ui?.Prompt("mission", i is null ? null : Loc.L("Seil knarrt", "Rope creaking"), i is null ? null : new PromptOpts(Progress: f));
    }
}
