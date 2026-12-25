using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Godot;

namespace Echolot.Game.Render.Creatures;

/// <summary>Draws the floating threads of Venus (<see cref="Filaments"/>) and the droplets among them, two calls.</summary>
public sealed class FilamentsView : IDisposable
{
    private static readonly StringName Time = "uCrTime", Player = "uP", Drift = "uDrift", Amount = "uAmount", Free = "uFree", Extinction = "uCrExtinction", Inscatter = "uCrInscatter";

    private readonly ShaderMaterial _threadMaterial = CreatureArt.Material("venus_thread", 2), _dropletMaterial = CreatureArt.Material("venus_droplets", 3);
    private readonly RowInstances _threads;
    private readonly MeshInstance3D _droplets;
    private readonly CreatureMedium? _haze;

    public Filaments Filaments { get; }
    public Node3D Root { get; } = new() { Name = "threads", Visible = false };

    /// <param name="ribbon">Made from <see cref="Filaments.Ribbon"/>; belongs to this object from now on, as the droplets do.</param>
    private FilamentsView(Filaments filaments, ArrayMesh ribbon, ArrayMesh droplets, Texture2D normal, CreatureMedium? haze)
    {
        (Filaments, _haze) = (filaments, haze);
        _threadMaterial.SetShaderParameter("tNormal", normal);
        _threadMaterial.SetShaderParameter("uBox", (float)filaments.Box);
        _threads = new RowInstances("venus_threads", ribbon, _threadMaterial, filaments.Threads);
        for (var i = 0; i < filaments.Threads; i++)
        {
            var row = _threads.Rows.Row(i);
            filaments.A.AsSpan(i * 4, 4).CopyTo(row);
            filaments.B.AsSpan(i * 4, 4).CopyTo(row[4..]);
            filaments.C.AsSpan(i * 4, 4).CopyTo(row[8..]);
        }
        _threads.Rows.Upload();
        _threads.Count = filaments.Threads;
        _droplets = FarMesh.Create("venus_droplets", droplets, _dropletMaterial);
        Root.AddChild(_threads.Node);
        Root.AddChild(_droplets);
    }

    public static async GameTask<FilamentsView> Load(FilamentOptions options, CreatureMedium? haze)
    {
        var normal = await CreatureArt.Normal();
        var (filaments, ribbon, droplets) = await Assets.Run(() =>
        {
            var made = new Filaments(options);
            return (made, CreatureArt.Mesh(made.Ribbon), Points(made.DropletPlaces));
        });
        return new FilamentsView(filaments, ribbon, droplets, normal, haze);
    }

    private static ArrayMesh Points(float[] places)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = System.Runtime.InteropServices.MemoryMarshal.Cast<float, Vector3>(places).ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Points, arrays);
        return mesh;
    }

    /// <summary>Hands the numbers of this frame over.</summary>
    public void Update()
    {
        if (_droplets.Visible != Filaments.DropletsVisible) _droplets.Visible = Filaments.DropletsVisible;
        Rid threads = _threadMaterial.GetRid(), droplets = _dropletMaterial.GetRid();
        foreach (var material in (ReadOnlySpan<Rid>)[threads, droplets])
        {
            RenderingServer.MaterialSetParam(material, Time, (float)Filaments.Time);
            RenderingServer.MaterialSetParam(material, Player, Filaments.Player.ToGodot());
            RenderingServer.MaterialSetParam(material, Drift, Filaments.Drift.ToGodot());
        }
        RenderingServer.MaterialSetParam(threads, Amount, (float)Filaments.Amount);
        RenderingServer.MaterialSetParam(threads, Free, (float)Filaments.Near);
        if (_haze is null) return;
        RenderingServer.MaterialSetParam(threads, Extinction, _haze.Extinction.ToGodot());
        RenderingServer.MaterialSetParam(threads, Inscatter, _haze.Inscatter.ToGodot());
    }

    public void Dispose()
    {
        Filaments.Dispose();
        _threads.Dispose();
        if (GodotObject.IsInstanceValid(Root)) Root.Free();
        _dropletMaterial.Dispose();
    }
}
