using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Godot;

namespace Echolot.Game.Render.Creatures;

/// <summary>Port of src/entities/creatures/tit_film.ts, the part that draws: all rafts in one draw call. <see cref="TitanFilm"/> moves them.</summary>
public sealed class TitanFilmView : IDisposable
{
    private static readonly StringName FilmTime = "uFilmTime", Amps = "uAmps", ZenithName = "uZenith", HorizonName = "uHorizon";

    private readonly TitanFilm _film;
    private readonly ArrayMesh _sheet;
    private readonly ShaderMaterial _material;
    private readonly RowInstances _rafts;

    public Node3D Node { get; } = new() { Name = "TitanFilm" };

    /// <summary>The two pictures of the film; they are shared by all creatures.</summary>
    public static async GameTask<(ImageTexture Normal, ImageTexture Detail)> Pictures()
    {
        var normal = CreatureArt.Normal();
        var detail = CreatureArt.Detail();
        return (await normal, await detail);
    }

    /// <param name="film">Where the rafts are.</param>
    /// <param name="sheet">Its Sheet as a mesh of the engine, belongs to the view from now on.</param>
    /// <param name="pictures">From <see cref="Pictures"/>.</param>
    /// <param name="priority">Order among transparent things: above the sea.</param>
    public TitanFilmView(TitanFilm film, ArrayMesh sheet, (ImageTexture Normal, ImageTexture Detail) pictures, int priority)
    {
        (_film, _sheet) = (film, sheet);
        _material = CreatureArt.Material("titan_film", priority);
        _material.SetShaderParameter("tNormal", pictures.Normal);
        _material.SetShaderParameter("tDetail", pictures.Detail);
        _material.SetShaderParameter("uSwell", Array.ConvertAll(film.Swell, s => new Vector4((float)s.DirX, (float)s.DirZ, (float)s.Length, (float)s.Amp)));
        _material.SetShaderParameter("uSpeed", new Vector3((float)film.Swell[0].Speed, (float)film.Swell[1].Speed, (float)film.Swell[2].Speed));
        _rafts = new RowInstances("Rafts", sheet, _material, film.Rafts.Length);
        _rafts.Count = film.Rafts.Length;
        Node.AddChild(_rafts.Node);
        Update(new DVec3(0.30, 0.17, 0.065), new DVec3(0.52, 0.31, 0.12));
    }

    /// <summary>Once per frame while it is visible.</summary>
    /// <param name="zenith">Luminance of the sky above, mirrored in the film.</param>
    /// <param name="horizon">The same just above the horizon.</param>
    public void Update(in DVec3 zenith, in DVec3 horizon)
    {
        for (var i = 0; i < _film.Rafts.Length; i++)
        {
            var row = _rafts.Rows.Row(i);
            _film.A.AsSpan(i * 4, 4).CopyTo(row);
            _film.B.AsSpan(i * 4, 4).CopyTo(row[4..]);
        }
        _rafts.Rows.Upload();
        var material = _material.GetRid();
        var swell = _film.Swell;
        RenderingServer.MaterialSetParam(material, FilmTime, (float)_film.Time);
        RenderingServer.MaterialSetParam(material, Amps, new Vector3((float)swell[0].Amp, (float)swell[1].Amp, (float)swell[2].Amp));
        RenderingServer.MaterialSetParam(material, ZenithName, zenith.ToGodot());
        RenderingServer.MaterialSetParam(material, HorizonName, horizon.ToGodot());
    }

    public void Dispose()
    {
        _rafts.Dispose();
        if (GodotObject.IsInstanceValid(Node)) Node.Free();
        _sheet.Dispose();
    }
}
