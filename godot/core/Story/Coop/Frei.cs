using System.Text.Json.Nodes;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.World;

namespace Echolot.Core.Story.Coop;

/// <summary>
/// Port of src/story/crew/frei.ts: free exploration with several players (CREW.md 6.2, last line). Whoever does not fly still has
/// something to do on the way, finds that were missed are offered again, and everybody sees another suggestion of what is
/// still open. Nothing of it has to be.
/// </summary>
public static class Frei
{
    /// <summary>A long journey that leads to none of the finds itself.</summary>
    private static readonly string[] Far = ["titan", "miranda"];

    /// <summary>Seconds a suggestion can be seen; then the sky belongs to the view again, after 90 s comes the next one.</summary>
    private const double Shown = 25, Next = 90;

    private sealed record Idea(string Body, string Text);

    /// <summary>(roam in the browser version)</summary>
    public static void Roam(CrewCtx c)
    {
        // On foot the task belongs to the listening post (Posts) and the prospector (FreeRoam).
        c.LeaveFoot = true;
        Work(c);
        Kim(c);
        ElevenPosts(c);
        new Suggestions(c).Start();
    }

    private static bool MachineOff(CrewCtx c, string id) => (c.S.Flags["machines"] as JsonObject)?[id] is JsonObject m && m["off"].Flag();

    private static bool HasMachine(CrewCtx c, string id) => (c.S.Flags["machines"] as JsonObject)?[id] is not null;

    private static bool HasPost(CrewCtx c, string id) => (c.S.Flags["posts"] as JsonObject)?[id] is not null;

    private static void Work(CrewCtx c)
    {
        var jobs = Jobs.Start(c,
        [
            .. Jobs.Voyage(c, null, true), Jobs.Survey(c) with { Id = "messen_r", At = JobAt.Pilot, When = () => c.G.Mode == "cruise" }, .. Neben.Net(c, 11),
        ]);
        var known = new HashSet<string>((c.S.Flags["posts"] as JsonObject)?.Select(p => p.Key) ?? []);
        c.On<PostEvent>("post", p =>
        {
            if (p.Kind == "placed" && known.Add(p.Id)) jobs.Add(Neben.Net(c, 1));
        });
    }

    /// <summary>Kim's order (m10_k): 41 have signed off, two were missing. Once both are off the crew hears of it.</summary>
    private static void Kim(CrewCtx c)
    {
        Func<bool> quiet = () => MachineOff(c, "callisto") && MachineOff(c, "ganymede");
        if (c.Crew.Who(Who.Kim) is not null && !quiet()) c.Bg(Tell());

        async GameTask Tell()
        {
            await c.Until(quiet);
            c.Notify(Loc.L("Dreiundvierzig von dreiundvierzig Schürfern haben sich abgemeldet.", "Forty-three of forty-three prospectors have signed off."));
        }
    }

    /// <summary>LOT's sentence about the eleven listening posts all hear as soon as the first one stands beside a place without a post, not only they.</summary>
    private static void ElevenPosts(CrewCtx c)
    {
        c.Bg(c.Until(() =>
        {
            if (c.S.Flags.ContainsKey("free_b1")) return true;
            var id = c.G.World.Ref.Id;
            if (!FreePosts.Worlds.Contains(id) || HasPost(c, id)) return false;
            var outside = false;
            foreach (var m in c.Crew.Active) outside |= m.Body is { Dive: false };
            if (!outside) return false;
            c.S.Flags["free_b1"] = 1;
            c.S.Radio.Say("free_b1");
            return true;
        }));
    }

    private sealed class Suggestions(CrewCtx c)
    {
        private readonly GameCore g = c.G;
        private int _k = c.Rank;
        private Idea? _now;
        private double _t;
        private string? _shown;

        public void Start()
        {
            Choose();
            if (g.Get<Interact>("interact") is { } interact)
            {
                interact.Add(new Interactable("vorschlag", () => g.View.Pos, 1e9, Label, Use)
                {
                    Anywhere = true, Modes = ["flight"], Hold = 0.6, Enabled = () => _now is not null && _t < Shown && !c.Crew.Pilot && !g.Ship.Landed && !c.Out,
                });
                c.After(() => interact.Remove("vorschlag"));
            }
            c.Bg(c.Until(Show));
        }

        private string _label = "";
        private (string? Body, bool En) _labelled = (" ", false);

        /// <summary>Asked in every frame, therefore built only when it changes.</summary>
        private string Label()
        {
            if (_labelled == (_now?.Body, Loc.En)) return _label;
            _labelled = (_now?.Body, Loc.En);
            return _label = _now is { } now
                ? Loc.L($"Vorschlagen: {Bodies.Get(now.Body).Name}", $"Suggest: {StorySystem.InText(now.Body)}")
                : Loc.L("Vorschlagen: ", "Suggest: ");
        }

        private void Use()
        {
            if (_now is { } now) c.S.Bord.Suggest(new TravelTarget(now.Body));
            _k += c.N;
            Choose();
        }

        private bool Show()
        {
            var on = g.Mode == "flight" && !g.Ship.Landed && !c.Out && c.Open;
            if (on && (_t += c.S.Dt) > Next)
            {
                _k += c.N;
                Choose();
            }
            if (_now is not null && (_now.Body == g.World.Ref.Id || (!on && _t > 0))) Choose();
            var text = on && _t < Shown ? _now?.Text : null;
            if (text == _shown) return false;
            _shown = text;
            c.Role(text, text is null ? null
                : c.Crew.Pilot ? Loc.L("M  Karte", "M  map")
                : Loc.L("F  dem Piloten vorschlagen   ·   M  Karte", "F  suggest it to the pilot   ·   M  map"));
            return false;
        }

        private void Choose()
        {
            var open = Open();
            _now = open.Count > 0 ? open[_k % open.Count] : null;
            _t = 0;
        }

        /// <summary>What is still open.</summary>
        private List<Idea> Open()
        {
            var here = g.World.Ref.Id;
            // With Kim these have signed off.
            var kim = c.Crew.Who(Who.Kim) is not null;
            var ideas = new List<Idea>();
            foreach (var body in new[] { "callisto", "ganymede", "moon", "mars" })
            {
                if (MachineOff(c, body) || (body is "moon" or "mars" && (kim || !HasMachine(c, body)))) continue;
                Add(body, new LText("Dort arbeitet noch ein Schürfer", "there's still a Prospector at work"));
            }
            foreach (var body in FreePosts.Worlds) if (!HasPost(c, body)) Add(body, new LText("Dort steht noch kein Horchposten", "no listening post there yet"));
            if (Enum.GetValues<FindId>().Any(id => !c.Crew.Finds.Found.Contains(id)))
            {
                Add(here == Far[0] ? Far[1] : Far[0], new LText("Auf einer langen Reise gibt es noch etwas zu finden", "there's still something to find on a long trip"));
            }
            return ideas;

            void Add(string body, LText what)
            {
                if (body != here) ideas.Add(new Idea(body, $"{Bodies.Get(body).Name}: {what}"));
            }
        }
    }
}
