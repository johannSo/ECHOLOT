namespace Echolot.Core;

/// <summary>
/// Port of src/core/events.ts. Event names are listed in docs/ENGINE.md. Payloads are small records whose property
/// names match the fields of the browser version (first letter lower case there).
/// </summary>
public sealed class Events
{
    private readonly Dictionary<string, List<Action<object?>>> _handlers = [];

    /// <summary>Sees every event before its handlers (recording, tests).</summary>
    public Action<string, object?>? Tap { get; set; }

    /// <summary>Subscribes; the returned action unsubscribes.</summary>
    public Action On(string name, Action<object?> handler)
    {
        if (!_handlers.TryGetValue(name, out var list)) _handlers[name] = list = [];
        // Copy on write: a running Emit keeps iterating over the list it started with, as the browser version does.
        _handlers[name] = [.. list, handler];
        return () => _handlers[name] = [.. _handlers[name].Where(h => h != handler)];
    }

    /// <summary>Subscribes with a typed payload; a missing payload arrives as default.</summary>
    public Action On<T>(string name, Action<T> handler) => On(name, payload => handler(payload is T typed ? typed : default!));

    public Action Once(string name, Action<object?> handler)
    {
        Action off = null!;
        off = On(name, payload =>
        {
            off();
            handler(payload);
        });
        return off;
    }

    public void Emit(string name, object? payload = null)
    {
        Tap?.Invoke(name, payload);
        if (!_handlers.TryGetValue(name, out var list)) return;
        foreach (var handler in list) handler(payload);
    }

    /// <summary>Completes with the payload of the next event of this name.</summary>
    public Task<object?> Wait(string name)
    {
        var source = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Once(name, source.SetResult);
        return source.Task;
    }
}
