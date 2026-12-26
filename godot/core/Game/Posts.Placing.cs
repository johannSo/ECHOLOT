using System.Text.Json.Nodes;
using Echolot.Core.Maths;

namespace Echolot.Core.Game;

// Setting up a post: the preview follows the view, the Listener gets clearer towards the best place.
public sealed partial class Posts
{
    /// <summary>The post offered in free exploration is being placed.</summary>
    private bool _free;
    private DVec3? _aim;

    /// <summary>What is being placed now.</summary>
    public PostSession? Session { get; private set; }
    public IPlacing? Placing => Session;
    /// <summary>The preview is to be seen.</summary>
    public bool PreviewShown => Session is { Live: true, Close: false } && Eva?.Clip is null;

    IPlacing IPosts.Place(PostOrder order) => Place(order);

    public PostSession Place(PostOrder order)
    {
        Session?.Cancel();
        _free = false;
        var s = new PostSession(g, order, End);
        if (Has(order.Id))
        {
            s.Done = true;
            return s;
        }
        Session = s;
        g.Events.Emit("post", new PostEvent(order.Id, "start", order.Best()));
        return s;
    }

    private void End(PostSession s)
    {
        if (Session != s) return;
        if (g.Get<Receiver>("receiver") is { } receiver && receiver.Source == s.Source) receiver.Source = null;
        if (s.Circle is not null) _kept.Add(s.Circle);
        s.Circle = null;
        s.Live = false;
        g.Ui?.Marker("post_wort", null);
        Session = null;
        if (!_free) return;
        _free = false;
        _aim = null;
        g.Ui?.Marker("post_frei", null);
        Story?.SetObjective();
    }

    private void GiveUpOffer()
    {
        if (_free) Session?.Cancel();
    }

    /// <summary>Free exploration: this world still lacks a post.</summary>
    public IPlacing? Offer(string body)
    {
        if (Story is not { Done: true } story || !PostRules.Worlds.Contains(body) || body != g.World.Ref.Id || Has(body) || Session is not null || g.Ground is null) return null;
        var eva = Eva!;
        var center = g.Ship.Landed && eva.Pos.DistanceTo(g.Ship.Pos) < 80 ? g.Ship.Pos : eva.Pos;
        if (Aim() is null) return null;
        var s = Place(new PostOrder(body, body, PostRules.KindOf(body), Aim, new PostSound(5)));
        _free = true;
        var name = Loc.L($"Horchposten {Count + 1} von {Total}", $"Listening post {Count + 1} of {Total}");
        g.Get<Receiver>("receiver")?.Toggle(true);
        g.Ui?.Marker("post_frei", new MarkerDef(() => _aim, name, "goal", 5));
        story.SetObjective(name, Loc.L("Aufstellen, wo der Herzschlag am klarsten ist   ·   N  Horcher", "Set it up where the heartbeat is clearest   ·   N  Listener"));
        return s;

        DVec3? Aim() => _aim = g.World.Ref.Id == body ? Spot(center, 5) : null;
    }

    private void Put()
    {
        if (Session is not { } s || Eva is not { } eva || Records is not { } records) return;
        var free = _free;
        var record = new JsonObject { ["body"] = s.Order.Body };
        SetPlace(record, s.Goal, g.Ground!);
        record["h"] = s.Heading;
        record["k"] = s.Kind;
        records[s.Id] = record;
        s.Pos = s.Goal;
        s.Done = true;
        s.Word = null;
        s.Level = 1;
        End(s);
        Show(s.Id, 0);
        g.Events.Emit("post", new PostEvent(s.Id, "placed", s.Goal));
        Story?.Autosave();
        _ = eva.PlayClip("interact");
        if (!free) return;
        var n = Count;
        g.Ui?.Notify(Loc.L($"Horchposten {n} von {Total} steht.", $"Listening post {n} of {Total} is up."));
        if (n == Total) _ = g.Ui?.Title(Loc.L("Elf Horchposten", "Eleven listening posts"), Loc.L("Das Sonnensystem hört zu.", "The solar system is listening."), 6);
    }

    /// <summary>
    /// With a crew: whoever carries hears worse as long as somebody else nearby can listen ahead (CREW.md 6.1). The place itself stays the same.
    /// </summary>
    public bool Aided
    {
        get
        {
            if (g.Crew is not { } crew || Eva is not { } eva || g.Mode != "eva") return false;
            var active = crew.Active;
            for (var i = 0; i < active.Count; i++)
            {
                var m = active[i];
                if (!m.Me && m.Body is { Dive: false } body && m.Station != Crew.Station.Down && body.Pos.DistanceTo(eva.Pos) < 150) return true;
            }
            return false;
        }
    }

    // ---------- Loop ----------

    public void Update(double dt)
    {
        if (dt > 0) Grow(dt);
        if (Session is not { } s) return;
        var eva = Eva;
        var receiver = g.Get<Receiver>("receiver");
        s.Live = g.Mode == "eva" && eva?.Active == true && g.Ground is not null && g.World.Ref.Id == s.Order.Body;
        if (!s.Live)
        {
            if (receiver?.Source == s.Source) receiver.Source = null;
            s.Level = 0;
            if (s.Shown != "") g.Ui?.Marker("post_wort", null);
            s.Shown = "";
            return;
        }
        if (dt <= 0) return;
        var best = s.Order.Best();
        if (receiver is not null) receiver.Source = s.Source;
        if (best is { } b && !(s.Cleared is { } cleared && cleared.DistanceToSq(b) <= 0.25)) ClearRocks(s, b);
        Preview(s, eva!, best, dt);
        Tell(s);
    }

