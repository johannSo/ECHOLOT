using System.Text;
using System.Text.Json.Nodes;
using Echolot.Core.Crew;
using Echolot.Core.Crew.Net;
using Xunit.Abstractions;
using static Echolot.Tests.Crew.Suites;

namespace Echolot.Tests.Crew;

/// <summary>The suite "wire" of tests/crewsim.mjs: spoiled packets (CREW.md 13.6). More about them in <see cref="CheckTests"/>.</summary>
[Trait("Suite", "wire")]
[Trait("Category", "Long")]
public sealed class WireSuiteTests(ITestOutputHelper output)
{
    private static readonly RoundOptions First = new() { Until = "m2", Crew = People(3) };

    /// <summary>Collects what three players really send up to m2, and sends it 100 000 times through the check with something spoiled.</summary>
    [Fact]
    public void Spoiled_packets()
    {
        var real = new List<JsonObject>();
        var next = 0.0;
        var r = Round.Play(First, each: r =>
        {
            if (r.T < next) return;
            next = r.T + 0.5;
            foreach (var c in r.Here) if (c.Packet() is { Count: > 0 } p) real.Add((JsonObject)p.DeepClone());
        });
        r.Close(output, $"{real.Count} real packets");
        From[] senders = [new(null, false, null, _ => false), new(1, false, 1, _ => true), new(0, true, 1, _ => true)];
        Assert.All(real, p => Assert.True(Check.Packet(p, senders[2]) is not null, "real packet refused: " + JsJson.Write(p)));
        var mk = new RandomPackets(1);
        var (good, refused) = (0, 0);
        for (var n = 0; n < 100_000; n++)
        {
            var p = mk.Next() < 0.04 ? mk.Junk() : mk.Spoil(mk.Pick(real));
            var was = JsJson.Write(p);
            var from = senders[n % 3];
            var q = Check.Packet(p, from);
            Check.Claim(p as JsonObject);
            Check.Hello(p as JsonObject);
            Check.Version(p as JsonObject);
            if (JsJson.Write(p) != was) Assert.Fail("the check changes the packet " + was);
            if (q is null)
            {
                refused++;
                continue;
            }
            good++;
            if (!CheckTests.IsFinite(CrewJson.Of(q))) Assert.Fail("a number without end gets through: " + was);
            if (!from.Host && q is not { R: null, S: null, L: null, Z: null, I: null, Answers: null, Storm: null, Ice: null }) Assert.Fail("part of the host from a member: " + was);
            if (from.Seat is null && q is not { U: null, C: null }) Assert.Fail("ship without the seat: " + was);
        }
        output.WriteLine($"{refused} refused, {good} still valid");
        Assert.True(good > 5000 && refused > 30_000, $"{refused} refused, {good} still valid");
    }

    /// <summary>Somebody without a slot who sends spoiled packets of the host, ten times a second.</summary>
    [Fact]
    public void Stranger_in_the_room()
    {
        ILink? link = null;
        var mk = new RandomPackets(10);
        var (next, sent) = (0.0, 0);
        Round.Play(First, each: r =>
        {
            link ??= r.Hub.Net().Join(r.Code).Value;
            if (r.T < next || r.Host?.Packet() is not { } d) return;
            next = r.T + 0.1;
            var p = (mk.Next() < 0.3 ? d.DeepClone() : mk.Spoil(d)).AsObject();
            if (Encoding.UTF8.GetByteCount(JsJson.Write(p)) >= 4000) return;
            // Nothing stays of what they have sent before.
            link.Set(new JsonObject(link.Peers()[0].Data.Select(x => KeyValuePair.Create(x.Key, (JsonNode?)null))));
            link.Set(p);
            sent++;
        }, judge: r => r.Must(sent > 1000, $"the stranger has sent only {sent} packets")).Close(output, $"{sent} packets of the stranger");
    }
}
