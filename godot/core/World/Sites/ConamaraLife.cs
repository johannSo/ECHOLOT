using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.World.Sites;

/// <summary>Place in one of the diving capsules, seat(i): where the eye is, and a point it looks at (true positions).</summary>
public sealed record CapsuleSeat(DVec3 Pos, DVec3 Look);

/// <summary>
/// Port of the api and of update() in src/entities/sites/conamara.ts: the dome of the capsule opens and its lights come on;
/// later the capsule is gone and only the rope runs into the shaft. With a crew further capsules stand beside the derrick, and
/// each closes its own dome.
/// </summary>
public sealed class ConamaraLife(GameCore g)
{
    /// <summary>Capsules of a crew: the one in the derrick and three beside it.</summary>
    public const int Capsules = 4;

    private bool _open;
    /// <summary>How far the dome is open, 0…1, and how much of the light is on.</summary>
    private double _opened, _on;
    /// <summary>Whoever sits in it has closed the dome, and how far it is closed, 0…1; 0 = the capsule in the derrick.</summary>
    private readonly bool[] _closed = new bool[Capsules];
    private readonly double[] _shut = new double[Capsules];
    /// <summary>So many further capsules are needed.</summary>
    private int _spares;

    /// <summary>The capsule is on its way below; it is then not an obstacle either.</summary>
    public bool Gone { get; private set; }
    /// <summary>Turn of the dome around its hinge, in rad.</summary>
    public double Dome => Domes[0];
    /// <summary>The same for every capsule of a crew, 0 = the one in the derrick.</summary>
    public double[] Domes { get; } = new double[Capsules];
    /// <summary>The gates of the walkway stand this far from the middle, in m.</summary>
    public double Gate => Gone ? 1.62 : 0.72;
    /// <summary>Light of the lenses of the lamps and of the screens in the cabin.</summary>
    public double Lenses { get; private set; }
    public double Screens { get; private set; }

    public void OpenCapsule() => _open = true;

    public void SetGone(bool gone)
    {
        Gone = gone;
        if (gone) _open = false;
        else Array.Clear(_closed);
        Show();
    }

    /// <summary>spare(n): so many further capsules stand on the ice.</summary>
    public void Spare(int n) => _spares = n;

    /// <summary>Is the further capsule i, 1…3, there?</summary>
    public bool Stands(int i) => !Gone && i <= _spares;

    /// <summary>shut(i): the dome of this capsule closes.</summary>
    public void Shut(int i)
    {
        if (i is >= 0 and < Capsules) _closed[i] = true;
    }

    /// <summary>The place has been built: everything is at once as the story left it.</summary>
    public void Start()
    {
        Show();
        _opened = _open ? 1 : 0;
    }

    private void Show()
    {
        if (Gone) _opened = 0;
    }

    public void Update(double dt)
    {
        _opened = MathX.Clamp(_opened + (_open ? dt : -dt) / 2.6, 0, 1);
        var dome = 1.25 * (_opened * _opened * (3 - 2 * _opened));
        Domes[0] = dome;
        if (g.Crew is not null)
        {
            for (var i = 0; i < Capsules; i++)
            {
                var q = _shut[i] = MathX.Clamp(_shut[i] + (_closed[i] ? dt : -dt) / 1.6, 0, 1);
                Domes[i] = dome * (1 - q * q * (3 - 2 * q));
            }
        }
        _on = MathX.Damp(_on, _open ? 1 : 0, 3, dt);
        var light = g.Pipeline.RefLum * (0.03 + 0.97 * _on);
        Lenses = light * 7;
        Screens = light * 0.9;
    }
}
