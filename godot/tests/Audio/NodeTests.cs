using System.Text.Json;
using Echolot.Core.Audio;
using Xunit.Abstractions;

namespace Echolot.Tests.Audio;

/// <summary>Every building block of the mixer against the same block of the real WebAudio (goldens/webaudio.json.gz).</summary>
public class NodeTests(ITestOutputHelper output)
{
    private readonly float[] _a = new float[Dsp.Block], _b = new float[Dsp.Block];

    [Fact]
    public void Biquad_MatchesWebAudio()
    {
        var data = AudioGolden.Nodes.Value.GetProperty("filters");
        var hz = data.Items("hz").Select(x => x.GetDouble()).ToArray();
        double worstDb = 0, worst = 0;
        foreach (var f in data.Items("fixed"))
        {
            var kind = Enum.Parse<FilterKind>(f.S("type"), true);
            var name = $"{f.S("type")} {f.D("hz")} Hz";
            var c = BiquadCoefficients.Of(kind, f.D("hz"), f.D("q"), f.D("gain"));
            var i = 0;
            foreach (var m in f.Items("mag"))
            {
                var db = 20 * Math.Log10(c.Magnitude(hz[i]) / m.GetDouble());
                worstDb = Math.Max(worstDb, Math.Abs(db));
                Assert.True(Math.Abs(db) < 0.1, $"{name} at {hz[i]} Hz: {db:0.000} dB off");
                i++;
            }
            var filter = new Biquad(kind, new Param(f.D("hz")), f.D("q"), new Param(f.D("gain")));
            var x = AudioGolden.Noise(2048, 5);
            for (var at = 0; at < x.Length; at += Dsp.Block) filter.Process(x.AsSpan(at, Dsp.Block), default, at, _a, _b);
            worst = Math.Max(worst, AudioGolden.Compare(f.GetProperty("out").Floats(), x, 1, f.D("hz") < 50 ? 1e-4 : 2e-5, name)); // see below
        }
        // Chromium keeps the last outputs as 32-bit floats, which is audible in the numbers of a filter at 20 Hz; ours are doubles.
        output.WriteLine($"response at most {worstDb:0.00000} dB off, samples at most {worst:0.0e0}");
    }

    [Fact]
    public void Biquad_MovesLikeWebAudio()
    {
        var data = AudioGolden.Nodes.Value.GetProperty("filters").GetProperty("moving");
        var step = data.GetProperty("step").GetInt32();
        var cut = new Param(20000);
        cut.Approach(620, 0.02, 0.05, 0);
        var dip = new Param(0);
        dip.Approach(-6, 0.02, 0.05, 0);
        float[] Through(Biquad filter)
        {
            var x = AudioGolden.Noise(9600, 5);
            for (var at = 0; at < x.Length; at += Dsp.Block) filter.Process(x.AsSpan(at, Dsp.Block), default, at, _a, _b);
            return x;
        }
        var low = AudioGolden.Compare(data.GetProperty("lowpass").Floats(), Through(new Biquad(FilterKind.Lowpass, cut, 0.5)), step, 1e-4, "lowpass");
        var peak = AudioGolden.Compare(data.GetProperty("peaking").Floats(), Through(new Biquad(FilterKind.Peaking, new Param(1500), 0.55, dip)), step, 1e-4, "peaking");
        output.WriteLine($"lowpass {low:0.0e0}, peaking {peak:0.0e0}");
    }

    /// <summary>The frequency begins to move while nothing goes through the filter.</summary>
    [Fact]
    public void Biquad_MovesInSilence()
    {
        foreach (var c in AudioGolden.Nodes.Value.GetProperty("filters").Items("later"))
        {
            var cut = new Param(c.D("from"));
            cut.Approach(c.D("to"), 0.02, c.D("constant"), 0);
            var filter = new Biquad(c.GetProperty("type").GetString() == "lowpass" ? FilterKind.Lowpass : FilterKind.Highpass, cut, 0.5);
            var start = (int)Math.Round(c.D("at") * Dsp.Rate);
            var all = new float[9600];
            AudioGolden.Noise(2000, 5).CopyTo(all, start);
            for (var at = 0; at < all.Length; at += Dsp.Block)
            {
                var bus = new Bus { Silent = at + Dsp.Block <= start || at >= start + 2000 };
                all.AsSpan(at, Dsp.Block).CopyTo(bus.Left);
                filter.Process(bus, at, _a, _b);
                bus.Left.AsSpan(0, Dsp.Block).CopyTo(all.AsSpan(at));
            }
            var worst = AudioGolden.Compare(c.GetProperty("out").Floats(), all.AsSpan(start, 1900), c.GetProperty("step").GetInt32(), 1e-4, c.GetRawText()[..60]);
            output.WriteLine($"{worst:0.0e0}");
        }
    }

