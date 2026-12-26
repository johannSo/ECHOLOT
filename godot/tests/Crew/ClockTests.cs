using Echolot.Core.Crew;
using Echolot.Core.Maths;

namespace Echolot.Tests.Crew;

public class ClockTests
{
    /// <summary>"Uhr bei 120 ± 80 ms" in tests/crewunit.mjs, with the same random numbers.</summary>
    [Fact]
    public void Clock_AgreesOverASlowLine()
    {
        var random = new Rng(71);
        var all = new List<double>();
        for (var k = 0; k < 200; k++)
        {
            double worst = 0;
            Clock host = new(), guest = new();
            host.Lead();
            host.Update(100 + random.Next() * 500);
            guest.Update(random.Next() * 50);
            var line = new List<(double T, ClockPair? Question, ClockPair? Answer)>();
            double Lag() => 0.12 + (random.Next() * 2 - 1) * 0.08;
            ClockPair? question = null, answer = null;
            double t = 0;
            for (var i = 0; t < 60; t += 0.02, i++)
            {
                host.Update(0.02);
                guest.Update(0.02 * (1 + 2e-5));
                foreach (var w in line.Where(x => x.T <= t))
                {
                    if (w.Question is { } q)
                    {
                        if (question is null || q.N >= question.Value.N) question = q;
                        host.Asked(1, question!.Value);
                    }
                    else answer = w.Answer;
                }
                line.RemoveAll(w => w.T <= t);
                if (i % 5 == 0)
                {
                    line.Add((t + Lag(), guest.Ask(), null));
                    line.Add((t + Lag(), null, host.Answers()[1]));
                }
                if (answer is not null) guest.Heard(answer);
                if (t > 20) worst = Math.Max(worst, Math.Abs(host.Now() - guest.Now()));
            }
            all.Add(worst);
        }
        all.Sort();
        Assert.True(all[195] < 0.04, $"98 of 100 runs: {all[195] * 1000:F0} ms");
        Assert.True(all[^1] < 0.08, $"worst: {all[^1] * 1000:F0} ms");
    }

    /// <summary>"Schlaf des Rechners: die Uhr läuft nie zurück" in tests/crewunit.mjs.</summary>
    [Fact]
    public void Clock_NeverRunsBackAfterSleep()
    {
        var wall = 1e12;
        Clock host = new(null, () => wall), guest = new(null, () => wall);
        void Run(double seconds)
        {
            const double dt = 0.02;
            for (double t = 0; t < seconds; t += dt)
            {
                wall += dt * 1000;
                host.Update(dt);
                guest.Update(dt);
            }
        }
        host.Lead();
        Run(5);
        double before = host.Now(), guestBefore = guest.Now();
        // Asleep for 15 s: the time of the game stands still, the time of day does not.
        wall += 15000;
        Run(0.1);
        Assert.InRange(host.Now() - before, 15, 15.2);
        Assert.InRange(guest.Now() - guestBefore, 0.05, 0.15);
        var then = host.Now();
        wall -= 3600e3;
        Run(0.1);
        Assert.True(host.Now() >= then, "The clock was set back and time falls");
        wall += 86400e3;
        Run(0.1);
        Assert.True(host.Now() - then <= 1, "The clock was set forward by a day and time jumps");
    }

    /// <summary>"offene Uhrfrage beim Hostwechsel" in tests/crewunit.mjs.</summary>
    [Fact]
    public void Clock_ForgetsTheOpenQuestionWhenTheHostChanges()
    {
        Clock a = new(), b = new();
        a.Lead();
        a.Update(50);
        b.Update(5);
        for (var i = 0; i < 100; i++)
        {
            a.Update(0.1);
            b.Update(0.1);
            a.Asked(1, b.Ask());
            b.Heard(a.Answers()[1]);
        }
        var before = b.Now();
        var question = b.Ask();
        b.Reset();
        a.Reset();
        for (var i = 0; i < 14; i++)
        {
            a.Update(0.1);
            b.Update(0.1);
        }
        a.Lead();
        a.Asked(1, question);
        b.Heard(a.Answers()[1]);
        b.Update(0.1);
        a.Update(0.1);
        Assert.InRange(b.Now() - before - 1.5, -0.05, 0.05);
    }

    [Fact]
    public void Clock_MatchesWeb()
    {
        var run = CrewGolden.Part("clock");
        Clock host = new(), guest = new();
        host.Lead();
        host.Update(run.D("hostStart"));
        guest.Update(run.D("guestStart"));
        // The lines of the recording: a question reaches the host when its answer in the recording says so, so both are replayed as there.
        var random = new Rng(2);
        ClockPair? question = null;
        var line = new List<(double T, ClockPair? Question, ClockPair? Answer)>();
        double t = 0;
        var i = 0;
        foreach (var step in run.Items("steps"))
        {
            if (run.GetProperty("events").TryGetProperty(i.ToString(), out var what))
            {
                if (what.GetString() == "reset")
                {
                    host.Reset();
                    guest.Reset();
                    question = null;
                    line.Clear();
                }
                else host.Lead();
            }
            var dt = random.Next() < 0.01 ? 0.3 : 0.02;
            Assert.Equal(step[0].GetDouble(), dt);
            host.Update(0.02);
            guest.Update(dt);
            ClockPair? asked = null, answer = null;
            foreach (var w in line.Where(x => x.T <= t))
            {
                if (w.Question is { } q)
                {
                    if (question is null || q.N >= question.Value.N) question = q;
                    host.Asked(1, question!.Value);
                }
                else answer = w.Answer;
            }
            line.RemoveAll(w => w.T <= t);
            if (i % 5 == 0)
            {
                asked = guest.Ask();
                line.Add((t + 0.04 + random.Next() * 0.16, asked, null));
                line.Add((t + 0.04 + random.Next() * 0.16, null, host.Answers()[1]));
            }
            if (answer is not null) guest.Heard(answer);
            Assert.Equal(step[1].Pair(), asked);
            Assert.Equal(step[2].Pair(), answer);
            Assert.Equal((step[3].GetDouble(), step[4].GetDouble(), step[5].GetDouble(), step[6].GetDouble()), (host.Now(), guest.Now(), guest.Offset, guest.Local));
            Assert.Equal(step[7].GetBoolean(), guest.Synced);
            i++;
            t += 0.02;
        }
        Assert.Equal(2400, i);
    }
}
