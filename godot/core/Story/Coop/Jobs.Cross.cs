using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Story.Coop;

public static partial class Jobs
{
    /// <summary>
    /// Cross bearing (cross): everybody holds another known body in the middle, and only when all hold at once does the
    /// course stand. The host counts; whoever is still missing after 10 s is not waited for. Twice per cruise (keys
    /// kreuz_1, kreuz_2).
    /// </summary>
    public static IEnumerable<Job> Cross(CrewCtx c, IReadOnlyList<string> ids)
    {
        var bearing = new CrossBearing(c, ids);
        return [.. bearing.Round(1), .. bearing.Round(2)];
    }

    private sealed class CrossBearing(CrewCtx c, IReadOnlyList<string> ids)
    {
        private readonly GameCore g = c.G;
        /// <summary>From when on the next one is offered.</summary>
        private double _next;

        private ICrew Crew => c.Crew;

        /// <summary>Seconds left of the cruise.</summary>
        private double Left => g.Mode == "cruise" && g.Get<Cruise>("cruise") is { Active: true } cruise ? cruise.Duration * (1 - cruise.Progress) : 0;

        private bool On
        {
            get
            {
                if (Left <= 3 || Crew.Active.Count < 2) return false;
                foreach (var m in Crew.Active) if (m.Body is not null) return false;
                return true;
            }
        }

        public Job[] Round(int n)
        {
            var one = new Turn(this, n);
            c.Bg(one.Count());
            return [one.Make(JobAt.Head), one.Make(JobAt.Pilot)];
        }

        private sealed class Turn(CrossBearing all, int n)
        {
            private readonly CrewCtx c = all.C;
            private readonly string _key = $"kreuz_{n}";
            private readonly List<string> _fits = [], _free = [];
            private string? _id;
            private bool _held, _saw;
            private double _hold, _t;

            private ICrew Crew => c.Crew;
            private DVec3? Pos => _id is null ? null : Body(c, _id);

            private double Number(int slot) => Crew.Said(_key, slot) is { Length: > 0 } v ? v[0] : -1;

            private void LetGo()
            {
                if (!_held) return;
                _held = false;
                Crew.Unclaim(_key);
            }

            private bool Others(string? body = null)
            {
                var claims = Crew.Claims(_key);
                for (var i = 0; i < claims.Count; i++) if (claims[i] != Crew.Me && (body is null || CrewCtx.BodyAt(Number(claims[i])) == body)) return true;
                return false;
            }

            private string? PickOne()
            {
                var here = c.G.World.Ref.Id;
                var goal = c.G.Get<Cruise>("cruise")?.Target?.Body;
                _fits.Clear();
                _free.Clear();
                foreach (var id in all.Ids)
                {
                    if (id == here || id == goal || !Sees(c, Body(c, id))) continue;
                    _fits.Add(id);
                    if (!Others(id)) _free.Add(id);
                }
                var q = _free.Count > 0 ? _free : _fits;
                if (q.Count > 0) return q[(c.Job + n - 1) % q.Count];
                // At the controls often only the destination stands in the window.
                return goal is not null && goal != here && Sees(c, Body(c, goal)) ? goal : null;
            }

            /// <summary>The host counts; afterwards all hear how well it went.</summary>
            public async GameTask Count()
            {
                await c.Until(() =>
                {
                    if (c.Fast) return false;
                    if (Crew.Rec(_key) is not null) return true;
                    // I was there while it was still open.
                    _saw = true;
                    if (!all.On)
                    {
                        LetGo();
                        _hold = _t = 0;
                        return false;
                    }
                    if (!Crew.Host) return false;
                    var claims = Crew.Claims(_key);
                    if (claims.Count > 0) _t += c.S.Dt;
                    _hold = Everybody(claims) || (_t > 10 && claims.Count > 1) ? _hold + c.S.Dt : 0;
                    if (_hold > 2) Crew.Settle(_key, new Rec(claims[0], [claims.Count, Error(claims)]));
                    return Crew.Rec(_key) is not null;
                });
                var v = Crew.Rec(_key)!.V;
                var lines = v.Length > 0 ? v[0] : 2;
                var off = v.Length > 1 ? v[1] : 0;
                LetGo();
                all._next = c.G.Time + 14;
                if (c.Fast || !_saw) return;
                Crew.Sound.Crew("line_clear");
                await c.Until(() => !c.S.Radio.Busy, 12);
                c.Notify(Loc.L(
                    $"{(lines > 3 ? "Vier" : lines > 2 ? "Drei" : "Zwei")} Linien, ein Punkt. Abweichung {Loc.Dec(off)} Grad.",
                    $"{(lines > 3 ? "Four" : lines > 2 ? "Three" : "Two")} lines, one point. Off by {Loc.Dec(off)} degrees.")
                    + (off < 1.2 ? Loc.L(" Genauer kann es LOT auch nicht.", " Even LOT can't do better than that.") : ""));
            }

