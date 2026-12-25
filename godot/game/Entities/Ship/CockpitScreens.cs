using Echolot.Core.Game;
using Echolot.Core.Ui;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Ship;

/// <summary>
/// The six displays of the cockpit (src/entities/cockpitScreens.ts) as pictures. What they show is drawn by
/// <see cref="CockpitPages"/>. All share one <see cref="Canvas2D"/>, so at most one is drawn per frame and there is never a
/// long one; a display whose picture did not change is not drawn at all.
/// </summary>
public sealed class CockpitScreens
{
    private const int Mission = 4;

    private readonly Canvas2D _canvas;
    private readonly CockpitPages _pages;
    private readonly DisplayTurns _turns = CockpitPages.Turns();
    private readonly double _scale;
    private readonly MipPicture[] _pictures = new MipPicture[CockpitPages.Count];
    private readonly ulong[] _fingerprints = new ulong[CockpitPages.Count];
    /// <summary>Display that Godot has drawn in the last frame and that has to be copied now, or −1.</summary>
    private int _drawn = -1;

    /// <summary>0 = off … 1 = on; values in between show the self-test.</summary>
    public double Power
    {
        get => _pages.Power;
        set => _pages.Power = value;
    }

    /// <summary>All displays show something current.</summary>
    public bool Settled => !_turns.Urgent && _drawn < 0;
    /// <summary>For tests: pages laid out so far, and how many of them had changed and were drawn by Godot.</summary>
    public int Layouts { get; private set; }
    public int Drawings { get; private set; }

    /// <param name="parent">Carries the viewport.</param>
    /// <param name="scale">Pixels per unit: 1 → 640 pixels.</param>
    public CockpitScreens(Node parent, double scale)
    {
        _scale = scale;
        var (width, height) = CockpitPages.Size(0);
        _canvas = new Canvas2D(parent, new Vector2I((int)Math.Round(width * scale), (int)Math.Round(height * scale)), "b612-mono-latin-400-normal.woff2");
        _pages = new CockpitPages(_canvas);
        for (var i = 0; i < _pictures.Length; i++)
        {
            (width, height) = CockpitPages.Size(i);
            _pictures[i] = new MipPicture((int)Math.Round(width * scale), (int)Math.Round(height * scale));
        }
    }

    public Texture2D Picture(int i) => _pictures[i].Texture;

    public void SetObjective(string text, string hint)
    {
        if (_pages.SetObjective(text, hint)) _turns.Hurry(Mission);
    }

    public void SetRadio(string who, string text)
    {
        _pages.SetRadio(who, text);
        _turns.Hurry(Mission);
    }

    /// <summary>Every display as soon as possible: one per frame.</summary>
    public void Refresh() => _turns.Refresh();

    /// <summary>Once per frame while somebody can see them.</summary>
    public void Update(double dt, ShipTelemetry t)
    {
        _pages.Step(dt, t);
        _turns.Step(dt);
        if (_drawn >= 0)
        {
            // All displays share one canvas: the next one waits until this one has been drawn and copied.
            if (!_canvas.Drawn) return;
            _pictures[_drawn].TakeFrom(_canvas.Picture);
            _drawn = -1;
        }
        var i = _turns.Take();
        if (i < 0) return;
        Layouts++;
        _canvas.Begin(_scale);
        _pages.Draw(i, t);
        if (!_canvas.End(ref _fingerprints[i])) return;
        _drawn = i;
        Drawings++;
    }
}
