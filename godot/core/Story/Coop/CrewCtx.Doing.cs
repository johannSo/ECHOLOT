using System.Text.Json.Nodes;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Story.Coop;

/// <summary>Something to pick up (<see cref="CrewCtx.Haul"/>), with the options of <see cref="CrewCtx.Use(string, string, Func{DVec3?}, string, double, double, string, string, string, string)"/>.</summary>
public sealed record PickUp(string Id, Func<DVec3?> Pos, string Label)
{
    public double Hold { get; init; } = 0.8;
    public double Radius { get; init; } = 2.6;
    public string? Text { get; init; }
    public string? Clip { get; init; }
    public string? Mark { get; init; }
    /// <summary>Only whoever has this key can do it.</summary>
    public string? Only { get; init; }
    /// <summary>Shows it on the ground while nobody has it.</summary>
    public Func<Prop?>? Lay { get; init; }
}

// Using, scanning, fighting, building, carrying.
public sealed partial class CrewCtx
{
    private JsonObject PostRecords
    {
        get
        {
            if (S.Flags["posts"] is not JsonObject all) S.Flags["posts"] = all = [];
            return all;
        }
    }

    private JsonObject? PostRecord(string id) => (S.Flags["posts"] as JsonObject)?[id] as JsonObject;

    public override GameTask Use(string place, string id, Func<DVec3?> pos, string label,
        double hold = 0.8, double radius = 2.6, string? text = null, string? clip = null, string? mark = null) =>
        Use(place, id, pos, label, hold, radius, text, clip, mark, only: null);

    /// <summary>Using something at a place: the first one counts; only they are seen to move. Key: use_ + id.</summary>
    /// <param name="only">Only whoever has this key can do it (carrier); if it is taken back, the waiting ends.</param>
    public async GameTask Use(string place, string id, Func<DVec3?> pos, string label,
        double hold = 0.8, double radius = 2.6, string? text = null, string? clip = null, string? mark = null, string? only = null)
    {
        var c = Crew;
        var key = KeyOf("use", id);
        if (G.Get<Interact>("interact") is not { } interact || c.Rec(key) is not null) return;
        var goal = new Goal { Kind = "use", Id = id, Pos = pos, R = radius };
        Items.Add(id);
        interact.Add(new Interactable(id, pos, radius, () => label, () => c.Claim(key))
        {
            Hold = hold, Enabled = () => Eva?.Locked != true && !Claimed(key) && (only is null || Mine(only)),
        });
        await Track(() =>
        {
            if (Due(key) is not null) return true;
            if (only is null) return false;
            if (c.Host) Orphan(only);
            return c.Rec(only) is null;
        }, place, () => goal, text ?? label, mark: new TrackMark(pos, mark ?? label));
        interact.Remove(id);
        Items.Remove(id);
        Objective();
        Goal(new Goal { Kind = "wait" });
        if (clip is not null && Mine(key) && Eva is { Active: true } eva) await Ext(eva.PlayClip(clip), 6);
    }

    /// <summary>Holding F without a place: all see the display, the first one counts. Key: press_ + id.</summary>
    public override async GameTask Press(string id, string label, double hold = 1, string[]? modes = null, string? text = null)
    {
        var c = Crew;
        var key = KeyOf("press", id);
        if (G.Get<Interact>("interact") is not { } interact || c.Rec(key) is not null) return;
        Items.Add(id);
        interact.Add(new Interactable(id, () => G.View.Pos, 1e9, () => label, () => c.Claim(key))
        {
            Anywhere = true, Hold = hold, Modes = modes ?? ["flight"], Enabled = () => !Claimed(key),
        });
        Goal(new Goal { Kind = "use", Id = id });
        if (text is not null) Objective(text, Loc.L("F  gedrückt halten", "F  hold"));
        await Until(() => Due(key) is not null);
        interact.Remove(id);
        Items.Remove(id);
        if (text is not null) Objective();
        Goal(new Goal { Kind = "wait" });
    }

