using Echolot.Core.Creatures;
using Echolot.Core.Game;
using Echolot.Game.Render.Post;
using Godot;

namespace Echolot.Game.Render.Creatures;

/// <summary>
/// Loads and draws the creatures of <see cref="CloudLife"/>, and frees them when they are gone. Makes that system itself,
/// because the creatures only count as loaded together with their pictures.
/// </summary>
public sealed class CloudLifeView : IRenderPart, IDisposable
{
    private readonly GameCore g;
    private readonly RenderHost _host;
    private readonly AirVeil _veil;
    private readonly CloudNumbers _numbers;
    private FilamentsView? _threads;
    private FloatersView? _herd;
    private bool _disposed;

    public CloudLife Life { get; }

    /// <param name="host">Has a CloudStage and an AirVeil already.</param>
    public CloudLifeView(GameCore game, RenderHost host)
    {
        (g, _host, _veil, _numbers) = (game, host, host.Part<AirVeil>(), host.Part<CloudStage>().Numbers);
        Life = new CloudLife(game, LoadThreads, LoadHerd);
    }

    private async GameTask<Filaments> LoadThreads(FilamentOptions options)
    {
        var made = await FilamentsView.Load(options, Life.Haze);
        _threads?.Dispose();
        _threads = made;
        if (_disposed) made.Dispose();
        else _host.AddChild(made.Root);
        return made.Filaments;
    }

    private async GameTask<Floaters> LoadHerd(FloaterOptions options)
    {
        var made = await FloatersView.Load(options, _veil);
        _herd?.Dispose();
        _herd = made;
        if (_disposed) made.Dispose();
        else _host.AddChild(made.Root);
        return made.Floaters;
    }

    /// <summary>
    /// Draws one of each behind the loading screen: their shaders are long, and they appear in the middle of a flight. Loads the
    /// shared pictures on the way.
    /// </summary>
    public async GameTask Warm()
    {
        var threads = await FilamentsView.Load(new FilamentOptions { Count = 1, Tangles = 0, Droplets = 1 }, null);
        var herd = await FloatersView.Load(new FloaterOptions { Count = 3, Sinkers = 1 }, _veil);
        threads.Update();
        herd.Update(Vector2.Zero);
        await WarmUp.Draw(_host, threads.Root, herd.Root);
        threads.Dispose();
        herd.Dispose();
    }

    void IRenderPart.FrameDone(double real)
    {
        if (_threads is { Filaments.Gone: true })
        {
            _threads.Dispose();
            _threads = null;
        }
        if (_herd is { Floaters.Gone: true })
        {
            _herd.Dispose();
            _herd = null;
        }
        if (_threads is not null) Show(_threads);
        if (_herd is not null) Show(_herd);
    }

    private void Show(FilamentsView view)
    {
        var visible = Life.ThreadsVisible && Life.Threads == view.Filaments;
        if (view.Root.Visible != visible) view.Root.Visible = visible;
        if (!visible) return;
        _host.Place(view.Root, g.World.Camera + Life.ThreadsAt, Life.ThreadsTurn);
        view.Update();
    }

    private void Show(FloatersView view)
    {
        var herd = Life.Jupiter;
        var visible = herd.Placed && herd.Animal == view.Floaters;
        if (view.Root.Visible != visible) view.Root.Visible = visible;
        if (!visible) return;
        _host.Place(view.Root, herd.Origin, herd.Quat);
        var veiled = _host.Post.CloudVeil.IsValid;
        view.Update(veiled ? new Vector2((float)_numbers.OverlayHaze, (float)(g.Get<Clouds>("clouds")?.OverlayZ ?? 40)) : Vector2.Zero);
    }

    public void Dispose()
    {
        _disposed = true;
        _threads?.Dispose();
        _herd?.Dispose();
        _threads = null;
        _herd = null;
    }
}

/// <summary>See <see cref="CloudLifeView.Warm"/>.</summary>
public sealed class CreatureWarmUp(CloudLifeView view) : IGameSystem
{
    public string Name => "creatureWarmUp";
    public GameTask Init() => view.Warm();
}
