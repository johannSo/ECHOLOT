using System.Text;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story.Coop;

/// <summary>The decision on Triton (CREW.md section 9): with the feet, not with a menu.</summary>
internal static partial class M9
{
    private static async GameTask Decision(CrewCtx c)
    {
        var g = c.G;
        var crew = c.Crew;
        var site = c.Site("triton_feld");
        var knocker = Knocker(c);
        var ice = ClearIce(c);
        site.Api("mood", "silent");
        await c.OnFoot("triton_feld");
        double waited = 0;
        await c.Until(() => site.Site is not null || c.Fast || (waited += c.S.Dt) > 10);
        await c.Go("go_klopfer", "triton_feld", knocker, 6, Loc.L("Zum Klopfer gehen", "Walk to the knocker"), Loc.L("Klopfer", "Knocker"));
        await c.Spoken();
        _ = c.Talk("m9_08");
        // The circles lie there as soon as LOT speaks of them; it counts only 5 s after the line.
        var from = await c.Stamp("ab", c.S.Radio.Length("m9_08") + 5);

        LightRing[] rings = c.Fast ? [] : [new LightRing(g, knocker, Ring, new DVec3(1, 0.42, 0.1), 1), new LightRing(g, ice, Ring, new DVec3(0.25, 0.6, 1), 0.1)];
        c.After(() =>
        {
            foreach (var ring in rings) ring.Dispose();
        });
        await new Vote(c, knocker, ice, rings, from).Run();

        var v = crew.Rec("wahl")?.V ?? [];
        var chosen = v.Length > 0 && v[0] == 1 ? 1 : 0;
        var branch = chosen == 1 ? "listen" : "answer";
        c.S.Flags["branch"] = branch;
        var hands = v.Length > 1 ? (int)Math.Clamp(v[1], 0, 255) : 0;
        foreach (var who in CrewTables.Everybody)
        {
            var hand = (hands >> (2 * (int)who)) & 3;
            if (hand == 0) crew.Book.Hands.Remove(who);
            else crew.Book.Hands[who] = hand == 2 ? "listen" : "answer";
        }
        if (!c.Fast) g.Events.Emit("choice", new IdEvent(branch));
        double fade = 0;
        var fading = c.Bg(c.Until(() =>
        {
            for (var i = 0; i < rings.Length; i++) rings[i].Update(c.S.Dt, i == chosen ? 3 : 0, i == chosen && fade < 2.5);
            return (fade += c.S.Dt) > 5;
        }));
        await c.Spoken();
        if (v.Length > 2 && v[2] == 1) await c.Say("m9_c1");
        await fading;
        c.S.Save("folge");
    }

    /// <summary>
    /// Whoever stands in a circle says what they want: 0 = answer, 1 = listen, −1 = nothing yet. If they agree, that is it after three seconds;
    /// if not, they talk it over, and Mika has the last word.
    /// </summary>
    private sealed class Vote(CrewCtx c, Func<DVec3?> knocker, Func<DVec3?> ice, LightRing[] rings, double from)
    {
        private const string LastWord = "letztes_wort";
        private static readonly string[] Keys = ["ja_answer", "ja_listen"];

        private readonly ICrew _crew = c.Crew;
        private double _since, _due, _gone, _same, _t;
        private int _stood = -2, _bar = -1, _mine = -1, _last = -1, _standing;
        private bool _first = true, _talked;

        public async GameTask Run()
        {
            var interact = c.G.Get<Interact>("interact");
            interact?.Add(new Interactable(LastWord, () => c.G.View.Pos, 1e9, () => Loc.L("So machen wir es", "This is what we do"), () => _crew.Claim("wort", _mine))
            {
                Anywhere = true, Hold = 1.5, Enabled = () => _mine >= 0 && MayEnd && Word()?.Me == true,
            });
            c.Marker("ja", knocker, Loc.L("Antworten", "Answer"));
            c.Marker("nein", ice, Loc.L("Lauschen", "Listen"));
            var show = c.Outdoors(() =>
            {
                c.Goal(new Goal { Kind = "choice" });
                c.Objective(Txt.Live(Text), Txt.Live(Hint));
            });
            try
            {
                await c.Until(() => Step(show));
            }
            finally
            {
                interact?.Remove(LastWord);
                c.Ui?.Prompt("mission", null);
                if (!c.Ended) c.Role(null);
            }
            c.Marker("ja", null);
            c.Marker("nein", null);
            c.Objective();
            c.Goal(new Goal { Kind = "wait" });
        }

        // ---------- Who wants what ----------

