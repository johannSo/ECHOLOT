using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Story;

/// <summary>Text of the display that may change while it stands there: a fixed one or a function.</summary>
public readonly struct Txt
{
    private readonly string? _fixed;
    private readonly Func<string?>? _live;

    private Txt(string? text, Func<string?>? live)
    {
        _fixed = text;
        _live = live;
    }

    public string? Now => _live is null ? _fixed : _live();
    /// <summary>Nothing to show. A function counts as a text, whatever it returns now.</summary>
    public bool IsEmpty => _live is null && string.IsNullOrEmpty(_fixed);
    /// <summary>For a lambda, which has no type of its own to convert from.</summary>
    public static Txt Live(Func<string?> live) => new(null, live);
    public static implicit operator Txt(string? text) => new(text, null);
    public static implicit operator Txt(Func<string?> live) => new(null, live);
}

/// <summary>What <see cref="Ctx.Scan"/> asks for.</summary>
public sealed record ScanTask(string Id, Func<DVec3?> Pos, double Radius, double Range, string Label, string Log)
{
    public bool Life { get; init; }
    public double? Time { get; init; }
    public string? Text { get; init; }
    public string? Hint { get; init; }
}

/// <summary>
/// Port of src/story/ctx.ts: the tools of a stage. Everything it creates vanishes with it; every await breaks off with
/// <see cref="StageCancelled"/> when the stage is given up.
/// </summary>
public class Ctx(StorySystem story, int token) : IDisposable
{
    private readonly List<Action> _off = [];
    private readonly HashSet<string> _markers = [];
    /// <summary>Things to use that belong to this stage.</summary>
    protected HashSet<string> Items { get; } = [];
    /// <summary>The stage is over.</summary>
    protected bool Dead { get; private set; }
    protected int Token => token;

    public StorySystem S => story;
    public GameCore G => story.G;
    public IUi? Ui => G.Ui;
    public IEva? Eva => G.Get<IEva>("eva");
    public IDive? Dive => G.Get<IDive>("dive");
    public Receiver? Listener => G.Get<Receiver>("receiver");

    /// <summary>
    /// The stage has been given up. An await may still let it go on for one step (its task was done just before); in that
    /// step it must not say or show anything, so everything below that acts at once asks here.
    /// </summary>
    protected bool Gone => Dead || token != story.Token;

    protected void Alive()
    {
        if (Gone) throw new StageCancelled();
    }

    public virtual void Dispose()
    {
        GC.SuppressFinalize(this);
        if (Dead) return;
        Dead = true;
        foreach (var off in _off) off();
        _off.Clear();
        foreach (var marker in _markers) Ui?.Marker(marker, null);
        foreach (var item in Items) G.Get<Interact>("interact")?.Remove(item);
        _markers.Clear();
        Items.Clear();
        ClearTask();
        Ui?.Prompt("mission", null);
        if (story.Cine) EndCine();
        story.LandTarget = null;
    }

    /// <summary>Takes objective and goal back when the stage ends.</summary>
    protected virtual void ClearTask()
    {
        story.SetObjective();
        SetGoal(new Goal { Kind = "wait" });
    }

    /// <summary>Runs with the end of the stage, also if it is broken off.</summary>
    protected void AtEnd(Action action) => _off.Add(action);

    public void On<T>(string name, Action<T> handler) => _off.Add(G.Events.On(name, handler));

    // ---------- Waiting ----------

    /// <summary>True = fulfilled, false = time is up.</summary>
    public virtual async GameTask<bool> Until(Func<bool> condition, double timeout = double.PositiveInfinity)
    {
        Alive();
        var fulfilled = await story.WaitFor(condition, timeout, token);
        Alive();
        return fulfilled;
    }

    public virtual GameTask<bool> Delay(double seconds)
    {
        double t = 0;
        return Until(() => (t += story.Dt * (story.Radio.Hurry ? 10 : 1)) >= seconds);
    }

    public async GameTask<bool> Event(string name, Func<object?, bool>? filter = null, double timeout = double.PositiveInfinity)
    {
        var hit = false;
        var off = G.Events.On(name, p => hit |= filter?.Invoke(p) ?? true);
        try
        {
            return await Until(() => hit, timeout);
        }
        finally
        {
            off();
        }
    }

