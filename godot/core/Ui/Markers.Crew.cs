using Echolot.Core.Maths;

namespace Echolot.Core.Ui;

/// <summary>
/// With a crew the picture is fuller: names at the upper right, notes and Listener below them. Markers step aside, and of two that say the
/// same only one is shown. All areas are measured by the Godot side, in px from the middle of the picture.
/// </summary>
public sealed partial class Markers
{
    private const double Far = 1e9;

    /// <summary>List of the crew together with the notes: its left and lower edge.</summary>
    public (double Left, double Bottom)? List { get; set; }
    /// <summary>Display of the Listener.</summary>
    public (double Left, double Top, double Bottom)? Ear { get; set; }
    /// <summary>Prompts in the middle: half of their width.</summary>
    public (double Half, double Top, double Bottom)? Asking { get; set; }
    /// <summary>Keys of the sensor head at the lower left.</summary>
    public (double Right, double Top, double Bottom)? HeadKeys { get; set; }
    /// <summary>Name plates over the heads; filled by Echolot.Core.Crew.Tags.</summary>
    public List<Area> Names { get; } = [];

    private readonly List<Area> _under = [], _put = [];
    private readonly List<MarkerView> _edges = [];
    private (double X, double Y)? _machine;

    private void BeginCrew()
    {
        _under.Clear();
        _machine = null;
    }

    /// <summary>Would a label at this place lie on the display of a machine? From the middle of the picture, in px.</summary>
    public bool OnMachine(double x, double y) =>
        _machine is { } m && Math.Abs(x - m.X) < _rem * 9 && y > m.Y - _rem * 5 && y < m.Y + _rem * 1.5;

    /// <summary>
    /// A marker at the right edge stands beside list and Listener. It stays at its height if it can; if there is no room above nor
    /// below, it moves in front of them.
    /// </summary>
    private void Dodge(ref double x, ref double y)
    {
        double r = _rem, up = r * 1.5, down = r * 1.9, low = _height / 2 - r * 13.5;
        if (Asking is { } ask && Math.Abs(x) < ask.Half + r * 13 && y + r * 1.3 > ask.Top && y - r * 1.3 < ask.Bottom) y = ask.Top - r * 1.4;
        if (List is { } list && x > list.Left - r * 5 && y - up < list.Bottom) y = list.Bottom + up;
        if (Ear is not { } ear || x <= ear.Left - r * 1.5 || y + down <= ear.Top || y - up >= ear.Bottom) return;
        double above = ear.Top - down, below = ear.Bottom + up;
        var aboveFits = List is not { } names || above - up >= names.Bottom;
        var belowFits = below <= low;
        if (aboveFits && (!belowFits || y - above < below - y)) y = above;
        else if (belowFits) y = below;
        else x = ear.Left - r * 1.5;
    }

    /// <summary>
    /// A label that would lie on the list or on a note hangs under its point, so far down that it stands free. Returns how much
    /// further than usual.
    /// </summary>
    private double Beneath(MarkerView v, Game.MarkerDef m, in DVec3 s)
    {
        if (m.Kind is "poi" or "life") return 0;
        double r = _rem, w = r * Math.Max(3, m.Text.Length * 0.5), h = r * (m.Bare ? 1.25 : 2.35);
        var on = List is { } list && m.Gauge is null && s.Z > 0 && Math.Abs(s.X) < _width / 2 - r * 2.2 && Math.Abs(s.Y) < _height / 2 - r * 2.4
            && s.X + w / 2 > list.Left - r * 0.5 && s.Y - r * 3.1 - h < list.Bottom + r * 0.3;
        if (on != v.Beneath)
        {
            v.Beneath = v.Below = on;
            v.SmoothUp = double.NaN;
        }
        if (!on) return 0;
        var y = Math.Max(s.Y + r * 3.1, List!.Value.Bottom + r * 0.5);
        var mine = new Area(s.X - w / 2, s.X + w / 2, y, y + h);
        for (var round = 0; round < 4; round++)
        {
            foreach (var other in _under) mine = Below(mine, other, h);
            if (Ear is { } ear && s.X + w / 2 > ear.Left) mine = Below(mine, new Area(ear.Left, Far, ear.Top, ear.Bottom), h);
        }
        _under.Add(mine);
        return mine.Top - s.Y - r * 3.1;
    }

    private Area Below(in Area mine, in Area other, double h)
    {
        if (!mine.Meets(other)) return mine;
        var y = other.Bottom + _rem * 0.3;
        return mine with { Top = y, Bottom = y + h };
    }