    /// <summary>The first one to finish the scan counts; then all know it. Key: scan_ + id.</summary>
    public override async GameTask Scan(ScanTask p, double timeout = double.PositiveInfinity, string? place = null)
    {
        var c = Crew;
        var scan = G.Get<Scan>("scan");
        var key = KeyOf("scan", p.Id);
        var goal = new Goal { Kind = "scan", Id = p.Id, Pos = p.Pos, R = p.Range };
        var text = p.Text ?? Loc.L($"Vermessen: {p.Label}", $"Scan: {p.Label}");
        var hint = p.Hint ?? Loc.L("R  halten und Ziel in der Bildmitte behalten", "R  hold and keep the target centred");
        var kind = p.Life ? "life" : "poi";
        var said = false;
        double t = 0;
        if (c.Rec(key) is null)
        {
            if (scan is not null && !scan.Has(p.Id))
            {
                scan.Add(new ScanPoint { Id = p.Id, Pos = p.Pos, Radius = p.Radius, Range = () => p.Range, Label = () => p.Label, Log = p.Log, Life = p.Life, Time = p.Time });
                AtEnd(() => scan.Remove(p.Id));
            }
            if (place is not null)
            {
                await Track(Done, place, () => goal, text, hint, new TrackMark(p.Pos, p.Label, kind, "scan", true));
            }
            else
            {
                Goal(goal);
                Marker("scan", p.Pos, p.Label, kind, 0, true);
                Objective(text, hint);
                await Until(Done);
                Marker("scan", null);
            }
        }
        scan?.Remove(p.Id);
        scan?.Done.Add(p.Id);
        Objective();
        Unlock(p.Log);
        Goal(new Goal { Kind = "wait" });

        bool Done()
        {
            if (Due(key) is not null) return true;
            if (!said && scan?.Has(p.Id) != false)
            {
                said = true;
                c.Claim(key);
            }
            return (t += S.Dt) > timeout && Force(key);
        }
    }

    /// <summary>Listener on for all: whoever has not done it after 20 s gets it switched on. Key: horcher.</summary>
    public override async GameTask ReceiverOn()
    {
        if (Listener is not { } listener) return;
        if (!listener.On && Crew.Rec("horcher") is null)
        {
            Goal(new Goal { Kind = "receiver" });
            Objective(Loc.L("Horcher einschalten", "Switch on the Listener"), Loc.L("N  Horcher", "N  Listener"));
        }
        await Once("horcher", () => listener.On, By.All, 20);
        if (!listener.On) listener.Toggle(true);
        Objective();
    }

    /// <summary>In a crew taking a bearing needs a key.</summary>
    public override GameTask<bool> Listen(SoundSource source, double seconds, string text,
        double cone = 0.2, string? label = null, double timeout = 150, string? mark = null, string? hint = null) =>
        throw new NotSupportedException("Listen needs a key in a crew");

    /// <summary>Taking a bearing: one helmet or head is enough.</summary>
    public async GameTask Listen(string key, SoundSource source, double seconds, string text,
        double cone = 0.2, string? label = null, double timeout = 150, string? mark = null, string? hint = null, By by = By.Any, Func<double>? rate = null)
    {
        await ReceiverOn();
        Source(source);
        var listener = Listener;
        Goal(new Goal { Kind = "aim", Pos = source.Pos, R = cone * 0.5 });
        Objective(text, hint ?? Loc.L("Blick auf den stärksten Ausschlag richten", "Look towards the strongest reading"));
        if (mark is not null) Marker("aim", source.Pos, mark, "target");
        await Keep(key, () => listener is null || listener.Angle < cone, seconds, label ?? Loc.L("Peilung", "Bearing"), by, timeout, rate: rate);
        Marker("aim", null);
        Objective();
        Goal(new Goal { Kind = "wait" });
    }

    // ---------- Machines ----------

    /// <summary>Shutting down a prospector. Key: off_ + machine, counts as soon as it is off for anybody, and then for all.</summary>
    public override async GameTask<bool> Fight(string place, IMachine? m, string? text = null, string? label = null, Func<bool>? optional = null)
    {
        if (m is null || Eva is not { } eva) return true;
        var c = Crew;
        var key = KeyOf("off", m.Id);
        var body = Places.Get(place).Body;
        var walk = new Goal { Kind = "walk", Id = m.Id, Pos = () => Here() ? m.Pos : null, R = 5 };
        var beam = new Goal { Kind = "scan", Id = m.Id, Pos = () => Here() ? m.Horn : null, R = 8 };
        await Track(() =>
        {
            if (m.Off && c.Rec(key) is null && !Claimed(key)) c.Claim(key);
            if (Due(key) is not null) return true;
            if (eva.Active && !m.Awake && !m.Off && Here()) G.Get<IMachines>("machines")?.Wake(m.Id);
            return optional?.Invoke() == true;
        }, place, () => m.Open && Here() && m.Horn.DistanceTo(eva.Pos) < 12 ? beam : walk,
            text ?? Loc.L("Den Schürfer abschalten", "Shut down the prospector"),
            Txt.Live(() => m.Pos.DistanceTo(eva.Pos) < 25 ? Schuerfer.Hint(G, m) : null),
            // Close to it the display at the horn takes over.
            new TrackMark(beam.Pos!, label ?? Loc.L("Schürfer", "Prospector"), "target", Min: 12));
        Objective();
        Goal(new Goal { Kind = "wait" });
        if (c.Rec(key) is not null) Still(m);
        return m.Off;

        bool Here() => m.Placed && G.World.Ref.Id == body;
    }

