using Echolot.Core.Crew;
using Echolot.Core.Game;
using Xunit.Abstractions;
using static Echolot.Tests.Crew.Suites;

namespace Echolot.Tests.Crew;

/// <summary>
/// Second part of the suite "faelle" of tests/crewsim.mjs: games that start again, computers that sleep, lines that are cut or slow (CREW.md 7, 13.3).
/// </summary>
[Trait("Suite", "faelle")]
[Trait("Category", "Long")]
public sealed class LineSuiteTests(ITestOutputHelper output)
{
    private static RoundOptions Until(string until) => new() { Until = until };

    // ---------- The pilot starts their game again ----------

    [Fact]
    public void Pilot_starts_again_while_the_ship_stands()
    {
        var o = Until("m2") with { Style = [Style.Normal, Style.Stumm, Style.Normal] };
        Once("m1/station", 12, r => r.Reload(), o, r => r.Guest() && r.Pilot!.G.Mode == "flight" && r.Pilot.G.Ship.Landed).Close(output);
    }

    [Fact]
    public void Pilot_starts_again_on_foot() => Once("m1/station", 12, r => r.Reload(), Until("m2"), r => r.Guest() && r.Pilot!.G.Mode == "eva").Close(output);

    [Fact]
    public void Pilot_starts_again_in_the_dive() =>
        Once("m5/wasser", 25, r => r.Reload(), Until("m6") with { Limit = 900 }, r => r.Guest() && r.Pilot!.G.Mode == "dive").Close(output);

    // ---------- The host is gone at once ----------

    [Theory]
    [InlineData(0.05, CastOff.New, Going.Leave)]
    [InlineData(0.2, CastOff.Solo, Going.Leave)]
    [InlineData(1.5, CastOff.Solo, Going.Leave)]
    [InlineData(0.05, CastOff.New, Going.Close)]
    [InlineData(0.2, CastOff.Solo, Going.Close)]
    [InlineData(1.5, CastOff.Solo, Going.Close)]
    [InlineData(0.05, CastOff.New, Going.Silent)]
    [InlineData(0.2, CastOff.Solo, Going.Silent)]
    [InlineData(1.5, CastOff.Solo, Going.Silent)]
    internal void Host_casts_off_and_is_gone(double after, CastOff what, Going how)
    {
        var r = what == CastOff.Solo ? Gather(3, new Player { Storage = Solo("m3/schuerfer") }) : Gather(3);
        var h = r.Host!;
        h.C.Run(() => h.Crew.Lobby.CastOff(what));
        r.Run(after);
        r.Drop(h, how);
        r.Run(45);
        // Otherwise the save game had arrived already.
        if (!r.Here.TrueForAll(c => c.Story.Running))
        {
            r.Must(
                r.Here.TrueForAll(c => !c.Crew.Lobby.Started && !c.Crew.Lobby.Waiting && !c.Story.Running),
                "not back in the lobby: " + string.Join(", ", r.Here.Select(c => $"{c.Crew.Lobby.Started} {c.Crew.Lobby.Waiting} {c.Story.Running}")));
            r.Must(r.Here.Count(c => c.Crew.Host) == 1, "not exactly one host");
            if (r.Fail.Count == 0)
            {
                r.SetSail();
                r.Run(20);
                r.Must(r.Here.TrueForAll(c => c.Crew.Members.Count == 2 && c.Story.Running), "casting off again does not work");
            }
        }
        r.Close(output);
    }

    [Fact]
    public void Computer_of_the_host_sleeps_for_15_s() =>
        Once("m1/anflug", 6, r => r.Freeze(r.Host!, 15), Until("m1/station"), r => r.Guest() && r.Flying()).Close(output);

    // ---------- Slow and cut lines ----------

