using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Ui;

/// <summary>
/// Port of src/ui/map.ts: true positions of the planets on the present day, distances compressed by a logarithm, sizes free.
/// Keys and mouse choose a body and a destination, dragging turns the view, the wheel leads into the systems of moons.
/// </summary>
/// <remarks>The Godot side calls Tick once per frame, then Draw with its canvas; everything beside the picture is in Info.</remarks>
public sealed partial class SystemMap
{
    private const double AU = Bodies.AU;
    private const int OrbitPoints = 192;

    /// <summary>The Sun with the planets, or a planet with its moons.</summary>
    private sealed class Level
    {
        public required string Id;
        /// <summary>The body in the middle first.</summary>
        public required BodyDef[] Bodies;
        /// <summary>The same from the inside outwards, for the arrow keys.</summary>
        public required BodyDef[] InOrder;
        public required (string Id, float[] Points)[] Orbits;
        /// <summary>Size of the body in the middle in parts of the picture.</summary>
        public double Disc;
        private double _near, _spread;
        private int _moons;

        public bool Sun => Id == "sun";

        public void Scale(BodyDef[] moons)
        {
            _moons = moons.Length;
            _near = moons.Min(b => b.Orbit!.A);
            _spread = Math.Log(moons.Max(b => b.Orbit!.A) / _near);
            if (_spread == 0) _spread = 1;
        }

        /// <summary>Distance from the middle, 0…1.</summary>
        public double Squeeze(double r)
        {
            if (Sun) return Math.Log(1 + r / AU / 0.28) / Math.Log(1 + 30.1 / 0.28);
            if (_moons < 2) return 0.72 * Math.Pow(r / _near, 0.6);
            return r <= _near ? 0.3 * Math.Pow(r / _near, 0.6) : 0.3 + 0.7 * Math.Log(r / _near) / _spread;
        }
    }

    private readonly GameCore g;
    private readonly MapSources _sources;
    private readonly DVec3 _ship;
    private Level _level;
    /// <summary>The level that is just going away.</summary>
    private Level? _old;
    private double _oldT;
    private bool _into;

    public double Yaw { get; private set; } = 0.5;
    public double Tilt { get; private set; } = 0.62;
    public double Zoom { get; private set; } = 1;
    private double _yawGoal = 0.5, _tiltGoal = 0.62, _zoomGoal = 1;

    /// <summary>The map wants to be closed, or closes because a course has been set.</summary>
    public Action? Close { get; set; }

    public SystemMap(GameCore game, MapSources sources)
    {
        g = game;
        _sources = sources;
        MakeBelt();
        var w = g.World;
        var here = w.Ref.Id;
        _ship = g.Ship.Pos.Rotate(w.InertialQuat(here)) + w.InertialPos(here);
        var nav = sources.Nav();
        var system = SystemOf(here);
        // The destination is a moon of the planet one is at: begin there.
        _level = Build(nav is not null && SystemOf(nav.Body) == system && nav.Body != system && Moons(system).Length > 0 ? system : "sun");
        Aim();
        Yaw = _yawGoal;
        Info = null!;
        Pick(nav?.Body ?? here, nav?.Place);
    }

    public string LevelId => _level.Id;
    public string Selected { get; private set; } = "earth";
    /// <summary>The body under the mouse, or "".</summary>
    public string Hover { get; private set; } = "";
    public MapInfo Info { get; private set; }
    /// <summary>Counts up whenever Info, the row of the keys or the level have changed.</summary>
    public int Version { get; private set; }

    // ---------- Texts ----------

    public string Title => _level.Sun ? Loc.L("Sonnensystem", "Solar system") : Bodies.Get(_level.Id).Name;
    public string Date => Loc.L($"Stand {Fmt.Date(g.World.Jd)}, Tag {Fmt.Number(Fmt.Day(g.World.Jd))}", $"As of {Fmt.Date(g.World.Jd)}, day {Fmt.Number(Fmt.Day(g.World.Jd))}");
    public static string BackLabel => Loc.L("Zurück zum Sonnensystem", "Back to the solar system");