    /// <summary>A machine nobody has to fight: whoever shuts it down does so for all.</summary>
    public void Shared(IMachine m, Action off) => Aside(KeyOf("off", m.Id), () => m.Off, _ =>
    {
        Still(m);
        off();
    });

    /// <summary>By the key the machine is off: here as well, in case its state has not arrived yet.</summary>
    private void Still(IMachine machine)
    {
        if (machine is not Prospector { Off: false } x) return;
        x.Hits = x.Need;
        x.Off = true;
        x.Awake = x.Open = false;
        x.Phase = MachinePhase.Off;
        x.Dead = 0;
        x.Ring = -1;
        x.V = x.Turn = 0;
        x.Changed();
        G.Events.Emit("machine", new MachineEvent(x.Id, "off", x.Hits, x.Pos));
    }

    // ---------- Posts ----------

    public override GameTask<DVec3> PlaceByEar(string place, PostOrder order, string text, string label, Txt hint = default) =>
        PlaceByEar(place, order, text, label, hint, carrier: null);

    /// <summary>
    /// A post by ear: it is set up by whoever carries it, the others go ahead and listen. Then it stands at the same place
    /// for all. If the carrier vanishes, it ends without a post: check the key post_ + id.
    /// </summary>
    /// <param name="carrier">Key of picking it up; null = anybody.</param>
    public async GameTask<DVec3> PlaceByEar(string place, PostOrder order, string text, string label, Txt hint = default, string? carrier = null)
    {
        var c = Crew;
        var id = order.Id;
        var key = KeyOf("post", id);
        if (G.Get<IPosts>("posts") is not { } posts || Eva is not { } eva) return order.Best() ?? G.View.Pos;
        // Only the carrier sets it up, and only where it is looked for. If they report something impossible, the post stands at the best place after 3 s.
        Func<double[], bool> good = v => order.Best() is { } b ? FreePosts.Good(v, order.Body, b, 400) : FreePosts.Good(v, Places.Get(place), 3000);
        Func<int, bool> may = slot => carrier is null || c.Rec(carrier)?.Slot == slot;
        c.Guard(key, good);
        if (c.Rec(key) is null) await new Search(this, posts, eva, order, key, carrier, label, good, may).Run(place, text, hint);

        if (c.Rec(key)?.V is { } v && FreePosts.Good(v, order.Body) && !(Mine(key) && posts.Has(id)))
        {
            // Two at once: the other one was earlier.
            if (posts.Has(id) && Claimed(key)) posts.Take(id);
            PostRecords[id] = NewRecord(order.Body, order.Kind, v);
            if (!Fast) G.Events.Emit("post", new PostEvent(id, "placed", posts.At(id)));
        }
        // If the host changes afterwards and the new one has chosen another place, all follow.
        _ = Bg(Until(() =>
        {
            if (c.Rec(key)?.V is { } w && FreePosts.Good(w, order.Body)) Move(posts, id, w);
            return false;
        }));
        await Until(() => eva.Clip is null, 5);
        return posts.At(id) ?? order.Best() ?? eva.Pos;
    }

    /// <summary>Entry of the save game for a post at these numbers (<see cref="FreePosts.Good(IReadOnlyList{double}, string, DVec3?, double)"/>).</summary>
    internal static JsonObject NewRecord(string body, string kind, double[] v)
    {
        var record = new JsonObject { ["body"] = body, ["lat"] = v[0], ["lon"] = v[1], ["h"] = v[2], ["k"] = kind };
        if (v[3] != 0) record["y"] = v[3];
        return record;
    }

