using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Echolot.Game.Render;
using Echolot.Game.Render.Creatures;
using Godot;

namespace Echolot.Game.Entities.Lake;

/// <summary>
/// Draws the singers of Europa (src/entities/creatures/eur_singer.ts) and the choir of distant ones (class Choir of
/// src/entities/dive/singers.ts). All animals share the meshes; singer.gdshaderinc bends them along the spines that
/// <see cref="SingerSwim"/> calculates.
/// </summary>
public sealed class SingersView
{
    private const int Row = SingerSwim.SpinePoints + 2, Left = 1, Right = 3, Soft = 4;
    private static readonly string[] Parts = ["innards", "left", "shell", "right", "soft"], Shaders = ["singer_innards", "singer_fin", "singer_shell", "singer_fin", "singer_soft"];
    private static readonly int[] Priorities = [0, 1, 2, 3, 4];
    private static readonly StringName Animal = "uAnimal", Time = "uT", Lit = "uLit";

    /// <summary>Meshes in the order of Parts; null = left out from afar.</summary>
    private sealed record Made(ArrayMesh[] Fine, ArrayMesh?[] Coarse, EuropaChoir Choir, ArrayMesh Many);

    private readonly Made _made;
    private readonly Node3D _root;
    private readonly MeshInstance3D[][] _nodes;
    private readonly bool?[] _near, _rightFirst;
    private readonly FloatPicture _bodies;
    private readonly ShaderMaterial _firstFin, _lastFin;
    private readonly RowInstances _choir;
    private readonly Rid _choirMaterial;

    private SingersView(LakeKit kit, Node3D root, int count, Made made, Texture2D detail, Texture2D normal)
    {
        _made = made;
        foreach (var mesh in made.Fine) kit.Keep(mesh);
        foreach (var mesh in made.Coarse) if (mesh is not null) kit.Keep(mesh);
        _bodies = kit.Keep(new FloatPicture(Row, count));
        var materials = Shaders.Select((shader, i) =>
        {
            var material = kit.Material(shader, Priorities[i]);
            material.SetShaderParameter("tDetail", detail);
            material.SetShaderParameter("tNormal", normal);
            material.SetShaderParameter("uBodies", _bodies.Texture);
            return material;
        }).ToArray();
        (_firstFin, _lastFin) = (materials[Left], materials[Right]);
        _root = new Node3D { Name = "singers" };
        root.AddChild(_root);
        _near = new bool?[count];
        _rightFirst = new bool?[count];
        _nodes = new MeshInstance3D[count][];
        for (var i = 0; i < count; i++)
        {
            _nodes[i] = [.. Parts.Select((part, k) => LakeKit.Show(_root, part, made.Coarse[k] ?? made.Fine[k], materials[k]))];
            foreach (var node in _nodes[i]) node.SetInstanceShaderParameter(Animal, (float)i);
        }

        var many = kit.Material("singer_choir", -4);
        _choirMaterial = many.GetRid();
        _choir = kit.Keep(new RowInstances("choir", kit.Keep(made.Many), many, made.Choir.Count));
        for (var i = 0; i < made.Choir.Count; i++)
        {
            var row = _choir.Rows.Row(i);
            made.Choir.A.AsSpan(i * 4, 4).CopyTo(row);
            made.Choir.B.AsSpan(i * 4, 4).CopyTo(row[4..]);
        }
        _choir.Rows.Upload();
        LakeKit.Surround(_choir.Node);
        root.AddChild(LakeKit.Settle(_choir.Node));
    }

    /// <param name="kit">Frees everything.</param>
    /// <param name="root">Stands at the camera.</param>
    /// <param name="singers">How many there are.</param>
    /// <param name="choir">How many distant ones.</param>
    public static async GameTask<SingersView> Load(LakeKit kit, Node3D root, int singers, int choir)
    {
        var detail = await CreatureArt.Detail();
        var normal = await CreatureArt.Normal();
        var made = await Assets.Run(() =>
        {
            var fine = EuropaSinger.Fine();
            var coarse = EuropaSinger.Coarse();
            var many = new EuropaChoir(choir);
            return new Made(Array.ConvertAll(Parts, part => CreatureArt.Mesh(fine[part])),
                Array.ConvertAll(Parts, part => coarse.TryGetValue(part, out var mesh) ? CreatureArt.Mesh(mesh) : null), many, CreatureArt.Mesh(many.Mesh));
        });
        return new SingersView(kit, root, singers, made, detail, normal);
    }

    public void Update(Dive dive)
    {
        var water = dive.Phase == DivePhase.Water;
        if (_root.Visible != water) _root.Visible = water;
        var lit = dive.ChoirLit;
        _choir.Count = lit > 0.002 ? _made.Choir.Count : 0;
        if (_choir.Count > 0)
        {
            RenderingServer.MaterialSetParam(_choirMaterial, Time, (float)dive.ChoirTime);
            RenderingServer.MaterialSetParam(_choirMaterial, Lit, (float)lit);
        }
        if (!water) return;
        var swim = dive.Singers.Swim;
        for (var i = 0; i < _nodes.Length; i++) Bend(i, swim.Bodies[i], swim.Glow, dive.Water.Camera);
        _bodies.Upload();
    }

    private void Bend(int i, SingerBody body, double glow, in Core.Maths.DVec3 camera)
    {
        var row = _bodies.Values.AsSpan(i * Row * 4, Row * 4);
        for (var k = 0; k < SingerSwim.SpinePoints; k++) Set(row, k, body.Spine[k].X - camera.X, body.Spine[k].Y - camera.Y, body.Spine[k].Z - camera.Z, body.SpineRoll[k]);
        Set(row, SingerSwim.SpinePoints, body.FinPhase, body.Scale, body.LookSeed, body.Veil);
        Set(row, SingerSwim.SpinePoints + 1, glow, 0, 0, 0);

        var nodes = _nodes[i];
        if (_near[i] != body.Near)
        {
            _near[i] = body.Near;
            for (var k = 0; k < Soft; k++) nodes[k].Mesh = body.Near ? _made.Fine[k] : _made.Coarse[k];
        }
        if (nodes[Soft].Visible != body.Near) nodes[Soft].Visible = body.Near;
        if (_rightFirst[i] != body.RightFinFirst)
        {
            // The fin on the far side is drawn before the skin, the other one after it.
            _rightFirst[i] = body.RightFinFirst;
            nodes[Left].MaterialOverride = body.RightFinFirst ? _lastFin : _firstFin;
            nodes[Right].MaterialOverride = body.RightFinFirst ? _firstFin : _lastFin;
        }
        var middle = (body.Spine[15] - camera).ToGodot();
        var reach = Vector3.One * (float)(10.5 * body.Scale);
        var box = new Aabb(middle - reach, reach * 2);
        foreach (var node in nodes) node.CustomAabb = box;
    }

    private static void Set(Span<float> row, int texel, double x, double y, double z, double w) =>
        (row[texel * 4], row[texel * 4 + 1], row[texel * 4 + 2], row[texel * 4 + 3]) = ((float)x, (float)y, (float)z, (float)w);

    /// <summary>All distant ones, for preparing the shaders.</summary>
    public void ShowAll() => _choir.Count = _made.Choir.Count;
}