    /// <summary>One line needs 3 s for each recording: in the quiet scenes all hear the sentences at the same time nevertheless.</summary>
    [Theory]
    [InlineData("m1/signal", "m1/bericht", new[] { "m1_08", "m1_09" })]
    [InlineData("m5/wasser", "m6", new[] { "m5_12", "m5_13", "m5_14", "m5_15", "m5_16", "m5_17", "m5_18" })]
    public void Quiet_scene_with_a_slow_line(string from, string until, string[] ids)
    {
        var o = new RoundOptions { From = from, Until = until, Limit = 900, Crew = People(3), SlowVoice = [0, 0, 3] };
        Round.Play(o, judge: r =>
        {
            foreach (var id in ids)
            {
                var starts = r.All.ConvertAll(c => c.Watch.Starts.GetValueOrDefault(id, double.NaN));
                var apart = starts.Max() - starts.Min();
                r.Note($"{id} {apart:F1} s apart");
                r.Must(apart < 1.2, $"{id} does not begin at the same time: {string.Join(' ', starts.Select(x => x.ToString("F1")))}");
            }
        }).Close(output);
    }

    /// <summary>Any later and the line would be cut beyond the end of the cruise; then everybody flies to the end on their own.</summary>
    [Theory]
    [InlineData(3.5)]
    [InlineData(5)]
    [InlineData(6)]
    public void Cruise_with_late_ground_for_two_and_the_pilot_cut_off(double after)
    {
        var end = new double?[3];
        double? go = null;
        var hit = false;
        double[]? seen = null;
        var o = new RoundOptions { From = "m5/anflug", Until = "m5/kapsel", Crew = People(3), SlowGround = [0, 8, 8] };
        Round.Play(o, r => r.Trouble = true, r =>
        {
            if (hit)
            {
                foreach (var c in r.All) end[c.I] = c.G.Mode == "cruise" ? null : end[c.I] ?? r.T;
                if (seen is null && end.All(t => r.T - t > 2)) seen = [.. end.Select(t => t!.Value)];
                return;
            }
            if (r.Pilot?.G.Mode == "cruise") go ??= r.T;
            if (!(r.T > go + after)) return;
            hit = true;
            r.Cut(r.Pilot!, 20);
        }, r =>
        {
            r.Must(hit && seen is not null, "the case did not come up");
            if (seen is null) return;
            r.Note("the cruise ends at " + string.Join(' ', seen.Select(t => t.ToString("F1"))));
            r.Must(seen.Max() - seen.Min() < 2, $"the cruise ends {seen.Max() - seen.Min():F1} s apart");
        }).Close(output);
    }

    [Fact]
    public void All_lines_cut_for_60_s_and_the_host_sleeps() => Once("m1/station", 10, r =>
    {
        foreach (var c in r.Here) r.Cut(c, 60);
        r.Freeze(r.Host!, 60);
    }, Until("m2")).Close(output);

    /// <summary>
    /// The relay was started again: all lose their line at the same time and come back one after the other; for the first one the room is empty for a moment.
    /// </summary>
    [Theory]
    [InlineData("m1/station", "m2")]
    [InlineData("m2/anflug", "m3")]
    [InlineData("m2/wolken", "m3")]
    public void Relay_away_for_9_s(string at, string until) => Once(at, 10, r =>
    {
        var heard = new List<string>();
        var (host, seat) = (r.Host!, r.Host!.Crew.Session.Roster.Pilot);
        for (var i = 0; i < r.Here.Count; i++)
        {
            var c = r.Here[i];
            c.C.Told += e =>
            {
                if (e.Kind is "lost" or "back" or "join" or "host") heard.Add($"{c.I}:{e.Kind}");
            };
            r.Cut(c, 9 + 1.2 * ((i + 2) % 3));
        }
        r.Plan.Add((r.T + 25, () =>
        {
            r.Must(heard.Count == 0, "reports: " + string.Join(' ', heard));
            r.Must(r.Host == host && host.Crew.Session.Roster.Pilot == seat, $"host {r.Host?.I}, seat {r.Host?.Crew.Session.Roster.Pilot} instead of {seat}");
            r.Must(r.Here.TrueForAll(c => c.Crew.Members.All(m => !m.Lost)), "somebody still counts as lost");
        }));
    }, Until(until)).Close(output);
}
