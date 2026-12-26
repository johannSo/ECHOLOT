using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Godot;

namespace Echolot.Game.Render.Creatures;

/// <summary>Port of src/entities/creatures/mars_mat.ts, the part that draws: the rust veil and its knobs in two draw calls. <see cref="MarsMat"/> decides how far it has drawn back.</summary>
public sealed class MarsMatView : IDisposable
{
    private static readonly StringName Ambient = "uCrAmbient";

    /// <summary>What can be made on a thread.</summary>
    public sealed record Parts(ArrayMesh Veil, ArrayMesh Knob)
    {
        public static Parts Of(MarsMat mat) => new(CreatureArt.Mesh(mat.Veil), CreatureArt.Mesh(mat.Knob));
    }

    private readonly MarsMat _mat;
    private readonly Parts _parts;
    private readonly ImageTexture _picture, _state;
    private readonly Image _cells;
    private readonly ShaderMaterial _veil, _knob;
    private readonly RowInstances _knobs;
    private int _shown;

    public Node3D Node { get; } = new() { Name = "MarsMat" };

    /// <summary>The two pictures of the veil. The first belongs to the view from then on, the other to all creatures.</summary>
    public static async GameTask<(ImageTexture Mat, ImageTexture Normal)> Pictures()
    {
        var mat = CreatureArt.Load("creatures/mars_mat.webp");
        var normal = CreatureArt.Normal();
        return (await mat, await normal);
    }

    public MarsMatView(MarsMat mat, Parts parts, (ImageTexture Mat, ImageTexture Normal) pictures)
    {
        (_mat, _parts, _picture) = (mat, parts, pictures.Mat);
        _cells = Image.CreateFromData(MarsMat.CellsX, MarsMat.CellsY, false, Image.Format.R8, mat.State);
        _state = ImageTexture.CreateFromImage(_cells);
        _shown = mat.Changed;
        _veil = Material("mars_veil", 1);
        _veil.SetShaderParameter("tNormal", pictures.Normal);
        _knob = Material("mars_knob", 0);

        Node.AddChild(new MeshInstance3D { Name = "Veil", Mesh = parts.Veil, MaterialOverride = _veil, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        var count = mat.KnobPlaces.Length / 4;
        _knobs = new RowInstances("Knobs", parts.Knob, _knob, count);
        for (var i = 0; i < count; i++)
        {
            var row = _knobs.Rows.Row(i);
            mat.KnobPlaces.AsSpan(i * 4, 4).CopyTo(row);
            mat.KnobNormals.AsSpan(i * 4, 4).CopyTo(row[4..]);
            mat.KnobUvs.AsSpan(i * 2, 2).CopyTo(row[8..]);
        }
        _knobs.Rows.Upload();
        _knobs.Count = count;
        Node.AddChild(_knobs.Node);
    }

    private ShaderMaterial Material(string shader, int priority)
    {
        var made = CreatureArt.Material(shader, priority);
        made.SetShaderParameter("tMat", _picture);
        made.SetShaderParameter("tState", _state);
        made.SetShaderParameter("uSize", new Vector2((float)_mat.Width, (float)_mat.Height));
        made.SetShaderParameter("uSeed", (float)_mat.Seed);
        return made;
    }

    /// <summary>Once per frame while it is visible.</summary>
    /// <param name="ambient">Light from the surroundings on the veil, as a share of what the scene has.</param>
    public void Update(double ambient)
    {
        RenderingServer.MaterialSetParam(_veil.GetRid(), Ambient, (float)ambient);
        RenderingServer.MaterialSetParam(_knob.GetRid(), Ambient, (float)ambient);
        if (_shown == _mat.Changed) return;
        _shown = _mat.Changed;
        _cells.SetData(MarsMat.CellsX, MarsMat.CellsY, false, Image.Format.R8, _mat.State);
        _state.Update(_cells);
    }

    public void Dispose()
    {
        _knobs.Dispose();
        if (GodotObject.IsInstanceValid(Node)) Node.Free();
        _veil.Dispose();
        _parts.Veil.Dispose();
        _parts.Knob.Dispose();
        _state.Dispose();
        _cells.Dispose();
        _picture.Dispose();
    }
}
