using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story.Coop;

/// <summary>The gust front on Titan with several players.</summary>
internal static partial class M7
{
    private static async GameTask Storm(CrewCtx c, IStorm storm, Func<DVec3?> mast)
    {
        if (c.Eva is not { } eva || c.G.Get<Interact>("interact") is not { } interact) return;
        await c.Go("go_mast", "ligeia", mast, 12, Loc.L("Zurück zum Mast", "Back to the mast"), Loc.L("Mast", "Mast"));
        // Nothing but noise now.
        if (c.Listener is { On: true } listener) listener.Toggle(false);
        await c.Until(() => mast() is not null, 20);
        if (c.Crew.Rec("sturm") is null && mast() is { } foot)
        {
            storm.Begin(foot, Scales.Of(c.N).Storm);
            await new Front(c, storm, eva, interact, mast).Run();
        }
        else
        {
            Finish(storm, mast);
        }
    }

    /// <summary>The mast stands with its ropes, also for whoever has missed the storm.</summary>
    private static void Finish(IStorm storm, Func<DVec3?> mast)
    {
        if (storm.Phase == "aus" && mast() is { } p) storm.Begin(p);
        storm.End();
    }

    /// <summary>
    /// Three anchors before the front arrives: everybody takes the nearest free one. Whoever sets one sets it for all; whether everything
    /// stands, the host says. Once the front is above, one rope after the other creaks: whoever is nearest tightens it, the host counts.
    /// </summary>
    private sealed class Front(CrewCtx c, IStorm storm, IEva eva, Interact interact, Func<DVec3?> mast)
    {
        /// <summary>A loose anchor (after the fall) has its own key.</summary>
        private const string Again = "anker_neu";
        private const string Raise = "mast_auf";
        /// <summary>LOT does it if nobody is outside any more or all are idle, s.</summary>
        private const double Longest = 180;
        /// <summary>Instead of the number of a rope: none creaks; the lines about the ropes do not hold; not known yet.</summary>
        private const int None = -1, Off = -2, Unknown = -3;
        /// <summary>What is marked, besides one bit per anchor: the mast, nothing, I am on board.</summary>
        private const int ShowMast = 8, ShowNothing = 16, ShowExit = 32;

        private static readonly string[] AnchorKeys = ["anker_0", "anker_1", "anker_2"], RopeKeys = ["seil_0", "seil_1", "seil_2"];

        private readonly ICrew _crew = c.Crew;
        private readonly Goal[] _anchors = new Goal[3], _ropes = new Goal[3];
        private readonly Goal _rest = new() { Kind = "wait" };
        private readonly double _seconds = Scales.Of(c.N).Storm;
        private Goal _up = null!;
        private Interactable _raise = null!;
        private Goal? _now;
        private bool _raised, _held, _fell;
        private int _pick = -1, _shown = -1, _clock = -1, _line = Unknown;

        public async GameTask Run()
        {
            var start = _crew.Now();
            Prepare();
            c.Objective(Txt.Live(Text), Txt.Live(Hint));
            try
            {
                await c.Until(() => Step(start));
                Finish(storm, mast);
                c.Ui?.Prompt("mission", null);
                foreach (var key in AnchorKeys) c.Marker(key, null);
                c.Marker("goal", null);
                c.Objective();
                c.Goal(_rest);
            }
            finally
            {
                foreach (var key in AnchorKeys) interact.Remove(key);
                foreach (var key in RopeKeys) interact.Remove(key);
                interact.Remove(Raise);
                if (!c.Ended) c.Role(null);
            }
        }

