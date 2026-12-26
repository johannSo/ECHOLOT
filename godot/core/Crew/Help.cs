using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Crew;

/// <summary>Times and distances of helping each other (CREW.md 5.5), in s and m.</summary>
public static class HelpRules
{
    public const double Near = 2.3, Up = 0.6, Share = 2, Air = 3, Wait = 25;
    /// <summary>Knocked over, without help.</summary>
    public const double Dazed = 3.2;
    /// <summary>Air is short below this share.</summary>
    public const double Low = 0.25;
    public const double Group = 60, Machine = 25, Come = 15;
    /// <summary>Within this distance it is worth waiting for friends.</summary>
    public const double Hope = 400;
}

/// <summary>
/// Port of src/crew/help.ts: being there for each other. Helping up, sharing air, waking somebody without air, catching up with
/// the group. Everybody only changes their own figure; the other one gets an event and accepts it.
/// </summary>
/// <remarks>
/// Event Help: [0, duration] I lie; [1, slot] I help them up. Event Air: [slot, supply afterwards, 0 shared or 1 woken].
/// The Godot side draws the dark edge while <see cref="Down"/>, with <see cref="Notice"/>, <see cref="Seconds"/> and
/// <see cref="Breath"/>.
/// </remarks>
public sealed partial class Help(GameCore g) : IHelp
{
    private readonly GameCore g = g;
    private double _t;
    /// <summary>Per slot: lies until.</summary>
    private readonly double[] _lies = new double[CrewTables.Max];
    private double _gave = -9;

    public string Name => "help";

    /// <summary>I lie without air.</summary>
    public bool Down { get; private set; }

    private ICrew Crew => g.Crew!;
    private Eva? Eva => g.Get<Eva>("eva");
    private IStoryGoal? Story => g.Get<IStoryGoal>("story");

    private Member? Find(int slot)
    {
        for (var i = 0; i < Crew.Members.Count; i++) if (Crew.Members[i].Slot == slot) return Crew.Members[i];
        return null;
    }

    private static bool Known(double slot) => slot is >= 0 and < CrewTables.Max && slot == Math.Floor(slot);

    public bool Fallen(int slot) => Known(slot) && (Find(slot)?.Station == Station.Down || _lies[slot] > _t);

    public GameTask Init()
    {
        Crew.OnEvent(Heard);
        Offer("hilfe_luft", HelpRules.Air, m => m.Station == Station.Down && Crew.My.O2 > 0.03, n => Loc.L($"{n} Luft geben", $"Give {n} air"), GiveAir);
        Offer("hilfe_auf", HelpRules.Up, m => m.Station != Station.Down && Fallen(m.Slot), n => Loc.L($"{n} aufhelfen", $"Help {n} up"), m =>
        {
            Crew.Event(EventKind.Help, 1, m.Slot);
            _lies[m.Slot] = 0;
        });
        Offer("hilfe_teilen", HelpRules.Share, CanShare, n => Loc.L($"Luft mit {n} teilen", $"Share air with {n}"), ShareAir);
        return GameTask.Completed;
    }

    // ---------- Helping ----------

    /// <summary>One more thing to do with F at a friend.</summary>
    private void Offer(string id, double hold, Func<Member, bool> fits, Func<string, string> label, Action<Member> use)
    {
        if (g.Get<Interact>("interact") is not { } interact) return;
        Member? who = null;
        string named = "", text = "";
        var lang = Loc.Here;
        interact.Add(new Interactable(id, Pos, HelpRules.Near + 0.6, Label, () =>
        {
            if (who is not null) use(who);
        }) { Hold = hold });

        DVec3? Pos()
        {
            who = Closest(fits);
            return who is null ? null : who.Body!.Pos.AddScaled(who.Body.Up, 0.5);
        }

        string Label()
        {
            // Asked in every frame: the text is built once for each name and language.
            if (who is not null && (named != who.Name || lang != Loc.Here))
            {
                (named, lang) = (who.Name, Loc.Here);
                text = label(named);
            }
            return text;
        }
    }

