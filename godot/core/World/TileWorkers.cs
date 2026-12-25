using System.Collections.Concurrent;

namespace Echolot.Core.World;

public sealed class RockData
{
    public RockJob Job;
    public readonly List<Rock> Rocks = [];
}

/// <summary>
/// Threads that build tiles, rocks and far shadows; takes the place of the terrain workers of the browser version.
/// Requests and results go through queues, all methods are meant for the main thread. Far shadows have a thread of their
/// own with low priority, so that they never delay a tile.
/// </summary>
public sealed class TileWorkers : IDisposable
{
    private readonly record struct Work(bool IsTile, TileJob Tile, RockJob Rocks);

    private readonly BlockingCollection<Work> _requests = [];
    private readonly BlockingCollection<ShadeJob> _shadeRequests = [];
    private readonly ConcurrentQueue<TileData> _tiles = [];
    private readonly ConcurrentQueue<RockData> _rocks = [];
    private readonly ConcurrentQueue<ShadeData> _shades = [];
    private readonly ConcurrentBag<TileData> _spareTiles = [];
    private readonly ConcurrentBag<RockData> _spareRocks = [];
    private readonly Thread[] _threads;
    private volatile bool _stop;
    private int _inFlight;

    public int Count { get; }

    /// <summary>Tiles and rock cells requested and not yet built.</summary>
    public int InFlight => Volatile.Read(ref _inFlight);

    /// <summary>Threads that are still running, with the one for far shadows.</summary>
    public int Alive => _threads.Count(t => t.IsAlive);

    /// <summary>The first error of a worker, or null. The game reports it; the threads go on with the next job.</summary>
    public Exception? Error { get; private set; }

    public TileWorkers(HeightInit init, int count)
    {
        Count = Math.Max(1, count);
        _threads = new Thread[Count + 1];
        for (var i = 0; i < Count; i++) _threads[i] = Start($"Terrain {i}", ThreadPriority.BelowNormal, () => BuildTiles(new HeightField(init)));
        _threads[Count] = Start("Far shadows", ThreadPriority.Lowest, () => BuildShades(new HeightField(init)));
    }

    private static Thread Start(string name, ThreadPriority priority, ThreadStart run)
    {
        var thread = new Thread(run) { Name = name, IsBackground = true, Priority = priority };
        thread.Start();
        return thread;
    }

    public void Request(in TileJob job)
    {
        Interlocked.Increment(ref _inFlight);
        _requests.Add(new Work(true, job, default));
    }

    public void Request(in RockJob job)
    {
        Interlocked.Increment(ref _inFlight);
        _requests.Add(new Work(false, default, job));
    }

    public void Request(in ShadeJob job) => _shadeRequests.Add(job);

    public bool TryTake(out TileData tile) => _tiles.TryDequeue(out tile!);
    public bool TryTake(out RockData rocks) => _rocks.TryDequeue(out rocks!);
    public bool TryTake(out ShadeData shade) => _shades.TryDequeue(out shade!);

    /// <summary>Gives the arrays back after the upload.</summary>
    public void Recycle(TileData tile) => _spareTiles.Add(tile);
    public void Recycle(RockData rocks) => _spareRocks.Add(rocks);

    private void BuildTiles(HeightField field)
    {
        var builder = new TileBuilder(field);
        foreach (var request in _requests.GetConsumingEnumerable())
        {
            if (_stop) return;
            try
            {
                if (request.IsTile)
                {
                    if (!_spareTiles.TryTake(out var tile)) tile = new TileData();
                    builder.Build(request.Tile, tile);
                    _tiles.Enqueue(tile);
                }
                else
                {
                    if (!_spareRocks.TryTake(out var rocks)) rocks = new RockData();
                    rocks.Job = request.Rocks;
                    RockScatter.Fill(field, request.Rocks, rocks.Rocks);
                    _rocks.Enqueue(rocks);
                }
            }
            catch (Exception e)
            {
                Error ??= e;
            }
            finally
            {
                Interlocked.Decrement(ref _inFlight);
            }
        }
    }

    private void BuildShades(HeightField field)
    {
        var builder = new ShadeBuilder(field);
        foreach (var job in _shadeRequests.GetConsumingEnumerable())
        {
            if (_stop) return;
            try
            {
                if (builder.Build(job, () => _stop) is { } data) _shades.Enqueue(data);
            }
            catch (Exception e)
            {
                Error ??= e;
            }
        }
    }

    /// <summary>Stops after the current job of each thread and waits for that.</summary>
    public void Dispose()
    {
        if (_stop) return;
        _stop = true;
        _requests.CompleteAdding();
        _shadeRequests.CompleteAdding();
        foreach (var thread in _threads) thread.Join();
        _requests.Dispose();
        _shadeRequests.Dispose();
    }
}
