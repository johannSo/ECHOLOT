using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Tests.Crew;

/// <summary>How a player of the bench behaves.</summary>
internal enum Style
{
    /// <summary>The first four as in solo play (<see cref="BotOptions.Style"/>).</summary>
    Normal, Auto, Ruhig, Eilig,
    /// <summary>Not a single input.</summary>
    Faul,
    /// <summary>At the computer (the mouse twitches), but does nothing.</summary>
    Stumm,
    /// <summary>Walks and looks around, never does a task, but flies when in the pilot's seat.</summary>
    Wanderer,
    /// <summary>Does only what the test tells: <see cref="Hand"/>.</summary>
    Hand,
}

/// <summary>Port of the bots of tests/crewsim.ts. They stand in front of the crew in the list of systems, like real input.</summary>
internal static class Bots
{
    /// <summary>Hooks a bot in and returns it. It stops at the free exploring at the end of the story: there is no goal left.</summary>
    public static IGameSystem Add(CrewClient c, Style style, string choice, bool brave)
    {
        var bot = new Bot(c.G, c.Story);
        IGameSystem player = style switch
        {
            Style.Faul or Style.Stumm => new Idler(c.G, style == Style.Stumm),
            Style.Wanderer => new Wanderer(c.G, bot),
            Style.Hand => new Hand(c.G, bot),
            _ => bot,
        };
        c.Bench.Ui.Answer = choice;
        if (style is not (Style.Faul or Style.Stumm or Style.Hand))
        {
            _ = bot.Run(new BotOptions
            {
                Fresh = false, Limit = 1e9, Choice = choice, Brave = brave,
                Style = style is Style.Auto or Style.Ruhig or Style.Eilig ? style.ToString().ToLowerInvariant() : "normal",
            });
        }
        // They all have the same name: whoever comes last stays.
        c.G.AddFirst(player);
        return player;
    }

    private sealed class Idler(GameCore g, bool awake) : IGameSystem
    {
        private double _t;
        public string Name => "bot";

        public void Update(double dt)
        {
            g.Input.Virtual.Clear();
            if (!awake || dt <= 0) return;
            var before = Math.Floor(_t / 7);
            _t += dt;
            if (Math.Floor(_t / 7) != before) g.Input.MouseDX += 6;
        }
    }

    private sealed class Wanderer(GameCore g, Bot pilot) : IGameSystem
    {
        private readonly Dictionary<string, double> _do = [];
        private double _t, _next, _yaw;
        private bool _away;
        public string Name => "bot";

        public void Update(double dt)
        {
            if (dt <= 0) return;
            var i = g.Input;
            if (g.Crew is { Pilot: true, My.Body: null })
            {
                pilot.Update(dt);
                return;
            }
            _t += dt;
            var eva = g.Get<Eva>("eva")!;
            var onFoot = g.Mode == "eva";
            if (_t > _next) Decide(eva, onFoot);
            i.Virtual.Clear();
            foreach (var (key, v) in _do) i.Virtual[key] = v;
            if (_away && onFoot)
            {
                var way = (g.Ship.Pos - eva.Pos).Normalized();
                var side = -new DVec3(0, 0, -1).Rotate(g.View.Quat).Cross(way).Dot(eva.Pos.Normalized());
                i.MouseDX += MathX.Clamp(side, -1, 1) * 1.5 * dt / 0.0021;
            }
            else
            {
                i.MouseDX += _yaw * dt / 0.0021;
            }
        }

        private bool Chance(double p) => g.Rng.Next() < p;

        private void Decide(Eva eva, bool onFoot)
        {
            var i = g.Input;
            _next = _t + 2 + g.Rng.Next() * 7;
            _yaw = (g.Rng.Next() - 0.5) * 1.2;
            _do.Clear();
            _away = onFoot && eva.Pos.DistanceTo(g.Ship.Pos) > 140;
            if (onFoot || g.Mode == "dive")
            {
                if (Chance(0.75)) _do["forward"] = 1;
                if (Chance(0.3)) _do["boost"] = 1;
                if (Chance(0.2)) _do["scan"] = 1;
                if (Chance(0.15)) _do["up"] = 0.8;
                if (Chance(0.2)) i.Press("lights");
                if (Chance(0.15)) i.Press("receiver");
                if (Chance(0.1)) i.Press("group");
            }
            else
            {
                if (Chance(0.3)) i.Press("seat" + (2 + (int)Math.Floor(g.Rng.Next() * 3)));
                if (Chance(0.2)) i.Press("view");
                if (Chance(0.3)) _do["scan"] = 1;
                if (Chance(0.3)) _do["up"] = 1;
                if (Chance(0.4) && g.Ship.Landed) _do["interact"] = 1;
            }
            if (Chance(0.4)) i.Press("mark");
            if (Chance(0.1)) i.Press("seat1");
        }
    }
}

/// <summary>Held actions, and a place to which the mouse is led.</summary>
internal sealed class Hand(GameCore g, Bot bot) : IGameSystem
{
    public string Name => "bot";
    public Dictionary<string, double> Keys { get; set; } = [];
    public Func<DVec3?>? Look { get; set; }
    /// <summary>Angle that is left.</summary>
    public double Off { get; private set; } = Math.PI;

    public void Update(double dt)
    {
        g.Input.Virtual.Clear();
        foreach (var (key, v) in Keys) g.Input.Virtual[key] = v;
        if (dt > 0 && Look?.Invoke() is { } p) Off = bot.Aim(p, dt);
    }
}
