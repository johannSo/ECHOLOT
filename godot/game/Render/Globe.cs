using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Core.World;
using Godot;

namespace Echolot.Game.Render;

/// <summary>
/// Port of the class Globe in src/render/globe.ts: a cap of rings around the point below the camera, reaching exactly to the
/// horizon. Shaders include globe.gdshaderinc.
/// </summary>
public sealed class Globe
{
    private const int Rings = 96, Segments = 256;
    private static readonly StringName Nad = "uNad", Tan = "uTan", Bit = "uBit", Height = "uH", Radius = "uRad", Theta = "uThM", Flat = "uFl", Rot = "uRot", SunB = "uSunB", E = "uE";
    private static ArrayMesh? _fine, _coarse;

    private readonly BodyDef _body;

    public MeshInstance3D Node { get; }
    public ShaderMaterial Material { get; }
    public double R { get; }
    /// <summary>Camera in body axes (true position), body axes to reference axes and back.</summary>
    public DVec3 Camera { get; private set; }
    public DQuat Turn { get; private set; }
    public DQuat Back { get; private set; }
    public double Distance { get; private set; } = 1e12;
    /// <summary>Height of the camera above the ball.</summary>
    public double H { get; private set; } = 1e12;
    /// <summary>Direction to the sun in body axes, and its light there.</summary>
    public DVec3 Sun { get; private set; }
    public double SunE { get; private set; }

    public Globe(BodyDef body, double radius, string shader)
    {
        _body = body;
        R = radius;
        Material = FarMesh.Material(shader);
        Material.SetShaderParameter(Radius, (float)radius);
        Material.SetShaderParameter(Flat, (float)(1 - body.Flat));
        Node = FarMesh.Create("globe_" + body.Id, _fine ??= Cap(1), Material);
    }

    /// <summary>In the distance 24 x 128 parts are enough: the outline moves by less than 0.15 pixels.</summary>
    public void Coarse(bool on)
    {
        var mesh = on ? _coarse ??= Cap(4) : _fine;
        if (Node.Mesh != mesh) Node.Mesh = mesh;
    }

    /// <summary>Computes the place of camera and sun; false if the camera is below the ball.</summary>
    public bool Place(WorldModel w)
    {
        var centre = w.BodyPos(_body.Id);
        Turn = w.BodyQuat(_body.Id);
        Back = Turn.Inverse();
        Camera = (w.Camera - centre).Rotate(Back);
        Distance = Camera.Length;
        var n = new DVec3(Camera.X, Camera.Y / (1 - _body.Flat), Camera.Z);
        var r = n.Length;
        n /= r;
        H = r - R;
        Sun = (w.BodyPos("sun") - centre).Normalized().Rotate(Back);
        SunE = w.SunE(centre);
        if (H < 1) return false;
        var t = (Math.Abs(n.Y) < 0.9 ? DVec3.UnitY : DVec3.UnitX).Cross(n).Normalized();
        Material.SetShaderParameter(Nad, n.ToGodot());
        Material.SetShaderParameter(Tan, t.ToGodot());
        Material.SetShaderParameter(Bit, n.Cross(t).ToGodot());
        Material.SetShaderParameter(Height, (float)H);
        Material.SetShaderParameter(Theta, (float)Math.Atan2(Math.Sqrt(H * (2 * R + H)), R));
        Material.SetShaderParameter(Rot, Turn.ToGodotBasis());
        Material.SetShaderParameter(SunB, Sun.ToGodot());
        Material.SetShaderParameter(E, new Vector3((float)SunE, (float)(SunE * 0.985), (float)(SunE * 0.955)));
        return true;
    }

    /// <summary>Ring 0…1, cosine and sine; the vertex shader makes positions of them.</summary>
    private static ArrayMesh Cap(int step)
    {
        int rings = Rings / step, segments = Segments / (step > 1 ? 2 : 1), row = segments + 1;
        var points = new Vector3[(rings + 1) * row];
        for (var i = 0; i <= rings; i++)
        {
            for (var j = 0; j <= segments; j++)
            {
                var a = (double)(j % segments) / segments * Math.PI * 2;
                points[i * row + j] = new Vector3((float)i / rings, (float)Math.Cos(a), (float)Math.Sin(a));
            }
        }
        var index = new int[rings * segments * 6];
        var o = 0;
        for (var i = 0; i < rings; i++)
        {
            for (var j = 0; j < segments; j++)
            {
                int a = i * row + j, b = a + row;
                foreach (var k in (ReadOnlySpan<int>)[a, b, a + 1, a + 1, b, b + 1]) index[o++] = k;
            }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points;
        arrays[(int)Mesh.ArrayType.Index] = index;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }
}
