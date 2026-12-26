using System.Text.Json.Nodes;
using Echolot.Core.Maths;
using Echolot.Core.Story;

namespace Echolot.Core.Game;

/// <summary>What the mast is doing ("steht", "kippt", "liegt", "hebt" in the browser version).</summary>
public enum MastPose { Stands, Falls, Lies, Rises }

/// <summary>
/// Port of src/game/storm.ts: gust front on Titan against a mast with three anchors. Contract: docs/ACTION.md. It counts only
/// while the player is outside. This file: what the story calls, save game, clock. Storm.Mast.cs: how the mast moves, push,
/// front. Numbers: <see cref="StormRules"/>.
/// </summary>
/// <remarks>
/// The picture draws the front from <see cref="Look"/> and anchors and ropes from <see cref="Rig"/>; the mast itself is the post
/// (<see cref="PostView.Turn"/>, <see cref="PostView.Foot"/>). The sound reads <see cref="Gust"/>, <see cref="Heat"/> and the
/// event "storm".
/// </remarks>
public sealed partial class Storm(GameCore game) : IStorm
{
    /// <summary>Here stands the mast of the story.</summary>
    private const string Post = "titan";

    private readonly GameCore g = game;
    private readonly bool[] _fixed = new bool[3];
    private readonly List<DVec3> _anchors = [];
    private string _id = Post;
    /// <summary>Seconds since Begin, and when the front arrives.</summary>
    private double _t, _wait = StormRules.Wait;
    /// <summary>Extra speed of the clock.</summary>
    private double _rush;
    /// <summary>Clock of the gusts: runs always.</summary>
    private double _clock;
    /// <summary>Seconds until anchors of a standing mast are looked for again.</summary>
    private double _seen;
    /// <summary>Radius of the surface of the methane.</summary>
    private double _sea;
    private bool _fell, _creaked;

    public string Name => "storm";
    public string Phase { get; private set; } = "aus";
    public double Left { get; private set; }
    public bool Fallen { get; private set; }
    /// <summary>Anchor that has to be set anew after the fall.</summary>
    public int? Loose { get; internal set; }
    public IReadOnlyList<DVec3> Anchors => _anchors;
    public IReadOnlyList<bool> Fixed => _fixed;
    public bool Done => Phase == "vorbei" && !Fallen && Loose is null && Pose == MastPose.Stands && g.Crew?.Ropes.Creak is null;
    /// <summary>For the music, 0…1.</summary>
    public double Heat { get; private set; }
    /// <summary>Wind at the mast, 0…1 (sound, picture).</summary>
    public double Gust { get; private set; }
    /// <summary>Foot of the mast (true position).</summary>
    public DVec3 Mast { get; private set; }
    /// <summary>Direction of the wind, true and horizontal: from the sea to the land.</summary>
    public DVec3 Dir { get; private set; }

    /// <summary>Where the wind blows to at a place: from the open methane. Without a sea: over the mast towards the ship.</summary>
    public static DVec3 WindFrom(GameCore g, in DVec3 mast) => StormGround.WindFrom(g, mast);

    private bool AllFixed => _fixed[0] && _fixed[1] && _fixed[2];
    private JsonObject? Flags => g.Get<StorySystem>("story")?.Flags;
    private JsonObject? Saved => Flags?["storm"] as JsonObject;

    public GameTask Init()
    {
        g.Events.On<PostEvent>("post", e =>
        {
            if (e.Kind == "taken" && e.Id == _id && Phase == "aus")
            {
                Drop();
                Flags?.Remove("storm");
            }
            // Ropes only when the mast is pulled out.
            else if (e.Kind == "placed") _seen = 2.2;
            else if (e.Kind == "moved" && e.Id == _id && _anchors.Count > 0 && e.Pos is { } to) Move(to);
        });
        return GameTask.Completed;
    }

    public void OnRef(string from, string to)
    {
        Phase = "aus";
        Left = Heat = Gust = _out = 0;
        Fallen = false;
        Loose = null;
        Drop();
        Look.Reset();
    }

    // ---------- Story ----------

