using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Ship;

/// <summary>
/// Port of src/entities/ship/ground.ts: shade below the hull, plates sunk into the ground, trace of the blast. A net that
/// follows the ground and multiplies it (one draw call). It is laid out over several frames.
/// </summary>
public sealed class GroundMark
{
    private const int Rings = 34, Sides = 72, PointsPerFrame = 180;
    private const double Radius = 30;
    private static readonly StringName East = "uEast", South = "uSouth", Axis = "uAxis", Mark = "uMark", Scour = "uScour", Seed = "uSeed";
    private static readonly StringName[] Feet = ["uFeet0", "uFeet1", "uFeet2", "uFeet3"];

    private readonly GameCore g;
    private readonly RenderHost _host;
    private readonly ShaderMaterial _material = new() { Shader = ModelMaterials.Shader("ground_mark") };
    private readonly ArrayMesh _mesh = new();
    private readonly Vector2[] _flat;
    private readonly Vector3[] _points, _normals;
    private readonly int[] _indices;
    private readonly Godot.Collections.Array _arrays = [];
    private DVec3 _origin, _east, _south;
    private Vector2 _axis = new(0, 1);
    private string _body = "";
    private int _built;
    private double _there, _scour, _strength, _give;

    public MeshInstance3D Node { get; }
    public DVec3 Origin => _origin;
    public bool Live { get; private set; }

    public GroundMark(GameCore game, RenderHost host)
    {
        g = game;
        _host = host;
        const int n = Rings * Sides + 1;
        _flat = new Vector2[n];
        _points = new Vector3[n];
        _normals = new Vector3[n];
        for (var i = 0; i < Rings; i++)
        {
            var r = Radius * Math.Pow((i + 1.0) / Rings, 1.55);
            for (var j = 0; j < Sides; j++)
            {
                var (sin, cos) = Math.SinCos((j + (i & 1) * 0.5) / Sides * Math.Tau);
                _flat[Id(i, j)] = new Vector2((float)(cos * r), (float)(sin * r));
            }
        }
        var indices = new List<int>();
        for (var j = 0; j < Sides; j++) indices.AddRange([0, Id(0, j + 1), Id(0, j)]);
        for (var i = 0; i < Rings - 1; i++)
        {
            for (var j = 0; j < Sides; j++)
            {
                int a = Id(i, j), b = Id(i, j + 1), c = Id(i + 1, j), d = Id(i + 1, j + 1);
                indices.AddRange((i & 1) != 0 ? [a, b, d, a, d, c] : [a, b, c, b, d, c]);
            }
        }
        // Godot's front faces turn clockwise. From the back it would flip the normals, and the ground would shadow itself.
        for (var i = 0; i < indices.Count; i += 3) (indices[i + 1], indices[i + 2]) = (indices[i + 2], indices[i + 1]);
        _indices = [.. indices];
        Node = new MeshInstance3D
        {
            Name = "landing mark", Mesh = _mesh, MaterialOverride = _material, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            CustomAabb = new Aabb(-40, -40, -40, 80, 80, 80),
        };
        // Below dust and flames
        _material.RenderPriority = -20;

        static int Id(int ring, int side) => 1 + ring * Sides + (side + Sides) % Sides;
    }

    /// <summary>A new landing place.</summary>
    /// <param name="center">True position.</param>
    /// <param name="forward">Where the bow points.</param>
    /// <param name="scour">Colour factor of ground blown free.</param>
    /// <param name="strength">Of the trace, 0…1.</param>
    /// <param name="give">How much the ground gives way.</param>
    public void Start(in DVec3 center, in DVec3 forward, in Vector3 scour, double strength, double give)
    {
        var terrain = g.Terrain!;
        var up = center.Normalized();
        var (east, north) = MathX.EastNorth(up);
        (_east, _south) = (east, -north);
        _origin = up * (g.World.Ref.R + terrain.HeightAt(up));
        _built = 0;
        Live = true;
        _body = g.World.Ref.Id;
        _there = _strength = 0;
        _scour = strength;
        _give = give;
        _material.SetShaderParameter(East, _east.ToGodot());
        _material.SetShaderParameter(South, _south.ToGodot());
        _material.SetShaderParameter(Scour, scour);
        _material.SetShaderParameter(Seed, (float)(Math.Abs(center.X + center.Z) % 97 + 1));
        Turn(forward);
    }

    public void Turn(in DVec3 forward)
    {
        _axis = new Vector2((float)forward.Dot(_east), (float)forward.Dot(_south)).Normalized();
        _material.SetShaderParameter(Axis, _axis);
    }

    /// <summary>Presses plate i into the ground at a true position.</summary>
    public void Foot(int i, in DVec3 pos, double radius)
    {
        var d = pos - _origin;
        double e = d.Dot(_east), s = d.Dot(_south);
        _material.SetShaderParameter(Feet[i], new Vector4((float)(e * -_axis.Y + s * _axis.X), (float)(e * _axis.X + s * _axis.Y), 0, (float)radius));
    }

    public void NoFoot(int i) => _material.SetShaderParameter(Feet[i], new Vector4(1000, 1000, 0, 0.1f));

    /// <summary>The trace gets at least this strong.</summary>
    public void ScourTo(double strength) => _scour = Math.Max(_scour, strength);

    private void Build()
    {
        var terrain = g.Terrain!;
        var end = Math.Min(_flat.Length, _built + PointsPerFrame);
        for (; _built < end; _built++)
        {
            var p = _origin.AddScaled(_east, _flat[_built].X).AddScaled(_south, _flat[_built].Y);
            p *= (g.World.Ref.R + terrain.HeightAt(p.Normalized())) / p.Length;
            _normals[_built] = terrain.NormalAt(p, 0.35).ToGodot();
            _points[_built] = (p - _origin).ToGodot();
        }
        if (_built < _flat.Length) return;
        if (_arrays.Count == 0)
        {
            _arrays.Resize((int)Mesh.ArrayType.Max);
            _arrays[(int)Mesh.ArrayType.TexUV] = _flat;
            _arrays[(int)Mesh.ArrayType.Index] = _indices;
        }
        _arrays[(int)Mesh.ArrayType.Vertex] = _points;
        _arrays[(int)Mesh.ArrayType.Normal] = _normals;
        _mesh.ClearSurfaces();
        _mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, _arrays);
    }

    /// <param name="dt">Seconds.</param>
    /// <param name="ship">The ship stands here or is about to.</param>
    public void Update(double dt, bool ship)
    {
        if (!Live || g.Ground is null || g.World.Ref.Id != _body)
        {
            Node.Visible = false;
            return;
        }
        if (_built < _flat.Length) Build();
        var ready = _built >= _flat.Length;
        Node.Visible = ready && g.World.Camera.DistanceToSq(_origin) < 4e6;
        if (!ready) return;
        _there += ((ship ? 1 : 0) - _there) * (1 - Math.Exp(-dt * 5));
        _strength += (_scour - _strength) * (1 - Math.Exp(-dt * 1.2));
        if (!Node.Visible) return;
        _material.SetShaderParameter(Mark, new Vector3((float)_there, (float)_strength, (float)_give));
        _host.Place(Node, _origin);
    }
}