    /// <summary>Lines at the lower left; keys are written as in the hints of the game, in capitals before two spaces.</summary>
    public (string About, string SelectKey, string Select, string EnterKey, string Enter, string? Posts) Legend => (
        _level.Sun
            ? Loc.L("Echte Stellung der Planeten an diesem Tag. Abstände nach außen hin gestaucht (1 AE = 150 Mio. km), Größen nicht maßstäblich.", "True positions of the planets on this day. Outer distances compressed (1 AU = 150 million km), sizes not to scale.")
            : Loc.L("Bahnen nach außen hin gestaucht, Größen nicht maßstäblich.", "Outer orbits compressed, sizes not to scale."),
        Loc.L("Pfeiltasten", "Arrow keys"),
        Loc.L("wählen", "select"),
        Loc.L("Eingabe", "Enter"),
        _level.Sun ? Loc.L("Monde zeigen, Ziehen dreht die Ansicht", "shows moons, drag to turn the view") : Loc.L("Kurs setzen, Ziehen dreht die Ansicht", "sets course, drag to turn the view"),
        _sources is { Done: true, Posts: > 0 }
            ? Loc.L($"Horchposten: {_sources.Posts} von {_sources.AllPosts}, mit einem Ring an der Beschriftung", $"Listening posts: {_sources.Posts} of {_sources.AllPosts}, marked by a ring next to the name")
            : null);

    // ---------- Levels ----------

    private static BodyDef[] Moons(string id) => [.. Bodies.All.Where(b => b.Parent == id)];

    private static string SystemOf(string id) => Bodies.Find(id)?.Parent is { } parent && parent != "sun" ? parent : id;

    private Level Build(string id)
    {
        var w = g.World;
        var moons = Moons(id);
        var orbits = new (string, float[])[moons.Length];
        for (var k = 0; k < moons.Length; k++)
        {
            var b = moons[k];
            var points = new float[(OrbitPoints + 1) * 3];
            var period = 360 / b.Orbit!.N;
            for (var i = 0; i <= OrbitPoints; i++)
            {
                var t = w.Jd - period * i / OrbitPoints;
                var p = w.InertialPosAt(b.Id, t);
                if (id != "sun") p -= w.InertialPosAt(id, t);
                points[i * 3] = (float)p.X;
                points[i * 3 + 1] = (float)p.Y;
                points[i * 3 + 2] = (float)p.Z;
            }
            orbits[k] = (b.Id, points);
        }
        var level = new Level { Id = id, Bodies = [Bodies.Get(id), .. moons], InOrder = [Bodies.Get(id), .. moons.OrderBy(b => b.Orbit!.A)], Orbits = orbits, Disc = id == "sun" ? 0.05 : 0.13 };
        if (!level.Sun) level.Scale(moons);
        return level;
    }

    /// <summary>Into a system of moons, or back to the Sun.</summary>
    public void Go(string id)
    {
        if (id == _level.Id) return;
        _into = id != "sun";
        _old = _level;
        _oldT = 0;
        _level = Build(id);
        Zoom = _zoomGoal = 1;
        Aim();
        if (!_into && SystemOf(Selected) != Selected) Pick(SystemOf(Selected));
        Version++;
    }

    /// <summary>Tilts the plane of the orbits towards the viewer, so that systems of moons are not seen from the edge.</summary>
    private void Aim()
    {
        if (_level.Id is "sun" or "earth")
        {
            _yawGoal = 0.5;
            return;
        }
        var pole = new DVec3(0, 1, 0).Rotate(g.World.InertialQuat(_level.Bodies[1].Id));
        if (pole.Y < 0) pole = -pole;
        var goal = Math.Atan2(-pole.X, pole.Z) + 0.4;
        _yawGoal = Yaw + Math.Atan2(Math.Sin(goal - Yaw), Math.Cos(goal - Yaw));
    }

    /// <summary>Shows the moons of a body, or chooses it if there are none to show.</summary>
    public void Enter(string id)
    {
        var system = SystemOf(id);
        if (system != "sun" && Moons(system).Length > 0 && _level.Id != system) Go(system);
        else if (id != Selected) Pick(id);
    }

    // ---------- Choosing ----------

    /// <summary>Chooses a body; the destination there is that of the story, otherwise the orbit.</summary>
    public void Pick(string id)
    {
        var nav = _sources.Nav();
        Pick(id, nav?.Body == id ? nav.Place : null);
    }