            private bool Everybody(IReadOnlyList<int> claims)
            {
                foreach (var m in Crew.Active)
                {
                    var there = false;
                    for (var i = 0; i < claims.Count; i++) there |= claims[i] == m.Slot;
                    if (!there) return false;
                }
                return true;
            }

            /// <summary>Mean error in degrees.</summary>
            private double Error(IReadOnlyList<int> claims)
            {
                double sum = 0;
                for (var i = 0; i < claims.Count; i++) sum += Math.Min(0.1, Math.Abs(Crew.Said(_key, claims[i]) is { Length: > 1 } v ? v[1] : 0));
                return sum / claims.Count * (180 / Math.PI);
            }

            public Job Make(JobAt at) => new()
            {
                Id = $"{_key}_{(at == JobAt.Pilot ? "pilot" : "head")}", At = at,
                // If somebody holds already, nobody lets them wait.
                Urgent = () => !_held && Others(),
                Text = Txt.Live(Text), Hint = Txt.Live(Hint),
                Goal = new Goal { Kind = "aim", Id = _key, Pos = () => Pos, R = 0.05 },
                Bar = Loc.L("Kreuzpeilung", "Cross bearing"),
                Mark = new JobMark(() => Pos, Loc.L("Anpeilen", "Sight this")),
                When = When, End = LetGo, Step = Step,
            };

            private string? Text()
            {
                if (_id is null) return null;
                var name = Bodies.Get(_id).Name;
                return _held
                    ? Loc.L($"Kreuzpeilung: {name} halten, bis alle anliegen", $"Cross bearing: hold {name} until everyone is on target")
                    : Loc.L($"Kreuzpeilung: {name} in die Mitte", $"Cross bearing: centre {name}");
            }

            private string Hint()
            {
                var who = "";
                foreach (var slot in Crew.Claims(_key))
                {
                    if (slot == Crew.Me || Crew.Members.FirstOrDefault(m => m.Slot == slot) is not { } m || CrewCtx.BodyAt(Number(slot)) is not { } body) continue;
                    who += (who.Length > 0 ? "   ·   " : "") + $"{m.Name}: {Bodies.Get(body).Name}";
                }
                return who.Length > 0
                    ? Loc.L($"Hält schon:  {who}", $"Already on target:  {who}")
                    : Loc.L("MAUS  genau in die Mitte. Jeder hält einen anderen.", "MOUSE  right in the middle. Everyone holds a different one.");
            }

            private bool When()
            {
                if (c.Fast || !all.On || all.Left < 9 || c.G.Time < all._next || Crew.Rec(_key) is not null || (n > 1 && Crew.Rec("kreuz_1") is null)) return false;
                if (_id is null || _id == c.G.World.Ref.Id || !Sees(c, Pos) || (!_held && Others(_id)))
                {
                    LetGo();
                    _id = PickOne();
                }
                return _id is not null;
            }

            private double Step(double dt)
            {
                if (Crew.Rec(_key) is not null) return 1;
                var a = Off(c, Pos);
                var now = a < (_held ? 0.11 : 0.07);
                if (now != _held)
                {
                    _held = now;
                    if (now) Crew.Claim(_key, CrewCtx.IndexOf(_id!), a);
                    else Crew.Unclaim(_key);
                }
                return Math.Min(0.95, Crew.Claims(_key).Count / (double)Math.Max(1, Crew.Active.Count));
            }
        }

        private CrewCtx C => c;
        private IReadOnlyList<string> Ids => ids;
    }
}