    /// <summary>Waits for a task from elsewhere, with a limit in game time. Its failure is logged and counts as done.</summary>
    public async GameTask<bool> Ext(GameTask? task, double timeout = 60)
    {
        var done = false;
        task ??= GameTask.Completed;
        task.Finally(() =>
        {
            if (task.Error is { } e) G.Warn("Story", e);
            done = true;
        });
        return await Until(() => done, timeout);
    }

    /// <summary>The condition has to hold for so many seconds in sum; the progress is shown.</summary>
    public virtual async GameTask<bool> Hold(Func<bool> condition, double seconds, string label, double timeout = double.PositiveInfinity, double decay = 0.35)
    {
        double p = 0, shown = -1;
        var held = await Until(() =>
        {
            p = MathX.Clamp(p + (condition() ? story.Dt : -story.Dt * decay) / seconds, 0, 1);
            var step = MathX.Round(p * 40);
            if (step != shown)
            {
                shown = step;
                Ui?.Prompt("mission", label, new PromptOpts(null, p));
            }
            return p >= 1;
        }, timeout);
        Ui?.Prompt("mission", null);
        return held;
    }

    // ---------- Voice and display ----------

    public async GameTask Say(params string[] ids)
    {
        Alive();
        await Ext(story.Radio.Say(ids), 400);
    }

    /// <summary>Goes on speaking in the background.</summary>
    public GameTask Talk(params string[] ids) => Gone ? GameTask.Completed : story.Radio.Say(ids);

    public GameTask<bool> Spoken() => Until(() => !story.Radio.Busy, 200);

    /// <summary>What to do and which keys help; without a text the display is empty.</summary>
    public virtual void Objective(Txt text = default, Txt hint = default)
    {
        if (!Gone) story.SetObjective(text, hint);
    }

    public virtual void Goal(Goal goal)
    {
        if (!Gone) SetGoal(goal);
    }

    private void SetGoal(Goal goal)
    {
        story.Goal = goal;
        G.Events.Emit("story:goal", goal);
    }

    /// <summary>Kinds: goal, ship, poi, life, target. See <see cref="MarkerDef"/>.</summary>
    public virtual void Marker(string id, Func<DVec3?>? pos, string label = "", string kind = "goal", double minDist = 0, bool? edge = null, bool bare = false)
    {
        if (Gone) return;
        if (pos is null) _markers.Remove(id);
        else _markers.Add(id);
        Ui?.Marker(id, pos is null ? null : new MarkerDef(pos, label, kind, minDist, edge, bare));
    }

    public virtual void Cue(string id)
    {
        if (!Gone) story.Cue(id);
    }

    public virtual void Title(string big, string? small = null, double seconds = 5)
    {
        if (!Gone) Ui?.Title(big, small, seconds);
    }

    public void Unlock(params ReadOnlySpan<string> ids)
    {
        if (Gone) return;
        foreach (var id in ids) G.Get<Logbook>("log")?.Unlock(id);
    }

    public virtual void Notify(string text)
    {
        if (!Gone) Ui?.Notify(text);
    }

    /// <summary>What the Listener hears until the end of the stage.</summary>
    public void Source(SoundSource? source)
    {
        if (Gone || Listener is not { } listener) return;
        listener.Source = source;
        if (source is null) return;
        _off.Add(() =>
        {
            if (listener.Source == source) listener.Source = null;
        });
    }

    /// <summary>Wide picture with a gentle lead of the view; the player can go on looking around.</summary>
    public async GameTask Cine(Func<DVec3?>? look, Func<GameTask> play, double weight = 0.6, double fov = 0.86)
    {
        BeginCine(look, weight, fov);
        try
        {
            await play();
        }
        finally
        {
            if (!Dead) EndCine();
        }
    }

    public virtual void BeginCine(Func<DVec3?>? look, double weight = 0.6, double fov = 0.86)
    {
        Alive();
        story.Cine = true;
        Ui?.Letterbox(true);
        Ui?.Hud(false);
        story.Look(look, weight, fov);
    }

    public void EndCine()
    {
        story.Cine = false;
        Ui?.Letterbox(false);
        Ui?.Hud(true);
        story.Look(null);
    }

    /// <summary>Jump in time while the picture is black.</summary>
    public virtual async GameTask Later(string text, double hours)
    {
        await Ext(story.Fade(0, 1.4), 4);
        G.World.Jd += hours / 24;
        G.World.Update(0);
        Title(text, null, 3.2);
        await Delay(3.6);
        await Ext(story.Fade(1, 1.6), 4);
    }