    private static bool OfGame(MarkerView v) => v.Key[0] == 'm' && v.Opacity > 0;
    private (double X, double Y) FromMiddle(MarkerView v) => (v.X - _width / 2, v.Y - _height / 2);

    /// <summary>Above a machine only its own display; and a goal of one's own and the common list name the same place once.</summary>
    private void HideDoubles()
    {
        foreach (var v in _views) if (OfGame(v) && v.Kind == "gauge" && v.Edge == MarkerEdge.None) _machine = FromMiddle(v);
        foreach (var v in _views)
        {
            if (!OfGame(v) || v.Kind == "gauge") continue;
            var (x, y) = FromMiddle(v);
            var hide = v.Kind is "ship" or "poi" && v.Edge == MarkerEdge.None && OnMachine(x, y - _rem * 2);
            if (!hide && v.Kind != "goal")
            {
                foreach (var goal in _views) hide |= OfGame(goal) && goal.Kind == "goal" && goal.Name == v.Name && MathX.Hypot(goal.X - v.X, goal.Y - v.Y) < _rem * 2;
            }
            if (!hide) continue;
            v.Opacity = 0;
            if (!v.Tagged) continue;
            v.Tagged = false;
            _tags.Remove(v.Tag);
        }
    }

    /// <summary>
    /// Of two markers on top of each other at the edge one moves on; goals come first and rather stay. On the right each one looks for
    /// the next free height, if need be one column further in; on the left above the keys of the sensor head.
    /// </summary>
    private void SpreadEdges()
    {
        _put.Clear();
        _put.AddRange(_under);
        if (List is { } list) _put.Add(new Area(list.Left, Far, -Far, list.Bottom));
        if (Ear is { } ear) _put.Add(new Area(ear.Left, Far, ear.Top, ear.Bottom));
        if (Asking is { } ask) _put.Add(new Area(-ask.Half, ask.Half, ask.Top, ask.Bottom));
        _edges.Clear();
        foreach (var v in _views) if (OfGame(v) && v.Edge != MarkerEdge.None && v.Kind is "goal" or "target") _edges.Add(v);
        foreach (var v in _views) if (OfGame(v) && v.Edge != MarkerEdge.None && v.Kind is not ("goal" or "target")) _edges.Add(v);
        foreach (var v in _edges)
        {
            var (x, y) = FromMiddle(v);
            if (v.Edge == MarkerEdge.Right) FreeRight(v, ref x, ref y);
            else FreeLeft(v, ref x, ref y);
            _put.Add(Rect(v, x, y));
            v.X = x + _width / 2;
            v.Y = y + _height / 2;
        }
    }

    private Area Rect(MarkerView v, double x, double y)
    {
        double r = _rem, w = r * (1.4 + Math.Max(3, v.Name.Length * 0.52));
        return v.Edge == MarkerEdge.Right ? new Area(x - w, x + r, y - r * 1.2, y + r * 1.2) : new Area(x - r, x + w, y - r * 1.2, y + r * 1.2);
    }

    private bool Free(in Area mine)
    {
        foreach (var other in _put) if (mine.Meets(other)) return false;
        return true;
    }

    private void FreeRight(MarkerView v, ref double x, ref double y)
    {
        double r = _rem, half = _height / 2, low = half - r * 13.5, x0 = x, y0 = y, turn = y0 > 0 ? -1 : 1;
        var inner = Math.Min(x0, Math.Min(List?.Left ?? Far, Ear?.Left ?? Far)) - r * 1.5;
        for (var column = 0; column < 4; column++)
        {
            x = column == 0 ? x0 : inner - (column - 1) * r * 8;
            for (var k = 0; k < 60; k++)
            {
                y = y0 + (k % 2 == 1 ? 1 : -1) * turn * Math.Ceiling(k / 2.0) * r * 0.6;
                if (y >= r * 2.4 - half && (y <= low || y == y0) && Free(Rect(v, x, y))) return;
            }
        }
        (x, y) = (x0, y0);
    }

    private void FreeLeft(MarkerView v, ref double x, ref double y)
    {
        double r = _rem, turn = y > 0 ? -1 : 1;
        if (HeadKeys is { } keys && x < keys.Right + r && y + r * 1.3 > keys.Top && y - r * 1.3 < keys.Bottom)
        {
            if (keys.Top - r * 1.5 > r * 8 - _height / 2)
            {
                y = keys.Top - r * 1.5;
                turn = -1;
            }
            else x = keys.Right + r * 1.6;
        }
        for (var i = 0; i < 4 && !Free(Rect(v, x, y)); i++) y += turn * r * 2.4;
    }
}
