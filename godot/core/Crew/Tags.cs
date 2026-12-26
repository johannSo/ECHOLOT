using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.Story;
using Echolot.Core.Ui;

namespace Echolot.Core.Crew;

/// <summary>Name plate over a head, for the picture.</summary>
public sealed class TagView
{
    internal double HiddenShare, SmoothUp, SayLeft, Lit;
    internal int LookAt;
    internal bool Wall, Seen;
    internal readonly Tag Tag = new();

    public string Name { get; internal set; } = "";
    public string Color { get; internal set; } = "";
    /// <summary>As many rings as on the arm of the suit, 1 to 4.</summary>
    public int Rings { get; internal set; } = 1;
    /// <summary>Place of the head in px from the upper left corner, already moved up so that no two plates overlap.</summary>
    public double X { get; internal set; }
    public double Y { get; internal set; }
    /// <summary>0…1 in steps of 0.05; 0 = not to be drawn.</summary>
    public double Opacity { get; internal set; }
    /// <summary>Size, 1 = near.</summary>
    public double Size { get; internal set; } = 1;
    /// <summary>What is the matter, or the distance; "" = nothing.</summary>
    public TextCell Below { get; } = new();
    /// <summary>A phrase above the name, null = none.</summary>
    public string? Phrase { get; internal set; }
    /// <summary>Arc around the rings, 0…1: reception or, with <see cref="Air"/>, what is left to breathe. Null = no arc.</summary>
    public double? Arc { get; internal set; }
    public bool Air { get; internal set; }
    public bool Down { get; internal set; }
    /// <summary>No connection, or away.</summary>
    public bool Pale { get; internal set; }
    /// <summary>Has just set a mark.</summary>
    public bool Bright { get; internal set; }
}

/// <summary>Port of src/crew/tags.ts without the drawing: name plates over the heads of the others (CREW.md 10).</summary>
public sealed class Tags(GameCore g) : ITags
{
    /// <summary>Frames between two looks whether a hill stands in between.</summary>
    private const int LookEvery = 11;
    private const double PhraseTime = 3.2;

    private readonly TagView[] _views = [new(), new(), new(), new()];
    private readonly double[] _levels = new double[CrewTables.Max];
    private readonly List<Tag> _list = [];
    private readonly TagStack _stack = new();
    private int _frame;
    private double _dt;

    public string Name => "tags";

    /// <summary>Size of the picture in px and the unit of the interface; set by the Godot side.</summary>
    public (double Width, double Height, double Rem) Screen { get; set; } = (1280, 720, 16);
    /// <summary>What is on the screen besides; set by the Godot side.</summary>
    public Markers? Markers { get; set; }

    /// <summary>By slot.</summary>
    public IReadOnlyList<TagView> Views => _views;
    /// <summary>Not in quiet moments and not in scenes.</summary>
    public bool On { get; private set; }

    public GameTask Init()
    {
        g.Crew!.OnEvent((from, kind, _) =>
        {
            if (kind is EventKind.Pulse or EventKind.Sonar or EventKind.Power) Tap(from);
        });
        for (var i = 0; i < _views.Length; i++) _views[i].LookAt = i * 4;
        return GameTask.Completed;
    }

    public double Level(int slot) => slot >= 0 && slot < _levels.Length ? _levels[slot] : 0;

    public void Tap(int slot) => _views[slot].Lit = 1;

    public void Say(int slot, string text)
    {
        _views[slot].Phrase = text;
        _views[slot].SayLeft = PhraseTime;
    }

    public void Update(double dt)
    {
        _dt = dt;
        var members = g.Crew!.Members;
        for (var i = 0; i < members.Count; i++) _levels[members[i].Slot] = MathX.Damp(_levels[members[i].Slot], members[i].Lost ? 0 : members[i].Level, 8, dt);
    }

    public void Late(double dt)
    {
        var crew = g.Crew!;
        Markers?.Names.Clear();
        On = !crew.Quiet && g.Mode != "cinematic" && g.Get<StorySystem>("story")?.Cine != true;
        if (!On) return;
        _frame++;
        _list.Clear();
        foreach (var v in _views) v.Seen = false;
        var toCamera = g.View.Quat.Inverse();
        for (var i = 0; i < crew.Members.Count; i++)
        {
            var m = crew.Members[i];
            if (Spot(m) is { } p) Place(_views[m.Slot], m, p, toCamera);
        }
        var (width, height, r) = Screen;
        _stack.Arrange(_list, 1, -height / 2, r * 9);
        foreach (var v in _views)
        {
            if (!v.Seen) v.Opacity = 0;
            if (v.Opacity <= 0) continue;
            var t = v.Tag;
            var low = t.Y - t.Gap - t.Up;
            if (v.Opacity > 0.3) Markers?.Names.Add(new Area(t.X - t.W / 2, t.X + t.W / 2, low - t.H, low));
            v.SmoothUp += (t.Up - v.SmoothUp) * 0.3;
            v.X = t.X + width / 2;
            v.Y = t.Y + height / 2 - v.SmoothUp;
        }
    }

    /// <summary>True place of the head; null = nothing a plate could hang on.</summary>
    private DVec3? Spot(Member m)
    {
        var crew = g.Crew!;
        if (m.Lost || m.Me) return null;
        if (g.Mode == "dive") return m.Body is { Dive: true } capsule ? capsule.Pos + new DVec3(0, 1.7, 0) : null;
        if (m.Body is { Dive: false } b) return (crew.Figures.At(m.Slot) ?? b.Pos).AddScaled(b.Up, m.Station == Station.Down ? 0.75 : 2.12);
        // In the cabin above the helmet.
        return m.Body is null && crew.Cabin.HeadOf(m.Slot) is { } head ? head + new DVec3(0, 0.24, 0).Rotate(g.Ship.Quat) : null;
    }