    // ---------- Places ----------

    public SiteRef Site(string id) => story.Site(id);

    /// <summary>Really at the body (and the place)?</summary>
    public bool At(string body, string? place = null)
    {
        if (G.World.Ref.Id != body || G.Mode == "cruise") return false;
        var pos = G.Ship.Pos;
        var r = Bodies.Get(body).R;
        if (place is null) return pos.Length < r * 40;
        var p = Places.Get(place);
        // Arrival at damascus is against the light, far beside the place (Cruise).
        return pos.AngleTo(MathX.LatLonToDir(p.Lat, p.Lon)) < (place == "damascus" ? 1.9 : 0.62) && pos.Length < r * 9;
    }

    /// <summary>Distance from the ship.</summary>
    public double Dist(Func<DVec3?> pos) => pos() is { } p ? p.DistanceTo(G.Ship.Pos) : double.PositiveInfinity;

    /// <summary>Cruise to the next main goal. Detours to free worlds are allowed at any time.</summary>
    public virtual async GameTask Travel(string body, string? place = null, string? text = null, string[]? depart = null, string[]? near = null)
    {
        Alive();
        if (At(body, place)) return;
        story.Nav = new TravelTarget(body, place);
        bool said = false, close = false;
        Goal(new Goal { Kind = "travel", Body = body, Place = place });
        Func<string?> hint = () =>
        {
            if (G.Mode == "eva") return Loc.L("Zurück an Bord, dann Reiseflug", "Back on board, then cruise");
            if (G.Mode == "cruise") return null;
            var launch = story.CanLaunch();
            if (G.Ship.Landed) return Loc.L("LEER  Abheben, danach T  Reiseflug", "LEER  lift off, then T  cruise");
            return launch.Ok ? Loc.L("T  Reiseflug starten   ·   M  Systemkarte", "T  start cruise   ·   M  system map") : launch.Reason;
        };
        Objective(text ?? Loc.L($"Kurs auf {Bodies.Get(body).Name}", $"Course for {StorySystem.InText(body)}"), hint);
        await Until(() =>
        {
            if (G.Get<Cruise>("cruise") is { Active: true } cruise && cruise.Target?.Body == body)
            {
                if (!said && depart is not null)
                {
                    said = true;
                    story.Radio.Say(depart);
                }
                if (!close && near is not null && cruise.Progress > 0.74)
                {
                    close = true;
                    story.Radio.Say(near);
                }
            }
            return At(body, place);
        });
        story.Nav = null;
    }

    /// <summary>Where to land at a place.</summary>
    public Func<DVec3?> Pad(string place) => Site(place).At("landing", 0, place switch { "daedalus" => -90, "triton_feld" => -80, _ => 0 }, 0);

    /// <summary>Landing within walking distance; landings too far away are noticed and corrected.</summary>
    public virtual async GameTask Land(string place, double max = 450, string? low = null, string? text = null)
    {
        var s = G.Ship;
        var p = Places.Get(place);
        var pad = Pad(place);
        var isLow = false;
        while (true)
        {
            if (!At(p.Body)) await Travel(p.Body, place);
            Alive();
            if (s.Landed && Dist(pad) < max) return;
            story.LandTarget = pad;
            Marker("goal", pad, p.Name);
            if (s.Landed)
            {
                Goal(new Goal { Kind = "liftoff" });
                Func<string?> far = () => Loc.L(
                    $"Zu weit entfernt: {MathX.FormatDistance(Dist(pad))} bis {p.Name}", $"Too far away: {MathX.FormatDistance(Dist(pad))} to {p.Name}");
                Objective(far, Loc.L("LEER  Abheben   ·   B  Landeautomatik zum Ziel", "LEER  lift off   ·   B  autoland at the target"));
                await Until(() => !s.Landed || !At(p.Body));
            }
            else
            {
                Goal(new Goal { Kind = "land", Place = place, Pos = pad });
                Func<string?> keys = () => G.Terrain is null
                    ? Loc.L("W  Zum Marker fliegen   ·   X  Bremse", "W  fly to the marker   ·   X  brake")
                    : s.Alt > 9000 ? Loc.L("Zum Marker sinken   ·   B  Landeautomatik", "Descend to the marker   ·   B  autoland")
                    : s.GearTarget < 0.5 ? Loc.L("G  Fahrwerk ausfahren   ·   B  Landeautomatik", "G  lower landing gear   ·   B  autoland")
                    : Loc.L("C  sinken   ·   LEER  steigen   ·   B  Automatik", "C  descend   ·   LEER  climb   ·   B  autoland");
                Objective(text ?? Loc.L($"Landen: {p.Name}", $"Land: {p.Name}"), keys);
                await Until(() =>
                {
                    if (!isLow && s.Alt < 7000 && low is not null)
                    {
                        isLow = true;
                        story.Radio.Say(low);
                    }
                    return s.Landed || !At(p.Body);
                });
            }
            Marker("goal", null);
            story.LandTarget = null;
        }
    }

