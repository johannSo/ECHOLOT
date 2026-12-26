using Echolot.Core.Crew;
using Xunit.Abstractions;

namespace Echolot.Tests.Crew;

/// <summary>
/// The suite "tor" of tests/crewsim.mjs, the gate of CREW.md 14.2: two cast off, the third joins on the way, later the host goes and comes back as a member.
/// </summary>
[Trait("Suite", "tor")]
[Trait("Category", "Long")]
public sealed class GateSuiteTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(Going.Leave)]
    [InlineData(Going.Silent)]
    internal void Third_joins_and_the_host_goes_and_comes_back(Going how)
    {
        var came = false;
        Mate? was = null;
        Round.Play(new RoundOptions { Until = "m2" }, r => r.Trouble = true, r =>
        {
            if (!came && r.Stage == "m0/schub" && r.T - r.Since > 4)
            {
                came = true;
                r.Note("the third joins");
                r.Late(new Player { Who = Who.Kim, Name = Table.Names[2] });
            }
            if (!came || was is not null || r.Stage != "m1/station" || r.T - r.Since <= 25) return;
            was = r.Host!;
            r.Note($"the host {was.Describe()} goes");
            r.Drop(was, how);
            r.Back(was, 30);
        }, r =>
        {
            r.Must(came && was is not null, "nobody joined or the host did not change");
            r.Must(r.Here.Count == 3, $"{r.Here.Count} instead of 3 at the end");
            var hosts = r.Here.FindAll(c => c.Crew.Host);
            r.Must(hosts.Count == 1 && hosts[0].C.Storage != was?.C.Storage, "host at the end: " + string.Join(' ', hosts.Select(c => c.I)));
        }).Close(output);
    }
}
