using Echolot.Core.Maths;
using Echolot.Core.World;

namespace Echolot.Core.Game;

/// <summary>
/// A post that is being placed (Session in src/game/posts.ts): the preview, where it is heading, and what the Listener
/// plays meanwhile.
/// </summary>
/// <remarks>
/// The picture draws the glass preview of <see cref="Kind"/> at <see cref="Pos"/> with <see cref="Quat"/> while
/// <see cref="Posts.PreviewShown"/>; <see cref="Ok"/> changes its colour from red to white.
/// </remarks>
public sealed class PostSession : IPlacing
{
    private readonly Action<PostSession> _end;

    internal PostSession(GameCore g, PostOrder order, Action<PostSession> end)
    {
        Order = order;
        _end = end;
        if (g.Get<Eva>("eva") is { } eva) Pos = eva.Pos;
        Source = new SoundSource { Pos = order.Best, Voices = order.Sound.Voices, Omni = true, Tone = order.Sound.Tone };
    }

    public PostOrder Order { get; }
    public string Id => Order.Id;
    public string Kind => Order.Kind;
    public bool Done { get; internal set; }
    public double Level { get; internal set; }
    public bool Close { get; internal set; } = true;
    public string? Word { get; internal set; } = Loc.L("Zu leise", "Too faint");
    /// <summary>Preview, true position and orientation.</summary>
    public DVec3 Pos { get; internal set; }
    public DQuat Quat { get; internal set; } = DQuat.Identity;
    /// <summary>The player is outside on the right world.</summary>
    public bool Live { get; internal set; }
    /// <summary>0 = cannot stand here … 1 = can.</summary>
    public double Ok { get; internal set; }

    internal readonly SoundSource Source;
    /// <summary>Where the preview is heading, its orientation and course (0 = north).</summary>
    internal DVec3 Goal;
    internal DQuat GoalQuat = DQuat.Identity;
    internal double Heading;
    /// <summary>Points for the key and for the word.</summary>
    internal DVec3 Hand, Top;
    /// <summary>Point ahead for which the goal was chosen, and seconds since then.</summary>
    internal DVec3 Last;
    internal double Since = 1;
    internal bool Fresh = true;
    /// <summary>The word that is on the screen.</summary>
    internal string Shown = "";
    /// <summary>Free of rocks around the best place.</summary>
    internal RockCircle? Circle;
    internal DVec3? Cleared;

    public void Cancel()
    {
        if (!Done) _end(this);
    }
}
