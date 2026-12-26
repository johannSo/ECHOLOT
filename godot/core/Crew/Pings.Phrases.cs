using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Crew;

/// <summary>The wheel of phrases, and what the others have called.</summary>
public sealed partial class Pings
{
    private double _open, _x, _y;

    /// <summary>
    /// The wheel is open: eight phrases around the middle of the picture, number i at the angle i/8 of a turn, clockwise from the
    /// top.
    /// </summary>
    public bool Open => _open > 0;
    /// <summary>Chosen phrase of the wheel, −1 = none.</summary>
    public int Pick { get; private set; } = -1;
    /// <summary>What somebody has just called, above the lines of keys; null = nothing. Color is "#rrggbb".</summary>
    public (string Name, string Text, string Color)? Line { get; private set; }

    /// <summary>The wheel: held it opens, mouse or right stick choose, letting go calls. The view stands still for so long.</summary>
    private void Turn(double dt, bool ok)
    {
        var input = g.Input;
        if (ok && input.Held("phrase") > 0.3)
        {
            _open += dt;
            input.Still = true;
            _x = _x * 0.9 + input.MouseDX;
            _y = _y * 0.9 + input.MouseDY;
            if (MathX.Hypot(_x, _y) > 14) Pick = (int)MathX.Round((Math.Atan2(_x, -_y) / (2 * Math.PI) * 8 + 8) % 8) % 8;
            // A or F closes it without a word.
            if (input.Pressed("interact")) Pick = -1;
            return;
        }
        if (_open <= 0) return;
        var pick = Pick;
        _open = 0;
        Pick = -1;
        _x = _y = 0;
        input.Still = false;
        if (ok && pick >= 0) Phrase(pick);
    }

    public void Phrase(int i)
    {
        if (i < 0 || i >= Phrases.Count || _t - _said < 1.2) return;
        _said = _t;
        Crew.Event(EventKind.Phrase, i);
    }

    private void Heard(int from, double[] v)
    {
        var i = Index(v, 0, Phrases.Count);
        if (i < 0 || Find(from) is not { } m || from is < 0 or > 3 || Crew.Quiet || _t - _spoke[from] < 0.8) return;
        _spoke[from] = _t;
        string text = Phrases[i];
        var diving = g.Mode == "dive";
        Cue($"phrase_{i}", !m.Me && m.Body is { } near && near.Dive == diving ? near.Pos : null);
        Crew.Tags.Say(from, text);
        Line = (m.Name, text, m.Color);
        _lineT = 3.6;
        // Here and help: one wants to know where.
        if (i is not (0 or 4) || m.Me) return;
        var id = $"rufer_{from}";
        _list.RemoveAll(p => p.Id == id);
        _list.Add(new Ping(id, from, _t + (i == 4 ? 10 : 5)));
        var label = i == 4 ? Loc.L($"{m.Name} braucht Hilfe", $"{m.Name} needs help") : Loc.L($"{m.Name} ist hier", $"{m.Name} is here");
        g.Ui?.Marker(id, new MarkerDef(Head, label, "crew", 12, true) { Color = m.Color });

        DVec3? Head() => m.Body is { } b && b.Dive == (g.Mode == "dive") ? b.Pos.AddScaled(b.Up, 1.2) : null;
    }
}
