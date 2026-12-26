using System.Text.Json.Nodes;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Tests.Crew;

/// <summary>Rounds in which one thing happens at one place, and crews on foot beside the landed ship.</summary>
internal static partial class Suites
{
    /// <summary>
    /// A run of three from the stage "at" on (or from o.From, if given) in which something happens once, so many seconds after that stage has begun.
    /// </summary>
    public static Round Once(string at, double after, Action<Round> act, RoundOptions o, Func<Round, bool>? when = null, Action<Round>? judge = null)
    {
        var hit = false;
        return Round.Play(
            o with { From = o.From ?? at, Crew = [Who.Robin, Who.Mika, Who.Kim] },
            r => r.Trouble = true,
            r =>
            {
                if (hit || r.Stage != at || r.T - r.Since <= after || when?.Invoke(r) == false) return;
                hit = true;
                r.Note("the case");
                act(r);
            },
            r =>
            {
                r.Must(hit, "the case did not come up");
                judge?.Invoke(r);
            });
    }

    /// <summary>The pilot, who is not the host.</summary>
    public static bool Guest(this Round r) => r.Pilot is { } p && p != r.Host;

    /// <summary>What this player has sent last, as the others see it.</summary>
    public static JsonObject? Packet(this Mate c) => c.C.Link.Peers().FirstOrDefault(p => p.Me)?.Data;

    public static Interact It(this Mate c) => c.Part<Interact>("interact");
    public static string? Offered(this Mate c) => c.It().Current?.Id;

    /// <summary>How another one sees this player.</summary>
    public static Member Sees(this Mate c, Mate other) => c.Crew.Members.First(m => m.Slot == other.Crew.Me);

    // ---------- On foot ----------

    /// <summary>Landed on Mars, everybody outside, so many metres beside each other.</summary>
    public static Round Outside(params double[] x)
    {
        var r = Deck(x.Length);
        r.Put("mars", 120, 18);
        r.Run(1);
        r.Land();
        r.Run(2);
        foreach (var c in r.Here) c.C.Run(() => { _ = c.Eva().Exit(); });
        r.Until(() => r.Here.TrueForAll(c => c.G.Mode == "eva" && c.Eva().Active && !c.Eva().Locked), 40, "not everybody is outside");
        r.Run(1);
        r.Spot(x);
        r.Run(1.5);
        r.Must(r.Here.TrueForAll(c => c.Crew.Active.Count == x.Length && c.Crew.Members.All(m => m.Body is not null)), "they do not see each other outside");
        return r;
    }

    /// <summary>In a row 25 m north of the ship.</summary>
    public static void Spot(this Round r, params double[] x)
    {
        var ship = r.Here[0].G.Ship.Pos;
        var up = ship.Normalized();
        var east = DVec3.UnitY.Cross(up).Normalized();
        var north = up.Cross(east);
        for (var i = 0; i < x.Length; i++)
        {
            var (c, at) = (r.Here[i], ship.AddScaled(north, 25).AddScaled(east, x[i]));
            c.C.Run(() => c.Eva().SetPose(at));
        }
    }

    public static double Apart(Mate a, Mate b) => a.Eva().Pos.DistanceTo(b.Eva().Pos);
}
