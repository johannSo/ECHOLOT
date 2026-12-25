using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story;

/// <summary>How a <see cref="Prop"/> lies: heading in rad, extra turn of the model, height of its origin above the ground, radius without loose rocks.</summary>
public sealed record PropPose(double Heading = 0, DQuat? Lie = null, double Up = 0, double Clear = 1.4);

/// <summary>
/// Port of the logic of src/story/prop.ts: a single piece of a model that a stage lays into the terrain (the fallen
/// antenna). It vanishes with the stage.
/// </summary>
/// <remarks>The Godot side draws Node of Model at Pos with Quat while Visible, and keeps loose rocks out of Pose.Clear around Foot.</remarks>
public sealed class Prop(GameCore g, string model, string node, Func<DVec3?> at, PropPose pose)
{
    private DVec3 _placed = new(1e99, 0, 0);
    private DQuat _ground = DQuat.Identity;

    public string Model => model;
    public string Node => node;
    public PropPose Pose => pose;
    /// <summary>False: taken away before the end of the stage.</summary>
    public bool Shown { get; set; } = true;
    public bool Visible { get; private set; }
    /// <summary>True position on the ground.</summary>
    public DVec3 Foot => _placed;
    public DVec3 Pos { get; private set; }
    public DQuat Quat { get; private set; } = DQuat.Identity;

    public void Late()
    {
        var found = Shown ? at() : null;
        Visible = found is not null;
        if (found is not { } p) return;
        if (p.DistanceToSq(_placed) > 1e-4)
        {
            _placed = p;
            var up = p.Normalized();
            var normal = g.Ground?.NormalAt(p) ?? up;
            var (east, north) = MathX.EastNorth(up);
            _ground = MathX.LookQuat((north * Math.Cos(pose.Heading)).AddScaled(east, Math.Sin(pose.Heading)), normal);
            Quat = pose.Lie is { } lie ? _ground * lie : _ground;
        }
        Pos = new DVec3(0, pose.Up, 0).Rotate(_ground) + p;
    }
}
