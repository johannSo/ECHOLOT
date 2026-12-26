namespace Echolot.Core.Ui;

/// <summary>
/// Port of the progress of the loading screen in src/ui/menus.ts: first the systems of the game, then the first picture of the
/// main menu. The number shown follows softly and never goes back.
/// </summary>
public sealed class BootProgress
{
    /// <summary>Systems whose name says something; the others are "ship systems".</summary>
    private static readonly Dictionary<string, LText> Phases = new()
    {
        ["sky"] = new("Sternenhimmel", "Starry sky"),
        ["flight"] = new("Flugregelung", "Flight control"),
        ["shipView"] = new("Kormoran", "Kormoran"),
        ["eva"] = new("Raumanzug", "Spacesuit"),
        ["story"] = new("Funkprotokolle", "Radio logs"),
        ["sound"] = new("Ton", "Sound"),
        ["sites"] = new("Schauplätze", "Locations"),
        ["log"] = new("Logbuch", "Logbook"),
        ["dive"] = new("Tauchkapsel", "Diving capsule"),
        ["creatures"] = new("Proben", "Samples"),
    };

    private static readonly LText Others = new("Bordsysteme", "Ship systems"), Picture = new("Erde und Kormoran", "Earth and Kormoran");

    /// <summary>Longest wait for the first picture in s.</summary>
    private const double Longest = 45;

    private LText _what = Phases["sky"];
    private double _want, _waited, _steady;

    /// <summary>0…1</summary>
    public double Shown { get; private set; }
    public bool Done { get; private set; }
    public string What => _what;
    public string Percent => Fmt.Number(Shown * 100) + Loc.L(" %", "%");

    /// <summary>System i of n is being prepared.</summary>
    public void Stage(int i, int n, string name)
    {
        _want = Math.Max(_want, 0.55 * i / Math.Max(1, n));
        _what = Phases.GetValueOrDefault(name, Others);
        Shown = Math.Max(Shown, _want * 0.9);
    }

    /// <param name="menu">The main menu is there, only its picture may be missing.</param>
    /// <param name="loaded">How much of the picture is loaded, 0…1.</param>
    public void Tick(double dt, bool menu, double loaded)
    {
        if (Done) return;
        Shown += Math.Min(Math.Max(0, _want - Shown), Math.Max(0.004, (_want - Shown) * 0.12));
        if (!menu) return;
        _waited += dt;
        _steady = loaded >= 1 ? _steady + dt : 0;
        if (!(_waited > 0.9 && _steady > 0.45) && _waited < Longest)
        {
            _want = Math.Max(_want, 0.55 + 0.44 * loaded);
            _what = Picture;
            return;
        }
        _want = 1;
        Done = Shown >= 0.995;
    }
}
