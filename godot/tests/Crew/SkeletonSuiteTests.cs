using System.Reflection;
using System.Text.Json.Nodes;
using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Story;
using Echolot.Core.World;

namespace Echolot.Tests.Crew;

/// <summary>
/// The suite "geruest" of tests/crewsim.mjs: checks without a net. Most of them are in <see cref="CrewStoryTests"/> and have the same trait.
/// </summary>
[Trait("Suite", "geruest")]
public sealed class SkeletonSuiteTests
{
    /// <summary>Every line has a recording in both languages, as long as the list says by which the crew keeps time.</summary>
    [Theory]
    [InlineData("voice", 0)]
    [InlineData("voice-en", 1)]
    public void Recordings_of_all_lines(string folder, int language)
    {
        var path = Path.Combine(Golden.Root, "public", "assets", folder);
        var recordings = JsonNode.Parse(File.ReadAllText(Path.Combine(path, "index.json")))!.AsObject();
        var lengths = WorldData.Read<Dictionary<string, double[]>>("durations.json");
        var wrong = new List<string>();
        foreach (var line in Lines.All.Concat(Lines.OfCrew))
        {
            var id = language == 1 && line.EnVoice is { } voice ? voice : line.Id;
            if (recordings[id] is not { } entry || !File.Exists(Path.Combine(path, (string)entry["file"]!))) wrong.Add($"{id} is missing");
            else if (Math.Abs((double)entry["duration"]! - lengths[line.Id][language]) > 0.15) wrong.Add($"{id}: {entry["duration"]} s instead of {lengths[line.Id][language]} s");
        }
        Assert.Empty(wrong);
    }

    /// <summary>Two games in one process share neither language nor storage.</summary>
    [Fact]
    public void Every_computer_for_itself()
    {
        var hub = new Core.Crew.Net.LoopHub();
        CrewClient Add(int i, Lang lang, string code) => new(i, hub, new ClientOptions { Name = Table.Names[i], Open = true, Lang = lang, Seed = (uint)i + 1, Code = code });
        var (a, b) = (Add(0, Lang.En, "ABCDE"), Add(1, Lang.De, "FGHJK"));
        for (var i = 0; i < 600; i++)
        {
            if (i == 60) a.Run(() => a.Crew.Lobby.CastOff(CastOff.New));
            hub.Tick(Round.Dt);
            a.Step(Round.Dt);
            b.Step(Round.Dt);
        }
        var line = Lines.All[0];
        Assert.Equal((line.Text.En, line.Text.De), (a.Run(() => line.Text.ToString()), b.Run(() => line.Text.ToString())));
        Assert.NotEqual(line.Text.En, line.Text.De);
        Assert.NotNull(a.Storage.Get(CoopSaves.NewestKey));
        Assert.Null(b.Storage.Get(CoopSaves.NewestKey));
    }

    /// <summary>godot/cloud/crew.sh runs the long tests by their suite: without this trait nobody would run them.</summary>
    [Fact]
    public void Every_long_test_belongs_to_a_suite()
    {
        static IEnumerable<string> Traits(MemberInfo member, string name) => member.GetCustomAttributesData()
            .Where(a => a.AttributeType == typeof(TraitAttribute) && (string)a.ConstructorArguments[0].Value! == name).Select(a => (string)a.ConstructorArguments[1].Value!);
        var script = File.ReadAllText(Golden.PathOf("cloud", "crew.sh"));
        var suites = new HashSet<string>();
        foreach (var type in typeof(SkeletonSuiteTests).Assembly.GetTypes())
        {
            foreach (var method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public).Where(m => m.GetCustomAttributes<FactAttribute>().Any()))
            {
                if (type.IsAbstract || !Traits(method, "Category").Concat(Traits(type, "Category")).Contains("Long")) continue;
                var suite = Traits(method, "Suite").Concat(Traits(type, "Suite")).Distinct().ToList();
                Assert.True(suite.Count == 1, $"{type.Name}.{method.Name}: {suite.Count} suites");
                suites.Add(suite[0]);
            }
        }
        Assert.All(suites, s => Assert.Contains($"[{s}]=", script));
    }
}
