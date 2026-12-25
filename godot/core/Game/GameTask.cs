using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace Echolot.Core.Game;

/// <summary>
/// Queue of continuations, the counterpart of the browser's microtasks. The game drains it after every step, in order.
/// Belongs to the main thread; Post may be called from any thread.
/// </summary>
public sealed class TaskQueue
{
    [ThreadStatic] private static TaskQueue? _current;

    private readonly Queue<Action> _queue = [];
    private readonly ConcurrentQueue<Action> _fromOutside = [];

    /// <summary>Queue of the game that is running on this thread.</summary>
    public static TaskQueue Current
    {
        get => _current ??= new TaskQueue();
        set => _current = value;
    }

    /// <summary>Told about exceptions of tasks nobody waits for. Cancelled stages are not reported.</summary>
    public Action<Exception>? Unhandled { get; set; }

    internal void Add(Action continuation) => _queue.Enqueue(continuation);

    /// <summary>Hands work from another thread to the next Run.</summary>
    public void Post(Action action) => _fromOutside.Enqueue(action);

    /// <summary>Runs everything that is queued, and what that queues in turn.</summary>
    public void Run()
    {
        var before = _current;
        _current = this;
        try
        {
            while (true)
            {
                if (_queue.TryDequeue(out var next) || _fromOutside.TryDequeue(out next)) next();
                else break;
            }
        }
        finally
        {
            _current = before;
        }
    }
}

/// <summary>Thrown into every wait of a stage that is given up (CANCEL in the browser version).</summary>
public sealed class StageCancelled() : OperationCanceledException("abgebrochen");

/// <summary>
/// A promise with the ordering rules of JavaScript: every await takes exactly one turn through the queue, also if the
/// task is long done, and continuations run in the order in which they were queued. The order of story events depends on
/// it. .NET's Task would run some continuations at once.
/// </summary>
/// <remarks>Single-threaded. Use <see cref="From(Task)"/> for work on other threads.</remarks>
[AsyncMethodBuilder(typeof(GameTaskMethodBuilder))]
public class GameTask
{
    private enum State { Pending, Done, Failed }

    private State _state;
    private ExceptionDispatchInfo? _error;
    private bool _observed;
    private Action? _first;
    private List<Action>? _more;

    public bool IsDone => _state != State.Pending;
    public bool IsFailed => _state == State.Failed;
    public Exception? Error => _error?.SourceException;

    public static GameTask Completed
    {
        get
        {
            var task = new GameTask();
            task.Resolve();
            return task;
        }
    }

    public static GameTask<T> FromResult<T>(T value)
    {
        var task = new GameTask<T>();
        task.Resolve(value);
        return task;
    }

    /// <summary>Never completes.</summary>
    public static GameTask Never => new();

    /// <summary>Completes the task; later calls are ignored, as with a promise.</summary>
    public void Resolve()
    {
        if (_state != State.Pending) return;
        _state = State.Done;
        Release();
    }

    public void Reject(Exception error)
    {
        if (_state != State.Pending) return;
        _state = State.Failed;
        _error = ExceptionDispatchInfo.Capture(error);
        Release();
        if (_observed) return;
        // Like an unhandled rejection: whoever awaits it within this turn still counts.
        var queue = TaskQueue.Current;
        queue.Add(() =>
        {
            if (!_observed && error is not StageCancelled) queue.Unhandled?.Invoke(error);
        });
    }

    private void Release()
    {
        var queue = TaskQueue.Current;
        if (_first is not null) queue.Add(_first);
        if (_more is not null) foreach (var next in _more) queue.Add(next);
        _first = null;
        _more = null;
    }

    internal void OnCompleted(Action continuation)
    {
        _observed = true;
        if (_state != State.Pending) TaskQueue.Current.Add(continuation);
        else if (_first is null) _first = continuation;
        else (_more ??= []).Add(continuation);
    }

    /// <summary>Runs an action when the task is done or has failed, one turn later. Counts as handling the error.</summary>
    public void Finally(Action action) => OnCompleted(action);

    internal void ThrowIfFailed() => _error?.Throw();

    public GameTaskAwaiter GetAwaiter() => new(this);

    /// <summary>Bridges a .NET task; its result arrives on the main thread with the next step.</summary>
    public static GameTask From(Task task)
    {
        var result = new GameTask();
        var queue = TaskQueue.Current;
        task.ContinueWith(t => queue.Post(() =>
        {
            if (t.Exception is { } e) result.Reject(e.GetBaseException());
            else if (t.IsCanceled) result.Reject(new OperationCanceledException());
            else result.Resolve();
        }), TaskScheduler.Default);
        return result;
    }

    public static GameTask<T> From<T>(Task<T> task)
    {
        var result = new GameTask<T>();
        var queue = TaskQueue.Current;
        task.ContinueWith(t => queue.Post(() =>
        {
            if (t.Exception is { } e) result.Reject(e.GetBaseException());
            else if (t.IsCanceled) result.Reject(new OperationCanceledException());
            else result.Resolve(t.Result);
        }), TaskScheduler.Default);
        return result;
    }

    /// <summary>Promise.all without results: done when all are done, failed with the first failure.</summary>
    public static GameTask All(params IReadOnlyList<GameTask> tasks)
    {
        var result = new GameTask();
        var left = tasks.Count;
        if (left == 0) result.Resolve();
        foreach (var task in tasks)
        {
            task.OnCompleted(() =>
            {
                if (task.Error is { } e) result.Reject(e);
                else if (--left == 0) result.Resolve();
            });
        }
        return result;
    }