        private void Prepare()
        {
            for (var n = 0; n < 3; n++)
            {
                var i = n;
                Func<DVec3?> at = () => i < storm.Anchors.Count ? storm.Anchors[i] : null;
                _anchors[i] = new Goal { Kind = "use", Id = AnchorKeys[i], Pos = at, R = 2.4, Close = true };
                _ropes[i] = new Goal { Kind = "use", Id = RopeKeys[i], Pos = at, R = 2.4, Close = true };
                interact.Add(new Interactable(AnchorKeys[i], at, 2.6, () => Loc.L("Anker setzen", "Set the anchor"), () => Set(i))
                {
                    Hold = 0.8, Enabled = () => !eva.Locked && Open(i),
                });
            }
            Func<DVec3?> foot = Foot;
            _up = new Goal { Kind = "use", Id = Raise, Pos = foot, R = 3, Close = true };
            _raise = new Interactable(Raise, foot, 3.4, () => Loc.L("Mast aufrichten", "Raise the mast"), () => _crew.Claim(Raise))
            {
                Hold = 2, Anywhere = true, Enabled = () => !eva.Locked && storm.Fallen && Gone,
            };
            interact.Add(_raise);
            for (var n = 0; n < 3; n++)
            {
                var i = n;
                interact.Add(new Interactable(RopeKeys[i], _ropes[i].Pos!, 2.8, () => Loc.L("Seil nachziehen", "Tighten the rope"), () => _crew.Claim(RopeKeys[i]))
                {
                    Hold = 0.8, Enabled = () => !eva.Locked && Creak == i,
                });
            }
        }

        private DVec3? Foot() => mast() is { } p ? p.AddScaled(p.Normalized(), 0.5) : null;

        private bool Gone => storm.Phase == "vorbei";
        private bool Open(int i) => !storm.Fixed[i] && !storm.Fallen;
        private int Fixed => (storm.Fixed[0] ? 1 : 0) + (storm.Fixed[1] ? 1 : 0) + (storm.Fixed[2] ? 1 : 0);
        /// <summary>The rope that creaks now.</summary>
        private int Creak => storm.Fallen || _raised ? None : _crew.Ropes.Creak ?? None;

        private void Set(int i)
        {
            if (_raised) _crew.Claim(Again, i);
            else if (_crew.Rec(AnchorKeys[i]) is null && !CrewCtx.Has(_crew.Claims(AnchorKeys[i]), _crew.Me)) _crew.Claim(AnchorKeys[i]);
        }

        // ---------- Every frame ----------

        private bool Step(double start)
        {
            // Together it goes faster.
            _raise.Hold = c.N > 1 ? 2.6 / Math.Max(1, _crew.Ropes.Hands) : 2;
            Decide();
            if (Fixed == 3 && !_held && !_fell && !Gone)
            {
                _held = true;
                _ = c.Talk("m7_b2");
            }
            if (storm.Fallen && Gone && !_fell)
            {
                _fell = true;
                _ = c.Talk("m7_b3");
            }
            var creak = Creak;
            if (_crew.Host) Count(creak);
            if (_crew.Host && _crew.Rec("sturm") is null && (storm.Done || _crew.Now() - start > Longest)) _crew.Settle("sturm", new Rec(_crew.Me, []));
            if (c.Due("sturm") is not null) return true;
            if (!eva.Active)
            {
                Leave();
                return false;
            }
            if (_pick < 0 || !Open(_pick)) _pick = Nearest();
            var near = creak == None ? -1 : Turn(storm.Anchors[creak]);
            Tell(creak, near);
            var wanted = storm.Fallen ? Gone ? _up : _rest
                : creak != None && near is 0 or 1 ? _ropes[creak]
                : _pick < 0 ? _crew.Ropes.Goal() ?? _rest : _anchors[_pick];
            if (wanted != _now) c.Goal(_now = wanted);
            ShowMarkers(creak);
            ShowClock();
            return false;
        }

        /// <summary>What the host has decided takes effect here.</summary>
        private void Decide()
        {
            for (var i = 0; i < 3; i++) if (!storm.Fixed[i] && c.Due(AnchorKeys[i]) is not null && !_raised) storm.Set(i);
            if (!_raised && storm.Fallen && Gone && c.Due(Raise) is not null)
            {
                _raised = true;
                storm.Raise();
            }
            if (_raised && storm.Loose is { } loose && c.Due(Again) is not null) storm.Set(loose);
        }

        /// <summary>Only the host: who has tightened a rope.</summary>
        private void Count(int creak)
        {
            for (var i = 0; i < 3; i++)
            {
                var claims = _crew.Claims(RopeKeys[i]);
                if (claims.Count == 0) continue;
                if (creak == i) _crew.Ropes.Tighten(i);
                _crew.Settle(RopeKeys[i], new Rec(claims[0], []));
                _crew.Revoke(RopeKeys[i]);
            }
        }

