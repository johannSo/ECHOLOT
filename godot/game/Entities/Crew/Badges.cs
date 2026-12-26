using Echolot.Core.Crew;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Crew;

/// <summary>
/// Pictures of the displays on the chests, one per person (<see cref="BadgePage"/>). All share one canvas: at most one is drawn per frame,
/// and only when name or strokes have changed.
/// </summary>
public sealed class Badges(Node parent)
{
    private readonly Canvas2D _canvas = new(parent, new Vector2I(BadgePage.Width, BadgePage.Height), "barlow-latin-600-normal.woff2");
    private readonly MipPicture[] _pictures = [.. CrewTables.Everybody.Select(_ => new MipPicture(BadgePage.Width, BadgePage.Height, 1))];
    private readonly (string Name, int Strokes)[] _shown = [.. CrewTables.Everybody.Select(_ => ("", -1))];
    private readonly ulong[] _prints = new ulong[CrewTables.Everybody.Count];
    private int _drawn = -1;

    public Texture2D Picture(Who who) => _pictures[(int)who].Texture;

    /// <summary>Asks for the page of a person, in every frame in which it is to be seen.</summary>
    public void Show(Who who, string name, double o2)
    {
        var i = (int)who;
        var strokes = BadgePage.Strokes(o2);
        if (_drawn >= 0 || _shown[i].Strokes == strokes && _shown[i].Name == name) return;
        _shown[i] = (name, strokes);
        _canvas.Begin(1);
        BadgePage.Draw(_canvas, CrewTables.ColorOf(who), name, o2);
        if (_canvas.End(ref _prints[i])) _drawn = i;
    }

    /// <summary>Once per frame, before the first Show.</summary>
    public void Collect()
    {
        if (_drawn < 0 || !_canvas.Drawn) return;
        _pictures[_drawn].TakeFrom(_canvas.Picture);
        _drawn = -1;
    }
}