    public virtual async GameTask OnFoot(string place)
    {
        if (Eva is not { } eva) return;
        while (true)
        {
            if (eva.Active && G.World.Ref.Id == Places.Get(place).Body) return;
            await Land(place);
            Goal(new Goal { Kind = "exit" });
            Objective(Loc.L("Aussteigen", "Step outside"), Loc.L("F  Schleuse öffnen", "F  open the airlock"));
            await Until(() => (eva.Active && !eva.Locked) || !G.Ship.Landed);
        }
    }

    /// <summary>hint: line that goes before the one about the ladder (machine beside the way).</summary>
    public virtual async GameTask Aboard(string? text = null, Func<string?>? hint = null)
    {
        if (Eva is not { Active: true } eva)
        {
            await Until(() => G.Mode is "flight" or "cruise", 10);
            return;
        }
        Goal(new Goal { Kind = "enter" });
        Marker("goal", () => eva.HatchPos(), "Kormoran", "ship");
        Func<string?> way = () => hint?.Invoke() ?? (eva.Pos.DistanceTo(eva.HatchPos()) < 8
            ? Loc.L("F  Einsteigen an der Leiter", "F  climb aboard at the ladder")
            : Loc.L("Die Leiter ist links am Bug", "The ladder is on the left, by the bow"));
        Objective(text ?? Loc.L("Zurück zur Kormoran", "Back to the Kormoran"), way);
        await Until(() => !eva.Active && G.Mode == "flight");
        Marker("goal", null);
        Objective();
    }

    /// <summary>Is the player within r of a point, measured horizontally?</summary>
    protected bool Reach(Func<DVec3?> pos, double r)
    {
        if (Eva is not { Active: true } eva || pos() is not { } p) return false;
        var d = p - eva.Pos;
        var up = eva.Pos.Normalized();
        var v = d.Dot(up);
        return Math.Abs(v) < 12 && d.AddScaled(up, -v).Length < r;
    }

    public virtual async GameTask GoTo(string place, Func<DVec3?> pos, double r, string text, string? label = null, Txt hint = default)
    {
        if (Eva is not { } eva) return;
        while (true)
        {
            await OnFoot(place);
            Goal(new Goal { Kind = "walk", Pos = pos, R = r });
            Objective(text, hint);
            Marker("goal", pos, label ?? text);
            await Until(() => Reach(pos, r) || !eva.Active);
            Marker("goal", null);
            if (eva.Active) return;
        }
    }

    /// <summary>Using something at a place.</summary>
    public virtual async GameTask Use(string place, string id, Func<DVec3?> pos, string label,
        double hold = 0.8, double radius = 2.6, string? text = null, string? clip = null, string? mark = null)
    {
        Alive();
        if (G.Get<Interact>("interact") is not { } interact || Eva is not { } eva) return;
        var used = false;
        Items.Add(id);
        interact.Add(new Interactable(id, pos, radius, () => label, () => used = true) { Hold = hold, Enabled = () => !eva.Locked });
        while (!used)
        {
            await OnFoot(place);
            Goal(new Goal { Kind = "use", Id = id, Pos = pos, R = radius });
            Objective(text ?? label);
            Marker("goal", pos, mark ?? label);
            await Until(() => used || !eva.Active);
        }
        interact.Remove(id);
        Items.Remove(id);
        Marker("goal", null);
        Objective();
        if (clip is not null) await Ext(eva.PlayClip(clip), 6);
    }