    /// <summary>
    /// The mast stands: the clock runs. Called again (loaded in the middle of the storm) it begins from the start, with the
    /// same places for the anchors.
    /// </summary>
    public void Begin(in DVec3 mast, double? seconds = null, string? post = null)
    {
        var old = Saved;
        Drop();
        _id = post ?? Post;
        Mast = mast;
        Dir = WindFrom(g, mast);
        if (old is not null && old["p"].Text() == _id && Vector(old["m"]) is { } was && Vectors(old["a"]) is { Count: 3 } places && was.DistanceTo(mast) < 0.5) _anchors.AddRange(places);
        else _anchors.AddRange(StormGround.AnchorSpots(g, mast, Dir));
        Array.Fill(_fixed, false);
        Left = _wait = seconds ?? StormRules.Wait;
        _t = 0;
        _fell = _creaked = Fallen = false;
        Loose = null;
        Pose = MastPose.Stands;
        _rush = Lean = _speed = _rise = _out = _seen = 0;
        _sway = _swaySpeed = DVec3.Zero;
        FindSea();
        Look.Reset();
        Phase = "zieht auf";
        g.Crew?.Ropes.Begin();
        Store(0);
        Emit("start");
    }

    /// <summary>Anchor i holds. While the mast lies nothing holds.</summary>
    public bool Set(int i)
    {
        if (i < 0 || i >= _anchors.Count || _fixed[i] || Fallen) return false;
        _fixed[i] = true;
        if (Loose == i) Loose = null;
        Store();
        Emit("anchor", i);
        return true;
    }

    /// <summary>Mast up again: pulling it up tightens the other anchors, only the loose one has to be set anew.</summary>
    public bool Raise()
    {
        if (!Fallen) return false;
        Fallen = false;
        Pose = MastPose.Rises;
        _rise = 0;
        _from = Lean;
        for (var i = 0; i < 3; i++) if (i != Loose) _fixed[i] = true;
        Store();
        Emit("raise");
        return true;
    }

    /// <summary>The story is done: the storm dies down softly, mast, anchors and ropes stay.</summary>
    public void End()
    {
        if (Phase == "aus") return;
        Phase = "aus";
        Left = 0;
        _out = 1;
        Fallen = false;
        Loose = null;
        if (Pose != MastPose.Stands)
        {
            Pose = MastPose.Stands;
            Lean = 0;
        }
        Array.Fill(_fixed, true);
        Store(1);
    }

    /// <summary>
    /// The mast had to make way for a ship: new places for the anchors around it. In the middle of the storm the clock begins
    /// from the start.
    /// </summary>
    private void Move(DVec3 to)
    {
        if (Phase != "aus")
        {
            Begin(to, _wait, _id);
            return;
        }
        Drop();
        Around(to);
        Store();
    }

    private void Around(in DVec3 mast)
    {
        Mast = mast;
        Dir = WindFrom(g, mast);
        _anchors.AddRange(StormGround.AnchorSpots(g, mast, Dir));
        FindSea();
    }

    private void Emit(string kind, int? n = null) => g.Events.Emit("storm", new StormEvent(kind, n));

    private void Drop()
    {
        Rig = null;
        g.Get<Posts>("posts")?.Tilt(_id, null);
        _anchors.Clear();
        Lean = 0;
        Pose = MastPose.Stands;
    }

    private void FindSea()
    {
        var terrain = g.Ground;
        _sea = g.World.Ref.R + (terrain?.SeaLevel ?? (terrain is null ? 0 : terrain.HeightAt(Mast.Normalized()) - 2));
    }

    // ---------- Save game: p post, m mast, a places of the anchors, s which hold, o = 1 the storm is over ----------

    private void Store(int? over = null)
    {
        if (Flags is not { } flags) return;
        flags["storm"] = new JsonObject
        {
            ["p"] = _id, ["m"] = Rounded(Mast), ["a"] = new JsonArray([.. _anchors.Select(a => Rounded(a))]),
            ["s"] = new JsonArray([.. _fixed.Select(f => (JsonNode)(f ? 1.0 : 0.0))]), ["o"] = over ?? Saved?["o"].Number() ?? 0.0,
        };
        g.Get<StorySystem>("story")?.Autosave();
    }

    private static JsonArray Rounded(in DVec3 v) => new(Round(v.X), Round(v.Y), Round(v.Z));
    private static double Round(double x) => MathX.Round(x * 1000) / 1000;
    private static DVec3? Vector(JsonNode? node) => node.Numbers(3) is { } v ? new DVec3(v[0], v[1], v[2]) : null;

    private static List<DVec3>? Vectors(JsonNode? node)
    {
        if (node is not JsonArray list) return null;
        var found = new List<DVec3>();
        foreach (var item in list) if (Vector(item) is { } v) found.Add(v);
        return found;
    }

