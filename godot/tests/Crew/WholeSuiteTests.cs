using Echolot.Core.Crew;
using Xunit.Abstractions;
using static Echolot.Tests.Crew.Suites;

namespace Echolot.Tests.Crew;

// Whole journeys of tests/crewsim.mjs, one class for each number of players, because classes run side by side.

/// <summary>
/// The suite "story": from the start to free exploring with both ends. Everybody hears the lines meant for them, each once, and none is cut off.
/// </summary>
public abstract class StorySuite(ITestOutputHelper output)
{
    protected abstract int N { get; }

    [Theory]
    [InlineData("answer")]
    [InlineData("listen")]
    public void Whole_story(string choice) => Round.Play(new RoundOptions { Choice = choice, Crew = People(N) }, judge: r =>
    {
        r.Voices(choice);
        r.Uncut();
    }).Close(output);
}

[Trait("Suite", "story")]
[Trait("Category", "Long")]
public sealed class StorySuiteTwoTests(ITestOutputHelper output) : StorySuite(output)
{
    protected override int N => 2;
}

[Trait("Suite", "story")]
[Trait("Category", "Long")]
public sealed class StorySuiteThreeTests(ITestOutputHelper output) : StorySuite(output)
{
    protected override int N => 3;
}

[Trait("Suite", "story")]
[Trait("Category", "Long")]
public sealed class StorySuiteFourTests(ITestOutputHelper output) : StorySuite(output)
{
    protected override int N => 4;
}

/// <summary>The suite "idle": nobody is without something to do for long (CREW.md 13.4), also if one of the crew does not play along.</summary>
public abstract class IdleSuite(ITestOutputHelper output)
{
    protected abstract int N { get; }

    [Fact]
    public void All_play() => Play(new RoundOptions { Idle = true });

    [Fact]
    public void One_touches_nothing() => Play(Last(Style.Faul));

    [Fact]
    public void One_only_watches() => Play(Last(Style.Stumm));

    [Fact]
    public void One_wanders_about() => Play(Last(Style.Wanderer));

    private RoundOptions Last(Style style) => new() { Style = [.. Enumerable.Repeat(Style.Normal, N - 1), style] };

    private protected void Play(RoundOptions o)
    {
        var r = Round.Play(o with { Crew = People(N) });
        output.WriteLine(r.Report());
        // If one does not play along, the others wait longer, but never for more than 40 s.
        if (!o.Idle)
            foreach (var c in r.All.Where(c => c.Player.Style == Style.Normal))
                foreach (var x in c.Idle.Top) r.Must(x.Length <= 40, $"{c.Describe()} waits {x.Length:F1} s from {x.At} on ({x.T:F1} s) [{x.How}]");
        r.Close(output);
    }
}

[Trait("Suite", "idle")]
[Trait("Category", "Long")]
public sealed class IdleSuiteTwoTests(ITestOutputHelper output) : IdleSuite(output)
{
    protected override int N => 2;
}

[Trait("Suite", "idle")]
[Trait("Category", "Long")]
public sealed class IdleSuiteThreeTests(ITestOutputHelper output) : IdleSuite(output)
{
    protected override int N => 3;

    [Fact]
    public void Only_one_plays() => Play(new RoundOptions { Style = [Style.Faul, Style.Normal, Style.Faul] });
}

[Trait("Suite", "idle")]
[Trait("Category", "Long")]
public sealed class IdleSuiteFourTests(ITestOutputHelper output) : IdleSuite(output)
{
    protected override int N => 4;

    [Fact]
    public void Only_one_plays() => Play(new RoundOptions { Style = [Style.Faul, Style.Normal, Style.Faul, Style.Faul] });
}

/// <summary>The suite "who": every crew with Mika and both ends; nobody hears a line about somebody who is not on board.</summary>
public abstract class WhoSuite(ITestOutputHelper output)
{
    protected void Play(string choice, params Who[] others) =>
        Round.Play(new RoundOptions { Choice = choice, Crew = [Who.Mika, .. others] }, judge: r => r.Voices(choice)).Close(output);
}

[Trait("Suite", "who")]
[Trait("Category", "Long")]
public sealed class WhoSuiteTwoTests(ITestOutputHelper output) : WhoSuite(output)
{
    [Theory]
    [InlineData("answer", Who.Robin)]
    [InlineData("listen", Who.Robin)]
    [InlineData("answer", Who.Kim)]
    [InlineData("listen", Who.Kim)]
    [InlineData("answer", Who.Sascha)]
    [InlineData("listen", Who.Sascha)]
    public void Mika_and(string choice, Who other) => Play(choice, other);
}

[Trait("Suite", "who")]
[Trait("Category", "Long")]
public sealed class WhoSuiteThreeTests(ITestOutputHelper output) : WhoSuite(output)
{
    [Theory]
    [InlineData("answer", Who.Robin, Who.Kim)]
    [InlineData("listen", Who.Robin, Who.Kim)]
    [InlineData("answer", Who.Robin, Who.Sascha)]
    [InlineData("listen", Who.Robin, Who.Sascha)]
    [InlineData("answer", Who.Kim, Who.Sascha)]
    [InlineData("listen", Who.Kim, Who.Sascha)]
    public void Mika_and(string choice, Who one, Who other) => Play(choice, one, other);
}

[Trait("Suite", "who")]
[Trait("Category", "Long")]
public sealed class WhoSuiteFourTests(ITestOutputHelper output) : WhoSuite(output)
{
    [Theory]
    [InlineData("answer")]
    [InlineData("listen")]
    public void All(string choice) => Play(choice, Who.Robin, Who.Kim, Who.Sascha);
}