    /// <summary>Holding F without a place (cockpit, capsule).</summary>
    public virtual async GameTask Press(string id, string label, double hold = 1, string[]? modes = null, string? text = null)
    {
        Alive();
        if (G.Get<Interact>("interact") is not { } interact) return;
        var used = false;
        Items.Add(id);
        interact.Add(new Interactable(id, () => G.View.Pos, 1e9, () => label, () => used = true) { Anywhere = true, Hold = hold, Modes = modes ?? ["flight"] });
        Goal(new Goal { Kind = "use", Id = id });
        if (text is not null) Objective(text, Loc.L("F  gedrückt halten", "F  hold"));
        await Until(() => used);
        interact.Remove(id);
        Items.Remove(id);
        if (text is not null) Objective();
        Goal(new Goal { Kind = "wait" });
    }

    /// <summary>place: found on foot; whoever walks away is shown the way back.</summary>
    public virtual async GameTask Scan(ScanTask p, double timeout = double.PositiveInfinity, string? place = null)
    {
        Alive();
        if (G.Get<Scan>("scan") is not { } scan || scan.Has(p.Id))
        {
            Unlock(p.Log);
            return;
        }
        scan.Add(new ScanPoint { Id = p.Id, Pos = p.Pos, Radius = p.Radius, Range = () => p.Range, Label = () => p.Label, Log = p.Log, Life = p.Life, Time = p.Time });
        _off.Add(() => scan.Remove(p.Id));
        do
        {
            if (place is not null) await OnFoot(place);
            Goal(new Goal { Kind = "scan", Id = p.Id, Pos = p.Pos, R = p.Range });
            Marker("scan", p.Pos, p.Label, p.Life ? "life" : "poi", 0, true);
            Objective(p.Text ?? Loc.L($"Vermessen: {p.Label}", $"Scan: {p.Label}"),
                p.Hint ?? Loc.L("R  halten und Ziel in der Bildmitte behalten", "R  hold and keep the target centred"));
            await Until(() => scan.Has(p.Id) || (place is not null && Eva?.Active != true), timeout);
            Marker("scan", null);
        }
        while (place is not null && Eva is not null && !scan.Has(p.Id));
        Objective();
        Unlock(p.Log);
        Goal(new Goal { Kind = "wait" });
    }

    /// <summary>Has the player switch on the Listener.</summary>
    public virtual async GameTask ReceiverOn()
    {
        if (Listener is not { On: false } listener) return;
        Goal(new Goal { Kind = "receiver" });
        Objective(Loc.L("Horcher einschalten", "Switch on the Listener"), Loc.L("N  Horcher", "N  Listener"));
        await Until(() => listener.On, 45);
        if (!listener.On) listener.Toggle(true);
        Objective();
    }

    /// <summary>Aiming the Listener at a source and holding it there.</summary>
    public virtual async GameTask<bool> Listen(SoundSource source, double seconds, string text,
        double cone = 0.2, string? label = null, double timeout = 150, string? mark = null, string? hint = null)
    {
        await ReceiverOn();
        Source(source);
        var listener = Listener;
        Goal(new Goal { Kind = "aim", Pos = source.Pos, R = cone * 0.5 });
        Objective(text, hint ?? Loc.L("Blick auf den stärksten Ausschlag richten", "Look towards the strongest reading"));
        if (mark is not null) Marker("aim", source.Pos, mark, "target");
        var ok = await Hold(() => listener is null || listener.Angle < cone, seconds, label ?? Loc.L("Peilung", "Bearing"), timeout);
        Marker("aim", null);
        Objective();
        Goal(new Goal { Kind = "wait" });
        return ok;
    }

    // ---------- Fighting and building (docs/ACTION.md) ----------

    /// <summary>Computes in the next black moment (stepping out) what would make the picture stutter; at once if the figure is outside already.</summary>
    public void Dark(Action work)
    {
        var done = false;
        if (G.Mode == "eva") Go();
        else On<ModeChange>("mode", m =>
        {
            if (m.To == "eva") Go();
        });

        void Go()
        {
            if (done) return;
            done = true;
            try
            {
                work();
            }
            catch (Exception e)
            {
                G.Warn("Vorbereitung", e);
            }
        }
    }

    /// <summary>Lays a single piece into the terrain, until it is hidden or the stage ends.</summary>
    public Prop Prop(string node, Func<DVec3?> pos, PropPose pose, string model = "props/horchposten.glb")
    {
        Alive();
        var prop = new Prop(G, model, node, pos, pose);
        story.Props.Add(prop);
        _off.Add(() => story.Props.Remove(prop));
        return prop;
    }

