using System.Reflection;

namespace Echolot.Tests;

public class CoreTests
{
    [Fact]
    public void CoreHasNoGodotReference()
    {
        var core = Assembly.Load("Echolot.Core");
        Assert.DoesNotContain(core.GetReferencedAssemblies(), a => a.Name!.StartsWith("Godot", StringComparison.OrdinalIgnoreCase));
    }
}