    private Member? Closest(Func<Member, bool> fits)
    {
        if (Eva is not { Active: true, Locked: false } eva || Down || Crew.Quiet || Story?.Cine == true) return null;
        Member? best = null;
        var near = HelpRules.Near + 0.4;
        for (var i = 0; i < Crew.Members.Count; i++)
        {
            var m = Crew.Members[i];
            if (m.Me || m.Lost || m.Gap > 2 || m.Body is not { Dive: false } body || !fits(m)) continue;
            var d = body.Pos.DistanceTo(eva.Pos);
            if (d >= near) continue;
            near = d;
            best = m;
        }
        return best;
    }

    private void GiveAir(Member m)
    {
        var eva = Eva!;
        var part = eva.O2 / 3;
        eva.O2 -= part;
        Crew.Event(EventKind.Air, m.Slot, part, 1);
        _ = eva.PlayClip("kneel_scan_out");
    }

    private bool CanShare(Member m) =>
        m.Station != Station.Down && !Fallen(m.Slot) && m.O2 < HelpRules.Low && Crew.My.O2 > m.O2 + 0.08 && _t - _gave > 3;

    private void ShareAir(Member m)
    {
        var eva = Eva!;
        var part = (eva.O2 + m.O2) / 2;
        eva.O2 = part;
        _gave = _t;
        Crew.Event(EventKind.Air, m.Slot, part, 0);
    }

    private void Heard(int from, EventKind kind, double[] v)
    {
        if (kind is not (EventKind.Help or EventKind.Air) || !Known(from) || Find(from) is not { } m) return;
        var near = m.Me || (m.Body is { } a && Crew.My.Body is { } b && a.Pos.DistanceTo(b.Pos) < 12);
        if (kind == EventKind.Help) HeardHelp(m, v, near);
        else if (near && v.Length == 3) HeardAir(m, v);
    }

    private void HeardHelp(Member m, double[] v, bool near)
    {
        if (v.Length != 2 || !double.IsFinite(v[1])) return;
        if (v[0] == 0) _lies[m.Slot] = _t + MathX.Clamp(v[1], 0, 6);
        if (v[0] != 1 || !Known(v[1])) return;
        _lies[(int)v[1]] = 0;
        if (v[1] != Crew.Me || m.Me || !near || _daze <= 0) return;
        _daze = 1e-6;
        Crew.Sound.Crew("help");
    }

    private void HeardAir(Member m, double[] v)
    {
        if (m.Me)
        {
            Crew.Sound.Crew("air");
            return;
        }
        if (v[0] != Crew.Me || !double.IsFinite(v[1]) || v[2] is not (0 or 1) || Eva is not { Active: true } eva) return;
        var part = MathX.Clamp(v[1], 0, 1);
        Crew.Sound.Crew("air");
        if (v[2] == 1)
        {
            if (!Down) return;
            eva.O2 = Math.Max(eva.O2, Math.Min(part, 0.34));
            Wake();
            g.Ui?.Notify(Loc.L($"{m.Name} hat dir Luft gegeben.", $"{m.Name} gave you some air."));
        }
        else if (part > eva.O2)
        {
            eva.O2 = Math.Min(part, (eva.O2 + 1) / 2 + 0.02);
            g.Ui?.Notify(Loc.L($"{m.Name} teilt die Luft mit dir.", $"{m.Name} is sharing air with you."));
        }
    }

    // ---------- Each frame ----------

    public void Update(double dt)
    {
        _t += dt;
        if (dt <= 0) return;
        var eva = Eva;
        Knocked(eva, dt);
        if (eva is not null) Mine(eva, dt);
        Paint();
        Together();
        LowAir(eva);
    }

    /// <summary>Whoever runs out of air learns once that friends can help.</summary>
    private void LowAir(Eva? eva)
    {
        if (eva is null) return;
        if (!eva.Active || eva.O2 >= HelpRules.Low || Down || _asked)
        {
            if (eva.O2 > 0.4) _asked = false;
            return;
        }
        if (g.Mode != "eva") return;
        for (var i = 0; i < Crew.Members.Count; i++)
        {
            var m = Crew.Members[i];
            if (!Other(m) || m.O2 <= eva.O2 + 0.1 || m.Body!.Pos.DistanceTo(eva.Pos) >= 150) continue;
            _asked = true;
            g.Ui?.Notify(Loc.L($"{m.Name} kann mit dir teilen: Geht nah zusammen.", $"{m.Name} can share air with you: stand close together."));
            return;
        }
    }

    private bool _asked;
}
