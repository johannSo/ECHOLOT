using System.Reflection;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>Counts what the engine reports as an error, such as shaders that do not compile.</summary>
internal sealed partial class ErrorCounter : Logger
{
    private int _count;
    public int Count => Volatile.Read(ref _count);
    public string First { get; private set; } = "";

    public override void _LogError(string function, string file, int line, string code, string rationale, bool editorNotify, int errorType, Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
    {
        if (errorType == (int)ErrorType.Warning) return;
        if (Interlocked.Increment(ref _count) == 1) First = $"{(rationale.Length > 0 ? rationale : code)} ({file}:{line})";
    }
}

/// <summary>
/// A test that needs the engine: godot --path godot/game -- --check Name. Every class in this folder that derives from
/// Check is found by its class name. Run reports failures with Fail and may wait for frames with NextFrame.
/// </summary>
public abstract class Check
{
    public Node Root { get; private set; } = null!;
    public int Failures { get; private set; }

    protected abstract Task Run();

    protected void Fail(string text)
    {
        Failures++;
        GD.Print("FAIL ", text);
    }

    protected void Expect(bool condition, string text)
    {
        if (!condition) Fail(text);
    }

    protected void Near(double expected, double actual, double tolerance, string what) =>
        Expect(Math.Abs(expected - actual) <= tolerance, $"{what}: expected {expected}, got {actual} (tolerance {tolerance})");

    protected async Task NextFrame(int count = 1)
    {
        // Without a display (--headless) nothing is drawn, and the engine never reports a finished frame.
        var headless = DisplayServer.GetName() == "headless";
        for (var i = 0; i < count; i++)
        {
            if (headless) await Root.ToSignal(Root.GetTree(), SceneTree.SignalName.ProcessFrame);
            else await Root.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        }
    }

    /// <summary>Runs one check by name, or all with "all"; the result is the exit code.</summary>
    public static async Task<int> Execute(Node root, string name)
    {
        var types = Assembly.GetExecutingAssembly().GetTypes().Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(Check)) && (name == "all" || t.Name == name)).ToArray();
        if (types.Length == 0)
        {
            GD.Print("no check named ", name);
            return 2;
        }
        var failures = 0;
        var errors = new ErrorCounter();
        OS.AddLogger(errors);
        foreach (var type in types)
        {
            var before = errors.Count;
            var check = (Check)Activator.CreateInstance(type)!;
            check.Root = root;
            try
            {
                await check.Run();
            }
            catch (Exception e)
            {
                check.Fail(e.ToString());
            }
            if (errors.Count > before) check.Fail($"{errors.Count - before} errors of the engine, the first since the start: {errors.First}");
            failures += check.Failures;
            GD.Print(check.Failures == 0 ? "ok   " : "BAD  ", type.Name);
        }
        OS.RemoveLogger(errors);
        return failures == 0 ? 0 : 1;
    }
}