        /// <summary>I am on board.</summary>
        private void Leave()
        {
            if (_shown == ShowExit) return;
            _shown = ShowExit;
            _now = null;
            foreach (var key in AnchorKeys) c.Marker(key, null);
            c.Marker("goal", null);
            c.Goal(new Goal { Kind = "exit" });
            c.Ui?.Prompt("mission", null);
        }

        /// <summary>The free anchor for me, −1 = none. By rank all spread out.</summary>
        private int Nearest()
        {
            var free = 0;
            for (var i = 0; i < 3; i++) if (Open(i)) free++;
            var nearest = -1;
            var least = 1e9;
            var j = 0;
            for (var i = 0; i < 3; i++)
            {
                if (!Open(i)) continue;
                var d = (i < storm.Anchors.Count ? storm.Anchors[i].DistanceTo(eva.Pos) : 1e8) + (j++ == c.Rank % free ? 0 : 12);
                if (d >= least) continue;
                least = d;
                nearest = i;
            }
            return nearest;
        }

        /// <summary>So many are closer to the rope than I; the two nearest run there. −1 = I am not outside.</summary>
        private int Turn(in DVec3 anchor)
        {
            if (_crew.My.Body is not { } mine) return -1;
            var own = mine.Pos.DistanceTo(anchor);
            var closer = 0;
            var before = true;
            foreach (var m in _crew.Active)
            {
                if (m.Me)
                {
                    before = false;
                    continue;
                }
                if (m.Body is not { } body) continue;
                var d = body.Pos.DistanceTo(anchor);
                if (d < own || (d == own && before)) closer++;
            }
            return closer;
        }

        /// <summary>My line about the ropes. If the mast lies or an anchor is missing, none holds any more.</summary>
        private void Tell(int creak, int near)
        {
            var line = storm.Fallen || Fixed < 3 || Gone ? Off : creak;
            if (c.N < 2 || line == _line) return;
            _line = line;
            c.Role(line == Off ? null
                : creak == None ? _crew.Ropes.Text()
                : near < 2 ? Loc.L("Ein Seil knarrt. Nachziehen, bevor es reißt.", "A rope is creaking. Tighten it before it goes.")
                : Loc.L("Ein Seil knarrt. Die anderen sind näher dran.", "A rope is creaking. The others are closer."));
        }

        // ---------- Display ----------

        private string Text() => storm.Fallen
            ? Gone ? Loc.L("Den Mast aufrichten", "Raise the mast") : Loc.L("Der Mast liegt: warten, bis die Front durch ist", "The mast is down: wait until the front has passed")
            : Fixed < 3 ? Loc.L($"Den Mast verankern: {Fixed} von 3", $"Anchor the mast: {Fixed} of 3")
            : Loc.L("Die Böenfront abwarten", "Wait for the gust front to pass");

        private string? Hint()
        {
            if (!storm.Fallen) return Fixed < 3 ? Loc.L("SHIFT  laufen   ·   F  Anker setzen", "SHIFT  run   ·   F  set the anchor") : _crew.Ropes.Hint();
            if (!Gone) return null;
            return c.N > 1 ? Loc.L("F  halten, zusammen geht es schneller", "F  hold, it goes faster together") : Loc.L("F  zwei Sekunden halten", "F  hold for two seconds");
        }

        private void ShowMarkers(int creak)
        {
            var show = storm.Fallen ? Gone ? ShowMast : ShowNothing : 0;
            if (!storm.Fallen) for (var i = 0; i < 3; i++) if (Open(i) || creak == i) show |= 1 << i;
            if (show == _shown) return;
            _shown = show;
            for (var i = 0; i < 3; i++)
            {
                c.Marker(AnchorKeys[i], Open(i) || creak == i ? _anchors[i].Pos : null, creak == i ? Loc.L("Seil", "Rope") : Loc.L("Anker", "Anchor"), "goal", 1.5);
            }
            c.Marker("goal", show == ShowMast ? Foot : null, Loc.L("Mast", "Mast"));
        }

        private void ShowClock()
        {
            var seconds = storm.Phase == "zieht auf" ? (int)Math.Ceiling(storm.Left) : 0;
            if (seconds == _clock) return;
            _clock = seconds;
            c.Ui?.Prompt("mission", seconds != 0 ? Loc.L($"Böenfront in {seconds} s", $"Gust front in {seconds} s") : null, new PromptOpts(null, 1 - storm.Left / _seconds));
        }
    }
}