    private static void Automate(Param p, JsonElement steps, long now)
    {
        foreach (var s in steps.EnumerateArray())
        {
            double A(int i) => s[i].GetDouble();
            switch (s[0].GetString())
            {
                case "value": p.SetAt(A(1), 0, now); break;
                case "cancelScheduledValues": p.Cancel(A(1), now); break;
                case "setValueAtTime": p.SetAt(A(1), A(2), now); break;
                case "linearRampToValueAtTime": p.LinearTo(A(1), A(2), now); break;
                case "setTargetAtTime": p.Approach(A(1), A(2), A(3), now); break;
                case "curve": p.Follow(AudioEngine.FadeIn, A(1), A(2), now); break;
                default: throw new ArgumentException(s[0].GetString());
            }
        }
    }

    [Fact]
    public void Param_MatchesWebAudio()
    {
        var data = AudioGolden.Nodes.Value.GetProperty("automation");
        var step = data.GetProperty("step").GetInt32();
        foreach (var c in data.GetProperty("cases").EnumerateObject())
        {
            var p = new Param(1);
            var x = new float[4800 + Dsp.Block];
            for (var at = 0; at < 4800; at += Dsp.Block)
            {
                foreach (var part in c.Value.Items("parts")) if ((long)Math.Round(part.D("at") * Dsp.Rate) == at) Automate(p, part.GetProperty("do"), at);
                if (p.Fill(at, x.AsSpan(at, Dsp.Block)) is { } still) x.AsSpan(at, Dsp.Block).Fill(still);
            }
            // Where an approach begins in the middle of another one, Chromium starts from the value one sample earlier.
            output.WriteLine($"{c.Name,-15} {AudioGolden.Compare(c.Value.GetProperty("out").Floats(), x, step, 1e-4, c.Name):0.0e0}");
        }
    }

    [Fact]
    public void Param_LosesNothingWhileNobodyAsks()
    {
        Param Make()
        {
            var p = new Param(0);
            p.SetAt(0, 0.01, 0);
            p.LinearTo(0.8, 0.07, 0);
            p.Approach(0.2, 0.1, 0.05, 0);
            return p;
        }
        Param often = Make(), seldom = Make();
        for (var i = 0; i <= 9600; i += Dsp.Block) often.At(i);
        Assert.Equal(often.At(9600), seldom.At(9600), 1e-12);
    }

    [Fact]
    public void Panner_MatchesWebAudio()
    {
        var data = AudioGolden.Nodes.Value.GetProperty("panner");
        var left = new float[Dsp.Block];
        var right = new float[Dsp.Block];
        left.AsSpan().Fill(0.8f);
        right.AsSpan().Fill(-0.3f);
        foreach (var row in data.Items("rows"))
        {
            var bus = new Bus();
            Panner.Add(bus, left, row[0].GetInt32() == 1 ? default : right, new Param(row[1].GetDouble()), 0, _a);
            Assert.Equal(row[2].GetDouble(), bus.Left[5], 1e-6);
            Assert.Equal(row[3].GetDouble(), bus.Right[5], 1e-6);
        }
        var moving = data.GetProperty("moving");
        var pan = new Param(-0.8);
        pan.Approach(0.9, 0.01, 0.02, 0);
        left.AsSpan().Fill(1);
        var l = new List<float>();
        var r = new List<float>();
        for (var at = 0; at < 4800; at += Dsp.Block)
        {
            var bus = new Bus();
            Panner.Add(bus, left, default, pan, at, _a);
            l.AddRange(bus.Left);
            r.AddRange(bus.Right);
        }
        AudioGolden.Compare(moving.GetProperty("left").Floats(), l.ToArray(), 11, 2e-5, "left");
        AudioGolden.Compare(moving.GetProperty("right").Floats(), r.ToArray(), 11, 2e-5, "right");
    }

