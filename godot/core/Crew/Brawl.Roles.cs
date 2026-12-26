using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Crew;

// Who does best what, what the screen says about it, and how people keep out of each other's way.
public sealed partial class Brawl
{
    /// <summary>Behind it and close enough.</summary>
    private static bool Behind(Prospector x, in DVec3 p)
    {
        var d = p - x.Pos;
        return d.Length < BrawlRules.Grip && d.Dot(x.Fwd) < -0.35;
    }

    /// <summary>Handle at the stern: once a round, as long as the feet are down.</summary>
    private void AddGrip(Fight f)
    {
        g.Get<Interact>("interact")?.Add(new Interactable("halten_" + f.Id, Handle, BrawlRules.Grip + 0.4, () => Loc.L("Von hinten festhalten", "Hold it from behind"), Grab)
        {
            Hold = BrawlRules.Hold, Enabled = Possible,
        });

        DVec3? Handle() => Machines?.Get(f.Id) is { Placed: true } x ? x.Pos.AddScaled(x.Fwd, -0.8).AddScaled(x.Up, 0.8) : null;

        bool Possible() =>
            Machines?.Get(f.Id) is { Awake: true, Off: false, Plus: 0, Phase: MachinePhase.Anchor or MachinePhase.Hammer or MachinePhase.Listen } x
            && !f.Held && Eva is { } eva && Behind(x, eva.Pos);

        void Grab()
        {
            f.Held = true;
            Crew.Claim(f.Halt);
            Crew.Sound.Crew("tap", Machines?.Get(f.Id)?.Pos);
        }
    }

    /// <summary>
    /// Once a round and with a new target: whoever it hears makes noise; whoever stands closest behind it holds on to it; the
    /// others aim. Follows only from what everybody sees.
    /// </summary>
    private void Deal(Prospector x, Fight f)
    {
        if (f.Dealt == (f.Round, f.Target)) return;
        f.Dealt = (f.Round, f.Target);
        Array.Clear(f.Parts);
        var members = Crew.Members;
        int n = 0, rest = 0;
        for (var i = 0; i < members.Count; i++)
        {
            if (!Takes(members[i], x)) continue;
            n++;
            if (members[i].Slot != f.Target) rest++;
        }
        if (n < 2) return;
        var stern = x.Pos.AddScaled(x.Fwd, -1.4);
        Member? closest = null;
        for (var i = 0; i < members.Count; i++)
        {
            var m = members[i];
            if (!Takes(m, x)) continue;
            if (m.Slot == f.Target)
            {
                f.Parts[m.Slot] = Core.Crew.Part.Krach;
                continue;
            }
            f.Parts[m.Slot] = Core.Crew.Part.Strahl;
            // Almost equally close: the lower slot, so that all computers agree.
            if (closest is null || m.Body!.Pos.DistanceTo(stern) < closest.Body!.Pos.DistanceTo(stern) - 1) closest = m;
        }
        if (rest >= 2) f.Parts[closest!.Slot] = Core.Crew.Part.Griff;
    }

    private static bool Takes(Member m, Prospector x) => Out(m, x, BrawlRules.Team) && !m.Away && m.Station != Station.Down;

    // ---------- Texts ----------

    public string Hint(IMachine machine)
    {
        if (machine is not Prospector x || Eva is not { } eva) return machine.Hint;
        var d = x.Pos.DistanceTo(eva.Pos);
        var role = Part(x.Id);
        var f = Of(x.Id);
        var aims = x.Open && x.Horn.DistanceTo(eva.Eye) < MachineRules.Reach;
        if (role is null || x.Off || x.Phase == MachinePhase.Hammer || x.Rolling || (x.Phase == MachinePhase.Anchor && d < 11 && role != Core.Crew.Part.Griff))
            return x.Open && !x.Rolling && !aims ? Closer : x.Hint;
        if (role == Core.Crew.Part.Griff && !f.Held && x.Plus == 0) return Loc.L("Von hinten festhalten: F", "Hold it from behind: F");
        if (aims) return x.Hint;
        if (role == Core.Crew.Part.Krach) return Loc.L("Krach machen: hüpfen", "Make a racket: hop");
        return x.Open ? Closer : Loc.L("Auf den Trichter zielen, sobald er aufgeht", "Aim for the horn as soon as it opens");
    }

    private static string Closer => Loc.L("Bis auf 8 m heran, der Trichter ist offen", "Get within 8 m, the horn is open");

    public string Label(Prospector x)
    {
        if (x.Plus > 0) return Loc.L("Schürfer · festgehalten", "Prospector · held fast");
        Member? hunted = null;
        var members = Crew.Members;
        if (Target(x.Id) is { } target) for (var i = 0; i < members.Count; i++) if (members[i].Slot == target) hunted = members[i];
        if (hunted is null || Crew.N < 2) return Loc.L("Schürfer", "Prospector");
        if (hunted.Me) return Loc.L("Schürfer · hört dich", "Prospector · hears you");
        // Asked in every frame.
        var f = Of(x.Id);
        if (f.Named != hunted.Name || f.NamedIn != Loc.Lang)
        {
            (f.Named, f.NamedIn) = (hunted.Name, Loc.Lang);
            f.Text = Loc.L($"Schürfer · hört {f.Named}", $"Prospector · hears {f.Named}");
        }
        return f.Text;
    }

    // ---------- Keeping apart ----------

    /// <summary>Nobody stands in somebody else: whoever comes closer than an arm's length gives way a little; everybody only pushes themselves.</summary>
    private void Apart(double dt)
    {
        var crew = Crew;
        if (g.Mode != "eva" || Eva is not { Active: true, Locked: false, Clip: null, State: EvaState.Ground } eva || crew.My.Station == Station.Down) return;
        var members = crew.Members;
        for (var i = 0; i < members.Count; i++)
        {
            var m = members[i];
            if (m.Me || m.Lost || m.Gap > 1 || m.Station == Station.Down || m.Body is not { Dive: false, State: EvaState.Ground, Clip: null } body) continue;
            var d = eva.Pos - body.Pos;
            var h = d.Dot(eva.Up);
            if (Math.Abs(h) > 1.2 || d.LengthSq > 2) continue;
            d = d.AddScaled(eva.Up, -h);
            var l = d.Length;
            if (l > BrawlRules.Arm) continue;
            if (l < 0.02)
            {
                d = eva.Face.Cross(eva.Up) * (crew.Me < m.Slot ? 1 : -1);
                l = d.Length;
                if (l == 0) l = 1;
            }
            eva.Pos = eva.Pos.AddScaled(d, Math.Min((BrawlRules.Arm - l) * 0.5, 0.8 * dt) / l).WithLength(eva.Pos.Length);
        }
    }
}
