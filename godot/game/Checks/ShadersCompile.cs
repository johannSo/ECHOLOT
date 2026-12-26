using Godot;

namespace Echolot.Game.Checks;

/// <summary>Loads and draws every shader once: compile errors show up as engine errors in the log.</summary>
public sealed class ShadersCompile : Check
{
    protected override async Task Run()
    {
        var camera = new Camera3D { Position = new Vector3(0, 0, 3) };
        Root.AddChild(camera);
        camera.MakeCurrent();
        foreach (var file in DirAccess.GetFilesAt("res://shaders").Where(f => f.EndsWith(".gdshader")))
        {
            var shader = GD.Load<Shader>("res://shaders/" + file);
            Expect(shader is not null, file + " does not load");
            if (shader is null || shader.GetMode() != Shader.Mode.Spatial) continue;
            Root.AddChild(new MeshInstance3D { Mesh = new BoxMesh(), MaterialOverride = new ShaderMaterial { Shader = shader } });
            // As with DOUBLE_SIDED in flesh.ts: only what is drawn from behind as well turns its normal towards the viewer.
            // flesh.gdshaderinc counts on cull_front for the others, since Godot turns the normal round there.
            if (shader.Code.Contains("flesh_body.gdshaderinc")) Expect(shader.Code.Contains(shader.Code.Contains("#define CR_DOUBLE") ? "cull_disabled" : "cull_front"), file + ": CR_DOUBLE and the sides that are drawn do not fit together");
            Expect(shader.GetShaderUniformList().Count > 0 || !shader.Code.Contains("uniform"), file + " does not compile");
        }
        await NextFrame(3);
    }
}