    [Fact]
    public void Source_MatchesWebAudio()
    {
        var data = AudioGolden.Nodes.Value.GetProperty("sources");
        var clip = AudioGolden.Sound(data.GetProperty("sound"));
        foreach (var c in data.GetProperty("cases").EnumerateObject())
        {
            var d = c.Value;
            double Get(string key, double otherwise) => d.TryGetProperty(key, out var v) ? v.GetDouble() : otherwise;
            var bus = new Bus();
            var rate = new Param(Get("rate", 1));
            if (d.TryGetProperty("target", out var target)) rate.Approach(target[0].GetDouble(), target[1].GetDouble(), target[2].GetDouble(), 0);
            var loops = d.TryGetProperty("loop", out var loop);
            var player = new Player(new ClipSource(clip, loops ? loop[0].GetDouble() : 0, loops ? loop[1].GetDouble() : 0), bus)
            {
                Start = Get("at", 0), Offset = Get("offset", 0), Rate = rate, Stop = Get("stop", double.PositiveInfinity),
            };
            var expected = d.GetProperty("out").Floats();
            var x = new float[(expected.Length + Dsp.Block - 1) / Dsp.Block * Dsp.Block];
            var work = new PlayerScratch();
            for (var at = 0; at < x.Length; at += Dsp.Block)
            {
                bus.Clear();
                player.Render(at, work);
                bus.Left.CopyTo(x, at);
                Assert.Equal(bus.Left, bus.Right);
            }
            output.WriteLine($"{c.Name,-15} {AudioGolden.Compare(expected, x, 1, 5e-5, c.Name):0.0e0}");
            Assert.Equal(!loops, player.Ended);
        }
    }

    [Fact]
    public void Limiter_MatchesWebAudio()
    {
        var data = AudioGolden.Nodes.Value.GetProperty("limiter");
        var levels = data.Items("levels").Select(x => x.GetDouble()).ToArray();
        var n = levels.Length * 4800;
        float[] left = AudioGolden.Noise(n, 21), right = AudioGolden.Noise(n, 22);
        for (var i = 0; i < n; i++)
        {
            var tone = 0.6 * Math.Sin(2 * Math.PI * 110 * i / Dsp.Rate);
            left[i] = (float)(levels[i / 4800] * (tone + 0.4 * left[i]));
            right[i] = (float)(levels[i / 4800] * (tone + 0.4 * right[i]));
        }
        foreach (var (key, only) in (ReadOnlySpan<(string, bool)>)[("compressed", true), ("out", false)])
        {
            var limiter = new Limiter { CompressorOnly = only };
            float[][] x = [new float[n], new float[n]];
            for (var at = 0; at < n; at += Dsp.Block)
            {
                var bus = new Bus();
                left.AsSpan(at, Dsp.Block).CopyTo(bus.Left);
                right.AsSpan(at, Dsp.Block).CopyTo(bus.Right);
                limiter.Process(bus);
                bus.Left.CopyTo(x[0], at);
                bus.Right.CopyTo(x[1], at);
            }
            for (var ch = 0; ch < 2; ch++) output.WriteLine($"{key} {ch}: {AudioGolden.Compare(data.GetProperty(key)[ch].Floats(), x[ch], 13, 1e-3, key):0.0e0}");
        }
        foreach (var row in data.Items("shape")) Assert.Equal(row[1].GetDouble(), new Limiter().Shape((float)row[0].GetDouble()), 1e-6);
    }

    [Theory]
    [InlineData(SpaceId.Cabin)]
    [InlineData(SpaceId.Helmet)]
    [InlineData(SpaceId.Water)]
    [InlineData(SpaceId.Open)]
    [InlineData(SpaceId.Cave)]
    public void Rooms_MatchWebAudio(SpaceId id)
    {
        var data = AudioGolden.Nodes.Value.GetProperty("rooms").GetProperty(id.ToString().ToLowerInvariant());
        var step = data.GetProperty("step").GetInt32();
        var (left, right) = Spaces.Impulse(id);
        Assert.Equal(data.GetProperty("length").GetInt32(), left.Length);
        AudioGolden.Compare(data.GetProperty("impulse")[0].Floats(), left, step, 1e-6, "impulse left");
        AudioGolden.Compare(data.GetProperty("impulse")[1].Floats(), right, step, 1e-6, "impulse right");

        // 0.1 s of noise from 1 ms on, then only the room
        var convolver = new Convolver(Spaces.Longest);
        convolver.Load(Spaces.Answer(id));
        float[] inLeft = AudioGolden.Noise(4800, 31), inRight = AudioGolden.Noise(4800, 32);
        var n = data.GetProperty("out")[0].Floats().Length * step + Dsp.Block;
        float[][] x = [new float[n], new float[n]];
        for (var at = 0; at + Dsp.Block <= n; at += Dsp.Block)
        {
            var bus = new Bus();
            for (var i = 0; i < Dsp.Block; i++)
            {
                var from = at + i - 48;
                if (from is < 0 or >= 4800) continue;
                (bus.Left[i], bus.Right[i], bus.Silent) = (inLeft[from], inRight[from], false);
            }
            convolver.Process(bus);
            bus.Left.CopyTo(x[0], at);
            bus.Right.CopyTo(x[1], at);
        }
        for (var ch = 0; ch < 2; ch++) output.WriteLine($"{id} {ch}: {AudioGolden.Compare(data.GetProperty("out")[ch].Floats(), x[ch], step, 1e-4, "room"):0.0e0}");
    }
}
