using Godot;

namespace Echolot.Game.Render;

/// <summary>Every surface of a mesh that the game calculates is added here, never with AddSurfaceFromArrays itself.</summary>
/// <remarks>
/// The engine gets the content of a Godot array, not the object. To .NET the object is unused from then on, even while the
/// engine still reads: a collection in that moment frees the numbers under its hands, and the program crashes now and then
/// while something loads. The two arguments that are usually left out are such objects, too.
/// </remarks>
internal static class MeshArrays
{
    private static readonly Godot.Collections.Array<Godot.Collections.Array> NoShapes = [];
    private static readonly Godot.Collections.Dictionary NoLevels = [];

    public static void AddArrays(this ArrayMesh mesh, Mesh.PrimitiveType kind, Godot.Collections.Array arrays, Mesh.ArrayFormat flags = 0)
    {
        mesh.AddSurfaceFromArrays(kind, arrays, NoShapes, NoLevels, flags);
        GC.KeepAlive(arrays);
        GC.KeepAlive(mesh);
    }
}