    private void Move(IPosts posts, string id, double[] w)
    {
        if (PostRecord(id) is not { } r || r["lat"].Number() is not { } lat) return;
        if (Math.Abs(w[0] - lat) + Math.Abs(w[1] - (r["lon"].Number() ?? 0)) > 1e-7 || Math.Abs(w[3] - (r["y"].Number() ?? 0)) > 0.01) posts.Shift(id, w[0], w[1], w[2], w[3]);
    }

    /// <summary>Searching the place for a post together, until the host has decided it.</summary>
    private sealed class Search(CrewCtx c, IPosts posts, IEva eva, PostOrder order, string key, string? carrier, string label, Func<double[], bool> good, Func<int, bool> may)
    {
        private IPlacing? _placing;
        private DVec3? _spare;
        private double _t, _alone, _odd;
        private bool _said, _late;

        private ICrew Crew => c.Crew;
        private bool Mine => carrier is null || c.Mine(carrier);

        private DVec3? Best()
        {
            if (order.Best() is { } found)
            {
                _alone = 0;
                return found;
            }
            // If there is no place at all, the one where the player stands will do: nobody gets stuck.
            return _alone > 6 && eva.Active ? _spare ??= eva.Pos : null;
        }

        public async GameTask Run(string place, string text, Txt hint)
        {
            var put = new Goal { Kind = "walk", Id = order.Id, Pos = Best, R = 2, Close = true };
            var help = new Goal { Kind = "walk", Id = "hinhoeren", Pos = Best, R = 5, Close = true };
            SoundSource? sound = null;
            if (!Mine) c.Source(sound = new SoundSource { Pos = Best, Voices = order.Sound.Voices, Strength = Strength(), Omni = true, Tone = order.Sound.Tone });
            if (c.Listener is { On: false } listener) listener.Toggle(true);
            await c.Track(() =>
            {
                if (sound is not null) sound.Strength = Strength();
                return Done();
            }, place, () => Mine ? put : help, Txt.Live(() => Mine ? text : Loc.L("Vorausgehen und hinhören", "Go ahead and listen")), Txt.Live(() => Hint(hint)));
            c.Marker("klar", null);
            if (_placing is { Done: false }) _placing.Cancel();
            c.Objective();
            c.Goal(new Goal { Kind = "wait" });
        }

        private double Strength() => Math.Min(1, 0.07 + 0.93 * Math.Exp(-Math.Pow((Best() is { } b && eva.Active ? b.DistanceTo(eva.Pos) : double.PositiveInfinity) / 11, 1.15)));

        private string? Hint(Txt hint)
        {
            if (c.Listener?.On != true) return Loc.L("N  Horcher einschalten", "N  switch on the Listener");
            var mine = Mine;
            if (mine && _placing is { Word: null }) return Loc.L("F  gedrückt halten", "F  hold");
            if (mine && posts.Aided)
            {
                return Loc.L("Mit der Last hörst du schlecht. Bei wem der Bogen am Namen voll ist, da ist es klar",
                    "Carrying, you can't hear well. Where a friend's arc by the name is full, it is clear");
            }
            if (!mine && c.Listener.Level > 0.62) return Loc.L("Hier ist es klar. K  Marke setzen", "It is clear here. K  set a mark");
            return hint.Now ?? (order.Sound.Tone
                ? Loc.L("Geh dahin, wo der Ton am klarsten klingt", "Go to where the tone is clearest")
                : Loc.L("Geh dahin, wo der Herzschlag am klarsten ist", "Go to where the heartbeat is clearest"));
        }

        private bool Done()
        {
            if (c.Due(key, By.Any, (v, slot) => may(slot) && good(v)) is not null) return true;
            var dt = c.S.Dt;
            if (Crew.Host && First() is { } bad && (_odd += dt) > 3 && Settle(bad)) return true;
            if (carrier is not null)
            {
                if (Crew.Rec(carrier) is null) return true;
                if (Crew.Host) c.Orphan(carrier);
            }
            _alone += dt;
            _t += dt;
            if (_t > 45 && !_late)
            {
                _late = true;
                c.Marker("klar", Best, label, "goal", 4);
            }
            if (Mine && eva.Active) Put();
            if (_said) Agree();
            return false;
        }

        /// <summary>The first one who may report a place and does.</summary>
        private int? First()
        {
            var claims = Crew.Claims(key);
            for (var i = 0; i < claims.Count; i++) if (may(claims[i])) return claims[i];
            return null;
        }