    private void Pick(string id, string? place)
    {
        if (!_level.Sun && SystemOf(id) != _level.Id) Go("sun");
        Selected = id;
        Info = new MapInfo(g, _sources, id, place);
        Row = -1;
        Version++;
    }

    /// <summary>Chooses a destination of the panel by its place in the list.</summary>
    public void Choose(int destination)
    {
        Info.Choose(Info.Destinations[destination].Id);
        Version++;
    }

    public void SetCourse()
    {
        if (!Info.Open) return;
        Close?.Invoke();
        g.Events.Emit("travel", new TravelTarget(Selected, Info.Place));
    }

    // ---------- Keys ----------

    /// <summary>Where the keys are: −1 = in the picture, then the destinations, then the button.</summary>
    public int Row { get; private set; } = -1;

    private int Rows => Info.Destinations.Count + (Info.Open ? 1 : 0);

    private void SetRow(int row)
    {
        Row = row;
        Version++;
    }

    /// <summary>Returns false for a key that means nothing here.</summary>
    public bool Key(string code)
    {
        switch (code)
        {
            case "KeyM":
                Close?.Invoke();
                return true;
            case "Tab":
                SetRow(Row < 0 ? 0 : -1);
                return true;
        }
        return Row >= 0 ? PanelKey(code) : PictureKey(code);
    }

    private bool PanelKey(string code)
    {
        switch (code)
        {
            case "ArrowDown" or "ArrowUp":
                SetRow((Row + (code == "ArrowDown" ? 1 : -1) + Rows) % Rows);
                return true;
            case "ArrowLeft":
                SetRow(-1);
                return true;
            case "Enter" or "NumpadEnter" or "Space":
                if (Row < Info.Destinations.Count) Choose(Row);
                else SetCourse();
                return true;
            default:
                return false;
        }
    }

    private bool PictureKey(string code)
    {
        switch (code)
        {
            case "ArrowRight" or "ArrowDown" or "ArrowLeft" or "ArrowUp":
                var all = _level.InOrder;
                var i = Array.FindIndex(all, b => b.Id == Selected);
                Pick(all[(i + (code is "ArrowRight" or "ArrowDown" ? 1 : all.Length - 1) + all.Length) % all.Length].Id);
                return true;
            case "Enter" or "NumpadEnter" or "Space":
                var system = SystemOf(Selected);
                if (_level.Sun && system != "sun" && Moons(system).Length > 0) Enter(Selected);
                else SetRow(0);
                return true;
            case "Backspace":
                if (_level.Sun) Close?.Invoke();
                else Go("sun");
                return true;
            default:
                return false;
        }
    }

    /// <summary>Esc. Returns true if it only led back to the Sun.</summary>
    public bool Back()
    {
        if (_level.Sun) return false;
        Go("sun");
        return true;
    }

    // ---------- Mouse ----------

    /// <summary>Turns the view by a movement of the mouse in px.</summary>
    public void Drag(double dx, double dy)
    {
        _yawGoal += dx * 0.006;
        _tiltGoal = MathX.Clamp(_tiltGoal + dy * 0.005, 0.22, 1.5);
    }

    /// <summary>Wheel in px as browsers count it, 100 per step; positive = away.</summary>
    public void Wheel(double delta)
    {
        var k = Math.Exp(-delta * 0.0012);
        _zoomGoal = MathX.Clamp(_zoomGoal * k, 0.6, 9);
        var system = SystemOf(Selected);
        if (k > 1 && _zoomGoal > 2.6 && _level.Sun && system != "sun" && Moons(system).Length > 0) Enter(Selected);
        else if (k < 1 && _zoomGoal < 0.68 && !_level.Sun) Go("sun");
    }

    public void PointAt(double x, double y) => Hover = At(x, y) ?? "";

    /// <summary>The body at a place of the picture, or null.</summary>
    public string? At(double x, double y)
    {
        string? found = null;
        var best = 1e9;
        for (var i = 0; i < _hits; i++)
        {
            ref var hit = ref _hit[i];
            var d = MathX.Hypot(hit.X - x, hit.Y - y) - hit.R;
            if (d >= 16 || d >= best) continue;
            best = d;
            found = hit.Id;
        }
        return found;
    }
}