    private void ClearRocks(PostSession s, in DVec3 best)
    {
        var rocks = g.Get<IRocks>("rocks");
        if (s.Circle is not null) rocks?.Include(s.Circle);
        s.Cleared = best;
        s.Circle = rocks?.Exclude(best, 1.4);
    }

    /// <summary>The preview follows the view on the ground, a few metres ahead.</summary>
    private void Preview(PostSession s, Eva eva, DVec3? best, double dt)
    {
        var size = PostRules.Size(s.Kind);
        var up = eva.Up;
        var ahead = MathX.Clamp(eva.Pitch < -0.05 ? 1.69 / Math.Tan(-eva.Pitch) : 9, 2, size.Ahead);
        s.Since += dt;
        var p = eva.Pos.AddScaled(eva.Fwd, ahead);
        if (s.Since > 0.4 || (s.Since > 0.08 && PostRules.Flat(p, s.Last) > 0.06) || s.Fresh)
        {
            s.Since = 0;
            s.Last = p;
            Choose(s, eva, best, ahead);
        }
        if (s.Fresh)
        {
            s.Pos = s.Goal;
            s.Quat = s.GoalQuat;
            s.Fresh = false;
        }
        var f = 1 - Math.Exp(-16 * dt);
        s.Pos = s.Pos.Lerp(s.Goal, f);
        s.Quat = s.Quat.Slerp(s.GoalQuat, f);
        s.Hand = s.Pos.AddScaled(up, 1);
        s.Top = s.Pos.AddScaled(up, Math.Min(size.High, 2.3));
        s.Level = best is { } b ? PostRules.Loud(PostRules.FromWay(b, eva.Pos, s.Goal, up)) : 0;
        s.Source.Strength = s.Level * (Aided ? 0.4 : 1);
        s.Ok = MathX.Damp(s.Ok, s.Word is null ? 1 : 0, 9, dt);
    }

    private void Tell(PostSession s)
    {
        var word = s.Close ? "" : s.Word ?? "";
        if (word == s.Shown) return;
        s.Shown = word;
        g.Ui?.Marker("post_wort", word == "" ? null : WordAt(s, word));
    }

    /// <summary>A method of its own, because Tell runs in every frame and the lambda captures s.</summary>
    private static MarkerDef WordAt(PostSession s, string word) => new(() => s.Top, word, "goal", Edge: false, Bare: true);

    /// <summary>
    /// Finds the place of the preview: ahead; close to the best place it moves to the next point that will do.
    /// </summary>
    private void Choose(PostSession s, Eva eva, DVec3? best, double ahead)
    {
        var up = eva.Up;
        var top = eva.Pos.Length - g.World.Ref.R + 2.4;
        var fwd = eva.Fwd;
        var right = fwd.Cross(up);
        var (east, north) = MathX.EastNorth(up);
        _ground.Gather(eva.Pos, 9);
        var close = best is { } near && PostRules.FromWay(near, eva.Pos, s.Last, up) <= s.Order.Accept;
        s.Heading = Math.Atan2(fwd.Dot(east), fwd.Dot(north));
        string? first = null;
        for (var i = 0; i < (close ? 13 : 1); i++)
        {
            // Twice in between: the best place itself.
            var chosen = i is 1 or 12;
            if (Candidate(i, chosen) is not { } p) continue;
            var reason = _ground.KeepOff(p);
            var bad = _ground.Check(ref p, s.Kind, top);
            // The place the story has chosen always counts: nobody ever stands there without a way out.
            if (!(chosen && _ground.Bad < 3)) reason ??= bad;
            reason ??= _ground.Blocked(p, s.Kind, s.Id, !chosen);
            if (reason is null && Math.Abs(p.Length - eva.Pos.Length) > 2) reason = Loc.L("Zu steil", "Too steep");
            if (i == 0) first = reason;
            else if (reason is not null) continue;
            else first = null;
            s.Goal = p;
            s.GoalQuat = MathX.LookQuat(fwd, _ground.Normal);
            if (i > 0 || reason is null || !close) break;
        }
        s.Close = first is not null && _ground.KeepOff(s.Goal) is not null;
        s.Word = first ?? (close ? null : Loc.L("Zu leise", "Too faint"));

        DVec3? Candidate(int i, bool chosen)
        {
            if (chosen)
            {
                var q = PostRules.Flat(best!.Value, eva.Pos);
                if (q > ahead + 3 || (i == 1 && (q < 1.4 || (best.Value - eva.Pos).Dot(fwd) < 0))) return null;
                return best.Value;
            }
            if (i == 0) return eva.Pos.AddScaled(fwd, ahead);
            var j = i - 1;
            var a = ((j & 1) != 0 ? 1 : -1) * Math.Ceiling(j / 2.0) * 0.3;
            var d = (j % 3) switch { 0 => ahead * 0.72, 1 => ahead, _ => ahead * 1.25 };
            return eva.Pos.AddScaled(fwd, Math.Cos(a) * d).AddScaled(right, Math.Sin(a) * d);
        }
    }
}
