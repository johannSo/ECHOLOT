using System.Text.Json;
using Echolot.Core.Audio;
using Echolot.Core.Maths;
using Xunit.Abstractions;

namespace Echolot.Tests.Audio;

/// <summary>
/// Counterpart of tests/audio_check.ts: the real sound direction plays the scenes to the real engine with the real recordings, and
/// what comes out is measured. It is heard by nobody here: this finds what is too loud, too quiet or broken, not what sounds wrong.
/// </summary>
public class LoudnessTests(ITestOutputHelper output)
{
    /// <summary>Limits of the plan.</summary>
    private const double Tolerance = 1, HighestPeak = -1;

    private sealed record Sounds(float[][] Sum, MixerTaps Taps, List<double> Ticks, List<string> Track, List<string> Warnings);

    private static Sounds Render(string scene)
    {
        // The browser version shares one generator between game, sound direction and engine; here everybody has its own.
        var warnings = new List<string>();
        AudioEngine engine = null!;
        SoundTape tape = null!;
        var track = new List<string>();
        var ticks = new List<double>();
        var steps = SoundTape.Steps(scene);
        var total = (int)Math.Round((steps + 1) * SoundTape.Step * Dsp.Rate);
        total = (total + Dsp.Block - 1) / Dsp.Block * Dsp.Block;
        var taps = new MixerTaps(total);
        var sum = new float[2 * total];
        long at = 0;
        var state = "";

        void RenderTo(long end)
        {
            for (; at < end; at++)
            {
                engine.Mixer!.Render(sum.AsSpan((int)(2 * at * Dsp.Block), 2 * Dsp.Block), taps);
                engine.NoticeEnds();
                tape.G.Tasks.Run();
            }
        }

        void Look()
        {
            if (tape.Sound is not { } sound) return;
            var now = $"{sound.Score.Piece ?? "null"}{(sound.Score.Resting ? " (Ruhe)" : "")}";
            if (now == state) return;
            state = now;
            track.Add($"{(at * Dsp.Block / (double)Dsp.Rate).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} s {now}");
        }

        using (tape = new SoundTape(scene, _ => engine = new AudioEngine(Recordings.Files(), Recordings.Manifest(), new Rng(777), (text, _) => warnings.Add(text)) { Clock = ClockSource.Offline }, new Rng(12345))
        {
            Clock = block =>
            {
                Look();
                RenderTo(block);
            },
            Asked = call =>
            {
                if (call[1].GetString() == "play" && call[2].GetString() == "geiger") ticks.Add(call[3].D("at"));
            },
            Line = id =>
            {
                if (id is not null) _ = engine.Voice(id);
            },
        })
        {
            tape.Play();
            Look();
            RenderTo(total / Dsp.Block);
        }
        var both = new float[][] { new float[total], new float[total] };
        for (var i = 0; i < total; i++) (both[0][i], both[1][i]) = (sum[2 * i], sum[2 * i + 1]);
        return new Sounds(both, taps, ticks, track, warnings);
    }

    public static TheoryData<string> Scenes => [.. SoundTape.Story, .. SoundTape.Action.Where(s => s != "alles")];

    [Theory]
    [Trait("Category", "Slow")]
    [MemberData(nameof(Scenes))]
    public void Loudness_MatchesWeb(string scene)
    {
        var web = Golden.Load("loudness").GetProperty("scenes").GetProperty(scene);
        var got = Render(scene);
        string[] names = ["sum", "music", "sounds", "voice"];
        float[][][] buses = [got.Sum, got.Taps.Music, got.Taps.Sfx, got.Taps.Voice];
        var moments = buses.Select(b => Loudness.Momentary(b)).ToArray();
        var failed = "";
        void Line(string text, bool good)
        {
            output.WriteLine(text + (good ? "" : "   <<<"));
            if (!good) failed += text + "\n";
        }

        for (var i = 0; i < 4; i++) Compare(names[i], web.GetProperty("lufs")[i].GetDouble(), Loudness.Gated(moments[i]));
        var peak = Loudness.TruePeak(got.Sum);
        Line($"peak: web {web.D("truePeak"):0.0} dBTP, port {peak:0.0}", peak <= HighestPeak);
        for (var i = 1; i < 4; i++)
        {
            // The Geiger counter is made of clicks. Chance decides which of its three recordings are played, and with some of them the
            // search finds the beginning of a tick (with 4 of 8 seeds; the one run of the browser version had none of these).
            var clicks = Loudness.Clicks(buses[i][0]).Where(t => i != 2 || !got.Ticks.Any(tick => Math.Abs(t - tick) < 0.003)).ToList();
            Line($"clicks in {names[i]}: {string.Join(" ", clicks.Select(t => t.ToString("0.000")))}", clicks.Count == 0);
        }
        var parts = web.GetProperty("seg").EnumerateObject().ToList();
        for (var k = 0; k < parts.Count; k++)
        {
            var from = (int)Math.Round(Start(parts[k]) * 10);
            var to = k + 1 < parts.Count ? (int)Math.Round(Start(parts[k + 1]) * 10) : moments[0].Length;
            output.WriteLine($"  {parts[k].Name}: " + string.Join("  ", names.Select((n, i) => $"{n} {parts[k].Value[i].GetDouble():0.0} / {Loudness.Gated(moments[i].AsSpan(from, to - from)):0.0}")));
        }
        output.WriteLine("track web  " + string.Join(" | ", web.Items("track").Select(t => t.GetString())));
        output.WriteLine("track port " + string.Join(" | ", got.Track));
        Assert.Empty(got.Warnings);
        Assert.True(failed == "", scene + "\n" + failed);

        void Compare(string what, double want, double have) => Line($"{what}: web {want:0.0} LUFS, port {have:0.0}", Math.Abs(want - have) <= Tolerance + 0.05);
        static double Start(JsonProperty part) => double.Parse(part.Name.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture);
    }
}
