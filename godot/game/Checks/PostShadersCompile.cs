using Godot;

namespace Echolot.Game.Checks;

/// <summary>Reads what the import made of every full-screen shader. The import itself is silent about mistakes. Works without a display.</summary>
public sealed class PostShadersCompile : Check
{
    private const string Folder = "res://shaders/post/";

    protected override async Task Run()
    {
        var files = DirAccess.GetFilesAt(Folder).Where(f => f.EndsWith(".glsl")).ToArray();
        Expect(files.Length > 0, "no shaders found");
        foreach (var name in files)
        {
            var file = GD.Load<RDShaderFile>(Folder + name);
            if (file is null)
            {
                Fail(name + " does not load");
                continue;
            }
            if (file.BaseError.Length > 0) Fail($"{name}: {file.BaseError}");
            foreach (var version in file.GetVersionList())
            {
                var code = file.GetSpirV(version);
                var stages = 0;
                foreach (var stage in Enum.GetValues<RenderingDevice.ShaderStage>())
                {
                    if ((int)stage >= (int)RenderingDevice.ShaderStage.Max) continue;
                    var error = code.GetStageCompileError(stage);
                    if (error.Length > 0) Fail($"{name} [{version}] {stage}: {error}");
                    if (code.GetStageBytecode(stage).Length > 0) stages++;
                }
                Expect(stages > 0, $"{name} [{version}] has no code");
            }
        }
        await NextFrame();
    }
}