        private int Choice(Member m) => CrewCtx.Has(_crew.Claims(Keys[0]), m.Slot) ? 0 : CrewCtx.Has(_crew.Claims(Keys[1]), m.Slot) ? 1 : -1;

        private int Side(Member m) => Inside(m, knocker) ? 0 : Inside(m, ice) ? 1 : -1;

        /// <summary>Whoever touches nothing for 90 s counts as gone here too, otherwise a sleeping Mika would hold up all.</summary>
        private static bool There(Member? m) => m is { Lost: false, Away: false } && !(m.Idle > 90);

        /// <summary>
        /// Whose word is the last: Mika's. If Mika has been gone for 30 s, the first other one who is there speaks. If Mika is there and chooses
        /// nothing for three minutes, they hand over the word until they do stand in a circle.
        /// </summary>
        private Member? Word()
        {
            var mika = _crew.Who(Who.Mika);
            var mute = _t > 180 && mika is not null && Choice(mika) < 0;
            if (There(mika) && !mute) return mika;
            if (_gone <= 30 && !mute) return null;
            // Whoever stands in a circle already goes first: otherwise all would wait for somebody who chooses nothing either.
            Member? other = null;
            foreach (var m in _crew.Active)
            {
                if (m.Who == Who.Mika) continue;
                if (Choice(m) >= 0) return m;
                other ??= m;
            }
            return other;
        }

        private bool Differ => _crew.Rec("uneins") is not null;

        /// <summary>They have had time to talk it over.</summary>
        private bool MayEnd => _crew.Rec("uneins") is { } r && _crew.Now() > (r.V.Length > 0 ? r.V[0] : 0);

        // ---------- Every frame ----------

        private bool Step(Action<bool> show)
        {
            var dt = c.S.Dt;
            var now = _crew.Now();
            var at = Side(_crew.My);
            if (at != _stood)
            {
                // From when on standing still counts: whoever has gone in while the circles were lying there after a second and a half (passing
                // through does not count), whoever stood there before only 12 s after LOT's line. Until then a bar fills.
                _stood = at;
                _since = now;
                _due = _first ? from + 12 : Math.Max(from, now + 1.5);
            }
            _first = false;
            for (var i = 0; i < rings.Length; i++) rings[i].Update(dt, _crew.Claims(Keys[i]).Count + (at == i && _mine != i ? 0.7 : 0));
            if (_crew.Rec("wahl") is not null) return true;
            show(false);
            ShowBar(at, now);
            ShowNames();
            if (now < from) return false;
            _t += dt;
            _gone = There(_crew.Who(Who.Mika)) ? 0 : _gone + dt;
            // Nobody has chosen before they have heard LOT to the end.
            var heard = !c.S.Radio.Busy || now > from + 20;
            var wanted = heard && now >= _due ? at : -1;
            if (wanted != _mine)
            {
                if (_mine >= 0) _crew.Unclaim(Keys[_mine]);
                _mine = wanted;
                if (wanted >= 0) _crew.Claim(Keys[wanted]);
            }
            if (Differ && !_talked)
            {
                _talked = true;
                _ = c.Talk("m9_c2");
            }
            return _crew.Host && Decide(dt, now);
        }

        /// <summary>Only the host.</summary>
        private bool Decide(double dt, double now)
        {
            var decider = Word();
            var last = decider is null ? -1 : Choice(decider);
            if (decider is not null && Differ && CrewCtx.Has(_crew.Claims("wort"), decider.Slot) && _crew.Said("wort", decider.Slot) is [0 or 1, ..] said)
            {
                End((int)said[0], false);
                return true;
            }
            bool open = false, one = true, all = true;
            foreach (var m in _crew.Active)
            {
                var x = Choice(m);
                open |= x < 0;
                one &= x < 0 || x == last;
                all &= x == last;
            }
            // Whoever has the last word is always waited for, the others for a minute.
            if (last < 0 || (open && _t < 60))
            {
                _same = 0;
                return false;
            }
            if (one)
            {
                if (_last != last)
                {
                    _last = last;
                    _same = 0;
                }
                if ((_same += dt) >= (Differ ? 0.8 : 3)) End(last, _crew.Active.Count > 1 && all);
            }
            else
            {
                _same = 0;
                if (!Differ) _crew.Settle("uneins", new Rec(_crew.Me, [now + c.S.Radio.Length("m9_c2") + 16]));
            }
            return _crew.Rec("wahl") is not null;
        }

