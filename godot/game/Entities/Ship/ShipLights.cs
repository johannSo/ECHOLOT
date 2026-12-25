using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Entities.Ship;

/// <summary>
/// Port of points() and lights() in src/entities/shipView.ts: halos of navigation lights, flash, landing and flood lamps, and
/// the ship as a bright point from far away. One mesh, one draw call.
/// </summary>
public sealed class ShipLights
{
    private enum Kind { Navigation, Flash, Landing, Point, Flood }

    private static readonly StringName Level = "uLevel", Flood = "uFlood", Bright = "uBright", Pixels = "uPixels", Sunlight = "uSunlight";
    private static readonly Vector2[] Corners = [new(0, 0), new(1, 0), new(1, 1), new(0, 1)];

    private readonly GameCore g;
    private readonly ShaderMaterial _material = new() { Shader = ModelMaterials.Shader("ship_lights") };

    /// <summary>Stands on its own, because the ship's node disappears far away.</summary>
    public MeshInstance3D Node { get; }

    public ShipLights(GameCore game, Dictionary<string, Port> ports)
    {
        g = game;
        List<Vector3> points = [];
        List<Vector2> corners = [];
        List<Color> colors = [];
        List<float> custom = [];
        List<int> indices = [];
        var warm = new Color(1, 0.96f, 0.88f);
        FromPort("light_nav_red", new Color(1, 0.05f, 0.02f), Kind.Navigation);
        FromPort("light_nav_green", new Color(0.06f, 1, 0.32f), Kind.Navigation);
        FromPort("light_nav_white", new Color(0.95f, 0.97f, 1), Kind.Flash);
        FromPort("light_land_0", warm, Kind.Landing);
        FromPort("light_land_1", warm, Kind.Landing);
        foreach (var (pos, dir) in ShipLamps.Floods) Add(pos, dir, warm, Kind.Flood);
        Add(DVec3.Zero, DVec3.UnitY, new Color(1, 0.98f, 0.95f), Kind.Point);

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = corners.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = colors.ToArray();
        arrays[(int)Mesh.ArrayType.Custom0] = custom.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, flags: (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift));
        Node = new MeshInstance3D
        {
            Name = "ship lights", Mesh = mesh, MaterialOverride = _material, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            // The point has a fixed size on the screen, so it is never too small to be drawn.
            CustomAabb = new Aabb(-12, -12, -12, 24, 24, 24),
        };
        _material.RenderPriority = 10;

        void FromPort(string name, Color color, Kind kind)
        {
            if (ports.TryGetValue(name, out var port)) Add(port.Pos, port.Dir, color, kind);
        }

        void Add(DVec3 pos, DVec3 dir, Color color, Kind kind)
        {
            var first = points.Count;
            foreach (var corner in Corners)
            {
                points.Add(pos.ToGodot());
                corners.Add(corner);
                colors.Add(color);
                custom.AddRange([(float)dir.X, (float)dir.Y, (float)dir.Z, (float)kind]);
            }
            indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        }
    }

    /// <param name="shown">Not in the cockpit and not under water.</param>
    /// <param name="power">Power on board, 0…1.</param>
    /// <param name="day">Daylight at the ship, 0…1.</param>
    /// <param name="distance">From the camera in m.</param>
    /// <param name="lamps">Landing and flood lamps.</param>
    public void Late(bool shown, double power, double day, double distance, ShipLamps lamps)
    {
        Node.Visible = shown;
        if (!shown) return;
        var t = g.Time % 1.25;
        double first = (t - 0.06) / 0.022, second = (t - 0.2) / 0.022;
        var flash = Math.Exp(-first * first) + Math.Exp(-second * second);
        var point = distance > 5e6 ? 0 : MathX.Smoothstep(2500, 6000, distance) * Math.Min(1, 9000 / distance);
        _material.SetShaderParameter(Level, new Vector4((float)(power * (0.45 + 0.55 * day)), (float)(power * flash * 9), (float)(lamps.Level * 3.2), (float)point));
        _material.SetShaderParameter(Flood, (float)(lamps.Flood * 1.6));
        _material.SetShaderParameter(Bright, (float)(g.Pipeline.RefLum * (0.5 + 0.5 * day)));
        _material.SetShaderParameter(Pixels, (float)(g.Pipeline.Height / (2 * Math.Tan(g.View.Fov * Math.PI / 360))));
        _material.SetShaderParameter(Sunlight, g.Light.Sun.ToGodot());
    }
}
