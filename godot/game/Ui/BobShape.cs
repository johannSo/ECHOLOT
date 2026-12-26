using Godot;

namespace Echolot.Game.Ui;

/// <summary>The plumb bob.</summary>
public sealed partial class BobShape : Control
{
    private static readonly Vector2[] Shape = [new(10, 0), new(12, 0), new(12, 7), new(17, 7), new(20, 15), new(11, 38), new(2, 15), new(5, 7), new(10, 7)];
    private readonly Vector2[] _points = new Vector2[9];

    public BobShape() => MouseFilter = MouseFilterEnum.Ignore;

    public void Fit(float rem)
    {
        for (var i = 0; i < Shape.Length; i++) _points[i] = new Vector2((Shape[i].X - 11) * rem / 20, Shape[i].Y * rem / 20 - 1.18f * rem);
        QueueRedraw();
    }

    public override void _Draw() => Pen.Shape(this, _points, Style.Sig);
}