    /// <summary>Ground or an obstacle in between? Eight points are enough for a plate.</summary>
    private bool Behind(in DVec3 p)
    {
        var from = g.View.Pos;
        var way = p - from;
        var l = way.Length;
        if (l < 3) return false;
        var dir = way / l;
        if (g.Mode == "dive") return g.Get<Dive>("dive") is { } dive && dive.Clear(from, dir, l - 1.6) < l - 1.7;
        if (g.Terrain is { } terrain && g.SurfaceId == g.World.Ref.Id && l < 3000)
        {
            for (var i = 1; i < 9; i++) if (terrain.Altitude(from.AddScaled(way, i / 9.0)) < 0) return true;
        }
        return g.Get<Eva>("eva") is { Active: true } eva && eva.ClearRay(from, dir, l - 0.6) < l - 0.7;
    }

    private void Place(TagView v, Member m, in DVec3 p, in DQuat toCamera)
    {
        var (width, height, r) = Screen;
        v.Seen = true;
        v.Name = m.Name;
        v.Color = m.Color;
        v.Rings = (int)m.Who + 1;
        var at = (p - g.View.Pos).Rotate(toCamera);
        double z = -at.Z, d = at.Length;
        v.SayLeft = Math.Max(0, v.SayLeft - _dt);
        v.Lit = Math.Max(0, v.Lit - _dt * 1.4);
        if (_frame - v.LookAt > LookEvery)
        {
            v.LookAt = _frame;
            v.Wall = Behind(p);
        }
        v.HiddenShare = MathX.Damp(v.HiddenShare, v.Wall ? 1 : 0, 7, _dt > 0 ? _dt : 0.016);
        var scale = height / 2 / Math.Tan(g.View.Fov * Math.PI / 360);
        double x = z > 0.2 ? at.X / z * scale : 1e5, y = z > 0.2 ? -at.Y / z * scale : 0;

        bool down = m.Station == Station.Down, cut = m.Gap >= 3, air = m.O2 < 0.25 && !down, talks = v.SayLeft > 0;
        var loud = m.Body?.Receiver == true && (g.Get<Receiver>("receiver")?.On == true || g.Get<Posts>("posts")?.Placing is not null);
        var news = down || cut || air || talks || m.Menu || loud;
        var opacity = Math.Max(MathX.Smoothstep(6.5, 9, d), Math.Max(news ? 1 : 0, v.Lit)) * (1 - 0.55 * v.HiddenShare);
        if (cut || m.Away) opacity *= 0.6;
        // No name in the empty air when the figure has faded out.
        if (m.Body is { Dive: false } && !down) opacity *= g.Crew!.Figures.Clear(m.Slot);
        if (Math.Abs(x) > width * 0.52 || Math.Abs(y) > height * 0.55) opacity = 0;
        // Never on the display of a machine, the objective or the list, except when something is the matter.
        if (!down && !cut && !air && !talks && v.Lit <= 0 && Covers(m, x, y)) opacity = 0;
        // Never on the subtitle.
        if (g.Ui is { } ui && ui.Talking && y > height * 0.5 - r * 9 && Math.Abs(x) < r * 24) opacity = 0;

        v.Down = down;
        v.Pale = cut || m.Away;
        v.Bright = v.Lit > 0.02;
        v.Air = air;
        v.Arc = air ? MathX.Round(m.O2 * 100) / 100 : loud ? MathX.Round(_levels[m.Slot] * 100) / 100 : null;
        v.Size = d < 20 ? 1 : MathX.Round(Math.Max(0.86, 1.02 - d / 900) * 100) / 100;
        if (!talks) v.Phrase = null;
        Below(v, m, cut, down, air, d);

        v.Opacity = MathX.Round(opacity * 20) / 20;
        if (v.Opacity <= 0) return;
        var t = v.Tag;
        (t.X, t.Y) = (x, y);
        t.W = r * (1.9 + m.Name.Length * 0.52);
        t.H = r * (v.Below.Text.Length > 0 ? 2.4 : 1.4) + (talks ? r * 2 : 0);
        t.Gap = r * 0.35;
        _list.Add(t);
    }

    private bool Covers(Member m, double x, double y)
    {
        var (width, height, r) = Screen;
        var half = r * m.Name.Length * 0.5;
        if (Markers?.OnMachine(x, y - r) == true) return true;
        var list = Markers?.List;
        if (y - r < r * 7.5 - height / 2 && (x < r * 25 - width / 2 || (list is null && x + half > width / 2 - r * 21))) return true;
        return list is { } l && y - r < l.Bottom && x + half > l.Left;
    }

    private static void Below(TagView v, Member m, bool cut, bool down, bool air, double d)
    {
        var word = cut ? Loc.L("keine Verbindung", "no connection")
            : down ? Loc.L("liegt ohne Luft", "down, out of air")
            : m.Menu || m.Hidden ? Loc.L("im Menü", "in the menu")
            : m.Away ? Loc.L("gerade nicht da", "away")
            : air ? Loc.L("wenig Luft", "low on air") : null;
        if (word is null && d > 60)
        {
            var w = new CharWriter(stackalloc char[64]);
            Fmt.DistUnit(ref w, d);
            v.Below.Set(w.Text);
        }
        else v.Below.Set(word ?? "");
    }
}