    /// <summary>
    /// Shutting down a prospector: the goal is the open horn, otherwise the machine. True = it is off. Climbing aboard
    /// interrupts, hits stay. optional: true = the stage goes on without a victory.
    /// </summary>
    public virtual async GameTask<bool> Fight(string place, IMachine? m, string? text = null, string? label = null, Func<bool>? optional = null)
    {
        if (m is null || Eva is not { } eva) return true;
        var body = Places.Get(place).Body;
        var walk = new Goal { Kind = "walk", Id = m.Id, Pos = () => Here() ? m.Pos : null, R = 5 };
        var beam = new Goal { Kind = "scan", Id = m.Id, Pos = () => Here() ? m.Horn : null, R = 8 };
        while (!m.Off && optional?.Invoke() != true)
        {
            await OnFoot(place);
            if (m.Off) break;
            G.Get<IMachines>("machines")?.Wake(m.Id);
            // Still far: walk, T.
            Func<string?> hint = () => m.Pos.DistanceTo(eva.Pos) < 25 ? Schuerfer.Hint(G, m) : null;
            Objective(text ?? Loc.L("Den Schürfer abschalten", "Shut down the prospector"), hint);
            // Close to it the display at the horn takes over.
            Marker("goal", beam.Pos, label ?? Loc.L("Schürfer", "Prospector"), "target", 12);
            Goal? now = null;
            await Until(() =>
            {
                var next = m.Open && Here() && m.Horn.DistanceTo(eva.Pos) < 12 ? beam : walk;
                if (next != now) Goal(now = next);
                return m.Off || !eva.Active || optional?.Invoke() == true;
            });
            Marker("goal", null);
        }
        Objective();
        Goal(new Goal { Kind = "wait" });
        return m.Off;

        bool Here() => m.Placed && G.World.Ref.Id == body;
    }

    /// <summary>
    /// Placing a post by ear. Preview, reception and accepting are the matter of the system "posts"; here are objective,
    /// autopilot (T leads all the way) and, after searching for 45 s, a marker. Returns the foot of the post.
    /// </summary>
    /// <param name="place">Place of the mission.</param>
    /// <param name="order">What to put where.</param>
    /// <param name="text">Objective.</param>
    /// <param name="label">Name of the late marker.</param>
    /// <param name="hint">Line of keys while searching.</param>
    public virtual async GameTask<DVec3> PlaceByEar(string place, PostOrder order, string text, string label, Txt hint = default)
    {
        Alive();
        if (G.Get<IPosts>("posts") is not { } posts || Eva is not { } eva) return order.Best() ?? G.View.Pos;
        if (!posts.Has(order.Id))
        {
            await OnFoot(place);
            await ReceiverOn();
            Alive();
            double searching = 0, alone = 0;
            DVec3? spare = null;
            // If there is no place at all, the one where the player stands will do: nobody gets stuck.
            Func<DVec3?> best = () =>
            {
                if (order.Best() is { } found)
                {
                    alone = 0;
                    return found;
                }
                return alone > 6 && eva.Active ? spare ??= eva.Pos : null;
            };
            var placing = posts.Place(order with { Best = best });
            _off.Add(placing.Cancel);
            Func<string?> keys = () =>
                Listener?.On != true ? Loc.L("N  Horcher einschalten", "N  switch on the Listener")
                : placing.Word is null ? Loc.L("F  gedrückt halten", "F  hold")
                : hint.Now ?? (order.Sound.Tone
                    ? Loc.L("Geh dahin, wo der Ton am klarsten klingt", "Go to where the tone is clearest")
                    : Loc.L("Geh dahin, wo der Herzschlag am klarsten ist", "Go to where the heartbeat is clearest"));
            while (!placing.Done)
            {
                await OnFoot(place);
                Goal(new Goal { Kind = "walk", Id = order.Id, Pos = best, R = 2, Close = true });
                Objective(text, keys);
                var marked = false;
                await Until(() =>
                {
                    alone += story.Dt;
                    if (!marked && (searching += story.Dt) > 45)
                    {
                        marked = true;
                        Marker("goal", best, label, "goal", 4);
                    }
                    return placing.Done || !eva.Active;
                });
                Marker("goal", null);
            }
            Objective();
            Goal(new Goal { Kind = "wait" });
            await Until(() => eva.Clip is null, 5);
        }
        return posts.At(order.Id) ?? order.Best() ?? eva.Pos;
    }
}