        private void End(int x, bool all)
        {
            // The hands of all, two bits for each person: 1 answer, 2 listen.
            var hands = 0;
            foreach (var m in _crew.Active) if (Choice(m) is >= 0 and var hand) hands |= (hand + 1) << (2 * (int)m.Who);
            _crew.Settle("wahl", new Rec(_crew.Me, [x, hands, all ? 1 : 0]));
        }

        // ---------- Display ----------

        private void ShowBar(int at, double now)
        {
            var step = at < 0 || _mine == at ? -1 : (int)MathX.Round(40 * Math.Min(0.97, (now - _since) / Math.Max(0.1, _due - _since)));
            if (step == _bar) return;
            _bar = step;
            if (step < 0) c.Ui?.Prompt("mission", null);
            else c.Ui?.Prompt("mission", at == 1 ? Loc.L("Lauschen", "Listen") : Loc.L("Antworten", "Answer"), new PromptOpts(null, step / 40.0));
        }

        /// <summary>Who stands where: that is what they talk about.</summary>
        private void ShowNames()
        {
            var standing = 0;
            foreach (var m in _crew.Active) if (Shown(m) is >= 0 and var side) standing |= (side + 1 + 2 * (int)m.Who) << (4 * m.Slot);
            if (_crew.N < 2 || standing == _standing) return;
            _standing = standing;
            var line = new StringBuilder();
            if (Names(0) is { Length: > 0 } answer) line.Append(Loc.L($"Antworten: {answer}", $"Answer: {answer}"));
            if (Names(1) is { Length: > 0 } listen) line.Append(line.Length > 0 ? "   ·   " : "").Append(Loc.L($"Lauschen: {listen}", $"Listen: {listen}"));
            c.Role(line.Length > 0 ? line.ToString() : null);

            string Names(int side) => string.Join(", ", _crew.Active.Where(m => Shown(m) == side).Select(m => m.Name));
        }

        private int Shown(Member m) => Choice(m) is >= 0 and var chosen ? chosen : Side(m);

        private string Text()
        {
            var mika = _crew.My.Who == Who.Mika;
            if (_mine < 0 && _stood >= 0)
            {
                return _stood == 1 ? Loc.L("Du stehst bei Lauschen. Bleib stehen, wenn du es ernst meinst.", "You are standing at Listen. Stay there if you mean it.")
                    : Loc.L("Du stehst bei Antworten. Bleib stehen, wenn du es ernst meinst.", "You are standing at Answer. Stay there if you mean it.");
            }
            if (_mine < 0)
            {
                return _t > 180 && mika && c.N > 1
                    ? Loc.L("Die anderen entscheiden jetzt. Du kannst jederzeit dazukommen.", "The others are deciding now. You can join them at any time.")
                    : _t > 120 && mika ? Loc.L("Alle warten auf dich. Es eilt nicht.", "Everyone is waiting for you. There's no hurry.")
                    : _t > 60 && !mika ? Loc.L("Die anderen entscheiden gerade. Du kannst jederzeit dazukommen.", "The others are deciding. You can join them at any time.")
                    : Loc.L("Der Klopfer ist bereit.", "The knocker is ready.");
            }
            foreach (var m in _crew.Active)
            {
                if (Choice(m) >= 0) continue;
                return _mine == 0 ? Loc.L("Du willst antworten. Die anderen überlegen noch.", "You want to answer. The others are still thinking.")
                    : Loc.L("Du willst lauschen. Die anderen überlegen noch.", "You want to listen. The others are still thinking.");
            }
            return Differ ? Loc.L("Ihr seid euch nicht einig", "You don't agree")
                : _mine == 0 ? Loc.L("Ihr wollt antworten", "You want to answer")
                : Loc.L("Ihr wollt lauschen", "You want to listen");
        }

        private string? Hint()
        {
            if (_mine < 0)
            {
                return Loc.L("Antworten: zum Klopfer stellen   ·   Lauschen: hinaus auf das klare Eis",
                    "Answer: stand by the knocker   ·   Listen: go out onto the clear ice");
            }
            if (!Differ) return null;
            var decider = Word();
            if (decider?.Me == true)
            {
                return MayEnd ? Loc.L("F  halten: So machen wir es", "F  hold: this is what we do")
                    : Loc.L("Redet darüber. Das letzte Wort hast du.", "Talk it over. You have the last word.");
            }
            return decider is null || decider.Who == Who.Mika ? Loc.L("Redet darüber. Das letzte Wort hat Mika.", "Talk it over. Mika has the last word.")
                : Loc.L($"Redet darüber. Das letzte Wort hat {decider.Name}.", $"Talk it over. {decider.Name} has the last word.");
        }
    }
}