    /// <summary>Promise.race without results.</summary>
    public static GameTask Race(params IReadOnlyList<GameTask> tasks)
    {
        var result = new GameTask();
        foreach (var task in tasks)
        {
            task.OnCompleted(() =>
            {
                if (task.Error is { } e) result.Reject(e);
                else result.Resolve();
            });
        }
        return result;
    }
}

/// <inheritdoc/>
[AsyncMethodBuilder(typeof(GameTaskMethodBuilder<>))]
public sealed class GameTask<T> : GameTask
{
    private T _value = default!;

    /// <summary>Result of a finished task.</summary>
    public T Value
    {
        get
        {
            ThrowIfFailed();
            return IsDone ? _value : throw new InvalidOperationException("The task is not done yet");
        }
    }

    public void Resolve(T value)
    {
        if (IsDone) return;
        _value = value;
        Resolve();
    }

    public new GameTaskAwaiter<T> GetAwaiter() => new(this);
}

public readonly struct GameTaskAwaiter(GameTask task) : ICriticalNotifyCompletion
{
    /// <summary>Always false: even a finished task gives way once, as in JavaScript.</summary>
    public bool IsCompleted => false;
    public void GetResult() => task.ThrowIfFailed();
    public void OnCompleted(Action continuation) => task.OnCompleted(continuation);
    public void UnsafeOnCompleted(Action continuation) => task.OnCompleted(continuation);
}

public readonly struct GameTaskAwaiter<T>(GameTask<T> task) : ICriticalNotifyCompletion
{
    /// <inheritdoc cref="GameTaskAwaiter.IsCompleted"/>
    public bool IsCompleted => false;
    public T GetResult() => task.Value;
    public void OnCompleted(Action continuation) => task.OnCompleted(continuation);
    public void UnsafeOnCompleted(Action continuation) => task.OnCompleted(continuation);
}

/// <summary>Holds a suspended async method.</summary>
internal sealed class StateMachineBox<TMachine> where TMachine : IAsyncStateMachine
{
    public TMachine Machine = default!;
    public readonly Action MoveNext;
    public StateMachineBox() => MoveNext = () => Machine.MoveNext();
}

public struct GameTaskMethodBuilder
{
    private Action? _moveNext;

    public GameTask Task { get; private init; }

    public static GameTaskMethodBuilder Create() => new() { Task = new GameTask() };
    public readonly void Start<TMachine>(ref TMachine machine) where TMachine : IAsyncStateMachine => machine.MoveNext();
    public readonly void SetStateMachine(IAsyncStateMachine machine) { }
    public readonly void SetResult() => Task.Resolve();
    public readonly void SetException(Exception e) => Task.Reject(e);

    public void AwaitOnCompleted<TAwaiter, TMachine>(ref TAwaiter awaiter, ref TMachine machine)
        where TAwaiter : INotifyCompletion where TMachine : IAsyncStateMachine
    {
        Box(ref machine);
        awaiter.OnCompleted(_moveNext!);
    }

    public void AwaitUnsafeOnCompleted<TAwaiter, TMachine>(ref TAwaiter awaiter, ref TMachine machine)
        where TAwaiter : ICriticalNotifyCompletion where TMachine : IAsyncStateMachine
    {
        Box(ref machine);
        awaiter.UnsafeOnCompleted(_moveNext!);
    }

    private void Box<TMachine>(ref TMachine machine) where TMachine : IAsyncStateMachine
    {
        if (_moveNext is not null) return;
        var box = new StateMachineBox<TMachine>();
        // This builder is a field of the machine: set before the copy, so that the copy knows its box too.
        _moveNext = box.MoveNext;
        box.Machine = machine;
    }
}

public struct GameTaskMethodBuilder<T>
{
    private Action? _moveNext;

    public GameTask<T> Task { get; private init; }

    public static GameTaskMethodBuilder<T> Create() => new() { Task = new GameTask<T>() };
    public readonly void Start<TMachine>(ref TMachine machine) where TMachine : IAsyncStateMachine => machine.MoveNext();
    public readonly void SetStateMachine(IAsyncStateMachine machine) { }
    public readonly void SetResult(T value) => Task.Resolve(value);
    public readonly void SetException(Exception e) => Task.Reject(e);

    public void AwaitOnCompleted<TAwaiter, TMachine>(ref TAwaiter awaiter, ref TMachine machine)
        where TAwaiter : INotifyCompletion where TMachine : IAsyncStateMachine
    {
        Box(ref machine);
        awaiter.OnCompleted(_moveNext!);
    }

    public void AwaitUnsafeOnCompleted<TAwaiter, TMachine>(ref TAwaiter awaiter, ref TMachine machine)
        where TAwaiter : ICriticalNotifyCompletion where TMachine : IAsyncStateMachine
    {
        Box(ref machine);
        awaiter.UnsafeOnCompleted(_moveNext!);
    }

    private void Box<TMachine>(ref TMachine machine) where TMachine : IAsyncStateMachine
    {
        if (_moveNext is not null) return;
        var box = new StateMachineBox<TMachine>();
        _moveNext = box.MoveNext;
        box.Machine = machine;
    }
}