        private bool Settle(int slot)
        {
            if (Best() is not { } b || c.G.Terrain is not { } terrain) return false;
            var (lat, lon) = MathX.DirToLatLon(b);
            Crew.Settle(key, new Rec(slot, [lat, lon, 0, b.Length - c.G.World.Ref.R - terrain.HeightAt(b)]));
            return true;
        }

        private void Put()
        {
            if (_placing is null)
            {
                var placing = _placing = posts.Place(order with { Best = Best });
                c.AtEnd(placing.Cancel);
            }
            if (!_placing.Done || _said || c.PostRecord(order.Id) is not { } r || r["lat"].Number() is not { } lat) return;
            _said = true;
            Crew.Claim(key, lat, r["lon"].Number() ?? 0, r["h"].Number() ?? 0, r["y"].Number() ?? 0);
        }

        /// <summary>Two have set it up at once and the host is silent just now: until it decides, the place of the lowest number counts for all.</summary>
        private void Agree()
        {
            int? lowest = null;
            var claims = Crew.Claims(key);
            for (var i = 0; i < claims.Count; i++) if (may(claims[i]) && (lowest is null || claims[i] < lowest)) lowest = claims[i];
            if (lowest is not { } slot || slot == Crew.Me || Crew.Said(key, slot) is not { } v) return;
            if (good(v) && FreePosts.Good(v, order.Body)) c.Move(posts, order.Id, v);
        }
    }

    // ---------- Carrying ----------

    /// <summary>The carrier has gone or does not move: the host puts the thing back where it was.</summary>
    private void Orphan(string key)
    {
        var c = Crew;
        if (c.Rec(key) is not { } r || r.Slot == c.Me) return;
        foreach (var m in c.Members)
        {
            if (m.Slot != r.Slot) continue;
            if (m.Lost || m.Away) c.Revoke(key);
            return;
        }
        c.Revoke(key);
    }

    /// <summary>
    /// Picking something up, carrying it, bringing it to its place. If the carrier goes, it lies there again and the next
    /// one can.
    /// </summary>
    /// <param name="load">"quelle", "antenne" or "batterie" (<see cref="Carry"/>).</param>
    /// <param name="done">Key that counts when it is at its place.</param>
    /// <param name="bring">Gets the key of picking it up.</param>
    /// <param name="picked">The first time somebody has it.</param>
    public async GameTask Haul(string place, string load, PickUp pick, string done, Func<string, GameTask> bring, Action? picked = null)
    {
        var c = Crew;
        var up = KeyOf("use", pick.Id);
        var first = true;
        bool? mine = null;
        Urge = () => mine is null ? 0 : mine.Value ? 1 : -1;
        // Catching up.
        if (c.Rec(done) is not null) await bring(up);
        while (c.Rec(done) is null)
        {
            mine = null;
            var lying = c.Rec(up) is null ? pick.Lay?.Invoke() : null;
            await Use(place, pick.Id, pick.Pos, pick.Label, pick.Hold, pick.Radius, pick.Text, pick.Clip, pick.Mark, pick.Only);
            if (lying is not null) lying.Shown = false;
            mine = Mine(up);
            if (mine == true) S.Carry.Take(load);
            if (first)
            {
                first = false;
                if (!Fast) picked?.Invoke();
            }
            await bring(up);
            if (mine == true && S.Carry.Held == load) S.Carry.Drop();
            await Until(() => true);
        }
        Urge = () => 0;
    }

    /// <summary>Something somebody has in their hands already (from the stage before), or that the first one outside gets after loading; key use_ + id.</summary>
    public async GameTask Bear(string place, string load, string id, string done, Func<string, GameTask> bring)
    {
        var c = Crew;
        var up = KeyOf("use", id);
        var carry = S.Carry;
        double t = 0;
        if (c.Rec(done) is not null) await bring(up);
        while (c.Rec(done) is null)
        {
            await OnFoot(place);
            await Once(up, () => carry.Held == load || ((t += S.Dt) > 4 && Out));
            if (Mine(up))
            {
                if (carry.Held != load) carry.Take(load);
            }
            else if (carry.Held == load)
            {
                carry.Drop();
            }
            await bring(up);
            if (carry.Held == load) carry.Drop();
            await Until(() => true);
        }
    }
}