    /// <summary>The post stands already (loaded, or back again): puts anchors and ropes there again.</summary>
    private void Restore()
    {
        if (g.Ground is null || Flags is not { } flags || g.World.Ref.Id != "titan" || !g.SurfaceReady) return;
        var posts = g.Get<IPosts>("posts");
        var saved = Saved;
        // Only a mast has ropes.
        if (flags["posts"]?[saved?["p"].Text() ?? Post]?["k"].Text() is { Length: > 0 } and not "mast") return;
        if (saved is not null)
        {
            if (Vector(saved["m"]) is not { } mast || Vectors(saved["a"]) is not { Count: 3 } places || mast.DistanceTo(g.View.Pos) > 500) return;
            _id = saved["p"].Text() ?? Post;
            Mast = mast;
            _anchors.AddRange(places);
            var held = saved["s"].Numbers(3);
            for (var i = 0; i < 3; i++) _fixed[i] = saved["o"].Number() is > 0 || held?[i] > 0;
            Dir = WindFrom(g, Mast);
            FindSea();
            // Older save game: the post had to make way for a ship.
            if (posts?.At(_id) is { } now && now.DistanceTo(Mast) > 0.5) Move(now);
            return;
        }
        // A post that was given for free in an old save game.
        if (posts?.Has(Post) != true || g.Get<StorySystem>("story")?.Mission?.Id == "m7") return;
        if (posts.At(Post) is not { } at || at.DistanceTo(g.View.Pos) > 500) return;
        _id = Post;
        Around(at);
        Array.Fill(_fixed, true);
        Store(1);
    }

    // ---------- Clock ----------

    public void Update(double dt)
    {
        if (dt <= 0) return;
        _clock += dt;
        if (Phase == "aus")
        {
            Gust = MathX.Damp(Gust, 0, 0.8, dt);
            Heat = 0;
            if (_out > 0) _t += dt;
            if (_anchors.Count == 0 && (_seen -= dt) < 0)
            {
                _seen = 1;
                Restore();
            }
            MoveMast(dt);
            return;
        }
        // With a crew the host's clock counts, and one player outside is enough.
        var crew = g.Crew;
        var led = crew?.Ropes.Sync(this, dt) == true;
        var outside = crew?.AnyOut() ?? g.Mode == "eva";
        var calm = g.Settings.Resist == "ruhig";
        var haste = AllFixed && Phase == "zieht auf" ? StormRules.Haste * MathX.Smoothstep(StormRules.Soon, StormRules.Soon + 7, Left) : 0;
        _rush = MathX.Damp(_rush, haste, 4, dt);
        if (outside && !led) _t += dt * (1 + _rush);
        var a = _t - _wait;
        Left = Math.Max(0, -a);
        if (Phase == "zieht auf" && a >= 0)
        {
            Phase = "da";
            Emit("front");
        }
        if (Phase == "da" && a >= StormRules.Pass)
        {
            Phase = "vorbei";
            Emit("over");
        }
        Gust = Strength(a) * (0.76 + 0.16 * Math.Sin(_clock * 1.9 + Math.Sin(_clock * 0.7) * 2) + 0.08 * Math.Sin(_clock * 5.3 + 1.1));
        Heat = Phase switch
        {
            "zieht auf" => 0.18 + 0.5 * Math.Pow(1 - Left / _wait, 1.5),
            "da" => 1,
            _ => Fallen || Loose is not null ? 0.35 : 0,
        };
        if (outside)
        {
            if (Phase == "da" && !AllFixed) Strain(a, calm);
            if (crew is { Host: true } && Phase != "zieht auf") crew.Ropes.Rule(this, a, dt);
            if (!calm) Push(dt);
        }
        MoveMast(dt);
    }

    /// <summary>An anchor is missing: first it creaks, then the mast falls.</summary>
    private void Strain(double a, bool calm)
    {
        if (!_creaked && a > StormRules.Creak)
        {
            _creaked = true;
            Emit("creak");
        }
        if (!_fell && !calm && a > StormRules.Yield && Pose == MastPose.Stands && (g.Crew is null || g.Crew.Host)) Topple();
    }

    /// <summary>Gusts: rise steeply with the front, then ease off for a long time.</summary>
    private static double Strength(double a) => a < 0
        ? 0.07 * MathX.Smoothstep(-14, -1, a)
        : MathX.Smoothstep(-0.4, 1.3, a) * (1 - 0.8 * MathX.Smoothstep(8.5, StormRules.Pass + 0.5, a)) * (1 - MathX.Smoothstep(StormRules.Pass, StormRules.Pass + 16, a));
}
