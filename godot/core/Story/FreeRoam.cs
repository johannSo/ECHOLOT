using System.Text.Json.Nodes;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story;

/// <summary>
/// Port of src/story/free.ts. After the end: listening posts on the remaining worlds (order and preview come from the
/// system "posts"), one prospector each on Callisto and Ganymede, and every one that was left standing in the story.
/// Before the end nothing of it can be seen.
/// </summary>
public sealed class FreeRoam(GameCore g, StorySystem story)
{
    /// <summary>Worlds on which a prospector still walks: distance to the landing site in m and direction in degrees from north.</summary>
    private static readonly Dictionary<string, (double Dist, double Heading)> Wild = new() { ["callisto"] = (72, 40), ["ganymede"] = (78, 215) };

    private IMachine? _machine;
    private DVec3 _at;
    private bool _marked, _fight;

    private IPosts? Posts => g.Get<IPosts>("posts");

    public void Init()
    {
        var e = g.Events;
        e.On<PostEvent>("post", p =>
        {
            if (!story.Done) return;
            if (p.Kind == "start") Once("free_b1");
            else if (p.Kind == "placed" && Posts is { } posts && posts.Count >= posts.Total) Once("free_b2");
        });
        e.On("touchdown", _ => Meet());
        e.On<StoryStep>("story", p =>
        {
            if (p.Step == "free") Meet();
            else Leave();
        });
        e.On("ref", _ => Leave());
        e.On<MachineEvent>("machine", p =>
        {
            if (story.Done && p.Kind == "off" && p.Id == _machine?.Id) g.Ui?.Notify(Loc.L("Der Schürfer ist abgeschaltet.", "The prospector is shut down."));
        });
    }

    private void Once(string line)
    {
        if (story.Flags.ContainsKey(line)) return;
        story.Flags[line] = 1;
        story.Radio.Say(line);
    }

    /// <summary>
    /// The ship stands: the machine is within sight, but at rest. Whoever lands again far away meets it there; a wreck
    /// stays where it is.
    /// </summary>
    private void Meet()
    {
        var s = g.Ship;
        var id = g.World.Ref.Id;
        if (g.Get<IMachines>("machines") is not { } machines || !story.Done || !s.Landed) return;
        if (!Wild.TryGetValue(id, out var wild))
        {
            // On the Moon there may still be one that was passed by.
            _machine = machines.Get(id) is { Off: false } m ? m : null;
            return;
        }
        var saved = story.Flags["machines"] as JsonObject;
        if (saved?[id] is JsonObject k && !k["off"].Flag() && k["home"].Numbers(2) is { } home
            && MathX.LatLonToDir(home[0], home[1]).AngleTo(s.Pos) * g.World.Ref.R > 1200)
        {
            machines.Remove(id);
            saved.Remove(id);
        }
        var (east, north) = MathX.EastNorth(s.Pos.Normalized());
        var a = wild.Heading * Math.PI / 180;
        _at = s.Pos.AddScaled(north, wild.Dist * Math.Cos(a)).AddScaled(east, wild.Dist * Math.Sin(a));
        _machine = Schuerfer.Order(g, id, () => g.World.Ref.Id == id ? _at : null);
    }

    private void Leave()
    {
        _machine = null;
        Mark(false);
        End();
    }

    private void Mark(bool on)
    {
        if (on == _marked) return;
        _marked = on;
        g.Ui?.Marker("schuerfer_frei", on && _machine is { } m
            ? new MarkerDef(() => m.Placed ? m.Pos.AddScaled(m.Pos.Normalized(), 1.9) : null, Loc.L("Schürfer", "Prospector"), "poi", 7)
            : null);
    }

    /// <summary>The fight is over or too far away: the offer for the post comes back.</summary>
    private void End()
    {
        if (!_fight) return;
        _fight = false;
        story.SetObjective();
        if (story.Done && g.Mode == "eva") Posts?.Offer(g.World.Ref.Id);
    }

    public void Update()
    {
        if (_machine is not { } m) return;
        var eva = g.Mode == "eva" && g.Get<IEva>("eva") is { Active: true } e ? e : null;
        var d = eva is null ? 1e9 : m.Pos.DistanceTo(eva.Pos);
        Mark(!m.Off && m.Placed && eva is not null && d < 600);
        var on = eva is not null && m.Awake && !m.Off && d < (_fight ? 55 : 40);
        if (on == _fight) return;
        if (on) Begin(m);
        else End();
    }

    private void Begin(IMachine m)
    {
        // Otherwise the preview of the post would stand in front of the machine, and F would put it up in the middle of the fight.
        _fight = true;
        Posts?.Placing?.Cancel();
        story.SetObjective(Loc.L("Den Schürfer abschalten", "Shut down the prospector"), (Func<string?>)(() => Schuerfer.Hint(g, m)));
    }
}
