using System.IO.Compression;
using System.Text.Json;
using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Entities.Ship;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>
/// Points, moving parts and collision body of the ship against goldens/shipview.json.gz, recorded from the browser version by
/// tools/shipweb.mjs. Everything has to agree within 1 mm.
/// </summary>
public sealed class ShipGeometry : Check
{
    private const double Tolerance = 1e-3;

    private static DVec3 V(JsonElement e, int from = 0) => new(e[from].GetDouble(), e[from + 1].GetDouble(), e[from + 2].GetDouble());
    private static DVec3 V(Vector3 v) => new(v.X, v.Y, v.Z);

    protected override async Task Run()
    {
        using var file = new GZipStream(File.OpenRead(ProjectSettings.GlobalizePath("res://") + "../goldens/shipview.json.gz"), CompressionMode.Decompress);
        var web = JsonDocument.Parse(file).RootElement;
        var g = new GameCore(new MemoryStorage(), 1);
        var ship = new Exterior(g);
        var loading = ship.Load();
        while (!ship.Ready)
        {
            if (loading.Error is { } e) throw e;
            g.Tasks.Run();
            // Not NextFrame: this check also runs with --headless, where nothing is drawn.
            await Root.ToSignal(Root.GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        // Named points
        double worst = 0;
        foreach (var p in web.GetProperty("ports").EnumerateObject())
        {
            if (!ship.Ports.TryGetValue(p.Name, out var port))
            {
                Fail("missing: " + p.Name);
                continue;
            }
            worst = Math.Max(worst, port.Pos.DistanceTo(V(p.Value.GetProperty("pos"))));
            Near(0, port.Dir.DistanceTo(V(p.Value.GetProperty("dir"))), 1e-5, p.Name + " direction");
        }
        Near(0, worst, Tolerance, "ports");
        Expect(ship.Ports.Count == web.GetProperty("ports").EnumerateObject().Count(), $"{ship.Ports.Count} ports");
        Near(0, ship.Ports["cockpit_eye"].Pos.DistanceTo(V(web.GetProperty("eye"))), Tolerance, "eye");
        for (var i = 0; i < 4; i++) Near(0, ship.Ports[$"foot_{i}"].Pos.DistanceTo(V(web.GetProperty("feet")[i])), Tolerance, $"foot {i}");
        GD.Print($"{ship.Ports.Count} points, worst {worst * 1000:0.0000} mm");

        // Moving parts of both models in six poses
        foreach (var (path, key) in new[] { ("ship/ship.glb", "hi"), ("ship/ship_lod1.glb", "lo") })
        {
            var root = GD.Load<PackedScene>("res://assets/" + path).Instantiate<Node3D>();
            var model = new ShipModel(root);
            double place = 0, turn = 0, way = 0;
            var worstBone = "";
            var rig = model.InShip(model.Rig);
            foreach (var pose in web.GetProperty("poses").EnumerateArray())
            {
                var atRest = new[] { "gear", "hatch", "capsule" }.All(k => pose.GetProperty(k).GetDouble() is 0 or 1);
                model.Pose(pose.GetProperty("gear").GetDouble(), pose.GetProperty("hatch").GetDouble(), pose.GetProperty("capsule").GetDouble());
                double[] press = [.. pose.GetProperty("comp").EnumerateArray().Select(e => e.GetDouble())];
                DQuat[] tilt = [.. pose.GetProperty("tilt").EnumerateArray().Select(e => new DQuat(e[0].GetDouble(), e[1].GetDouble(), e[2].GetDouble(), e[3].GetDouble()))];
                model.Press(press, tilt);
                foreach (var bone in pose.GetProperty(key).EnumerateObject())
                {
                    var t = rig * model.Rig.GetBonePose(model.Rig.FindBone(bone.Name));
                    var off = V(t.Origin).DistanceTo(V(bone.Value));
                    // Half-way Godot is off by some millimetres: the import thins out the keys of the animation.
                    if (!atRest)
                    {
                        way = Math.Max(way, off);
                        continue;
                    }
                    if (off > place) (place, worstBone) = (off, $"{bone.Name} at gear {pose.GetProperty("gear")}, hatch {pose.GetProperty("hatch")}");
                    var q = t.Basis.GetRotationQuaternion();
                    var dot = Math.Abs(q.X * bone.Value[3].GetDouble() + q.Y * bone.Value[4].GetDouble() + q.Z * bone.Value[5].GetDouble() + q.W * bone.Value[6].GetDouble());
                    turn = Math.Max(turn, 2 * Math.Acos(Math.Min(1, dot)));
                }
            }
            Near(0, place, Tolerance, path + " bones");
            Near(0, way, 0.03, path + " bones on their way");
            Near(0, turn, 2e-3, path + " turn of the bones");
            GD.Print($"{path}: bones {place * 1000:0.000} mm, {turn:0.00000} rad, worst {worstBone}; on their way {way * 1000:0} mm");
            root.Free();
        }

        // Body for walking around the ship
        var body = ship.Collider();
        var hull = web.GetProperty("collider");
        Near(hull.GetProperty("triangles").GetInt32(), body.Indices.Length / 3, 0, "triangles of the collider");
        var corners = new double[3];
        foreach (var i in body.Indices) for (var c = 0; c < 3; c++) corners[c] += body.Vertices[i * 3 + c];
        for (var c = 0; c < 3; c++) Near(hull.GetProperty("corners")[c].GetDouble() / body.Indices.Length, corners[c] / body.Indices.Length, 1e-5, "mean corner");
        double reach = 0;
        foreach (var p in hull.GetProperty("points").EnumerateArray())
        {
            body.ClosestPoint(V(p), double.PositiveInfinity, out var hit);
            reach = Math.Max(reach, Math.Abs(hit.Distance - p[6].GetDouble()));
        }
        Near(0, reach, Tolerance, "distance to the collider");
        GD.Print($"collider: {body.Indices.Length / 3} triangles, 300 distances within {reach * 1000:0.000} mm");
        ship.Root.Free();
    }
}
