using System.Text;
using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Story.Coop;

// Own work beside the story (Jobs.cs), and tasks side by side.
public sealed partial class CrewCtx
{
    /// <summary>What stands in the display: goal, objective, line of keys.</summary>
    internal readonly record struct Shown(Goal Goal, Txt Text, Txt Hint);

    private readonly record struct Mark(Func<DVec3?> Pos, string Label, string Kind, double MinDist, bool? Edge);

    /// <summary>One task of <see cref="Par"/>: own objective, own goal, own markers. What is shown is chosen by whoever leads.</summary>
    private sealed class Lane(string id, CrewCtx ctx)
    {
        public readonly string Id = id;
        public readonly CrewCtx Ctx = ctx;
        public readonly OrderedDictionary<string, Mark> Marks = [];
        public Goal Goal = new() { Kind = "wait" };
        public Txt Text, Hint;
        /// <summary>Its line in the list of tasks.</summary>
        public string Title = "";
        public bool Done, Fresh = true, Front;

        public void Clear()
        {
            Text = Hint = default;
            Goal = new Goal { Kind = "wait" };
            Fresh = true;
        }
    }

    /// <summary>What the story shows.</summary>
    private Shown _ask = new(new Goal { Kind = "wait" }, default, default);
    private bool _own;

    // ---------- Own work beside the story ----------

    /// <summary>Own work may be shown at all.</summary>
    public bool Open => !Dead && !Crew.Quiet && !Fast && !S.Cine && !S.Recovering;

    /// <summary>The story wants nothing now that this player could do: it is talking, or somebody else flies.</summary>
    public bool Free
    {
        get
        {
            if (!Open) return false;
            var kind = _ask.Goal.Kind;
            if (kind == "wait") return true;
            if (Out || G.Mode == "dive") return false;
            return Flying.Contains(kind) ? !Crew.Pilot || G.Mode == "cruise" : kind == "enter";
        }
    }

    public bool Ended => Dead;

    /// <summary>What the stage wants, also while own work is shown.</summary>
    public Goal Asks => _ask.Goal;

    /// <summary>And how it is done: the way on may never vanish behind own work.</summary>
    public string? AsksHow => _ask.Hint.Now;

    /// <summary>On foot the display belongs to others (free exploration): the end of own work does not bring back the empty one.</summary>
    internal bool LeaveFoot { get; set; }

    /// <summary>Shows own work instead of waiting; null = the story again.</summary>
    internal void Work(Shown? work)
    {
        if (Dead || (work is null && LeaveFoot && G.Mode == "eva")) return;
        _own = work is not null;
        var show = work ?? _ask;
        base.Goal(show.Goal);
        base.Objective(show.Text, show.Hint);
    }

    public override void Goal(Goal goal)
    {
        if (_lane is { } lane)
        {
            lane.Goal = goal;
            lane.Fresh = true;
            return;
        }
        _ask = _ask with { Goal = goal };
        if (!_own) base.Goal(goal);
    }

    public override void Objective(Txt text = default, Txt hint = default)
    {
        if (_lane is { } lane)
        {
            lane.Text = text;
            lane.Hint = hint;
            if (!text.IsEmpty) lane.Title = text.Now ?? lane.Title;
            lane.Fresh = true;
            return;
        }
        _ask = _ask with { Text = text, Hint = hint };
        if (!_own) base.Objective(text, hint);
    }

    public override void Marker(string id, Func<DVec3?>? pos, string label = "", string kind = "goal", double minDist = 0, bool? edge = null, bool bare = false)
    {
        if (_lane is not { } lane)
        {
            base.Marker(id, pos, label, kind, minDist, edge, bare);
            return;
        }
        if (pos is null) lane.Marks.Remove(id);
        else lane.Marks[id] = new Mark(pos, label, kind, minDist, edge);
        lane.Fresh = true;
    }

    // ---------- Side by side ----------

    /// <summary>
    /// Tasks side by side, each with its own objective, goal and marker; ends when all are done. Shown is the nearest open
    /// one; whoever carries something sees theirs first, and by rank all spread out.
    /// </summary>
    public async GameTask Par(params (string Id, Func<CrewCtx, GameTask> Run)[] tasks)
    {
        var lanes = new Lane[tasks.Length];
        for (var i = 0; i < tasks.Length; i++)
        {
            var ctx = new CrewCtx(S, Token);
            lanes[i] = ctx._lane = new Lane(tasks[i].Id, ctx);
            AtEnd(ctx.Dispose);
        }
        var board = new Board(this, lanes);
        try
        {
            var all = new GameTask[tasks.Length + 1];
            for (var i = 0; i < tasks.Length; i++) all[i] = Run(lanes[i], tasks[i].Run);
            all[^1] = Until(() =>
            {
                board.Show();
                foreach (var lane in lanes) if (!lane.Done) return false;
                return true;
            });
            await GameTask.All(all);
        }
        finally
        {
            foreach (var lane in lanes) lane.Ctx.Dispose();
            if (!Dead)
            {
                board.Clear();
                Objective();
                Goal(new Goal { Kind = "wait" });
                Crew.Ui.Tasks([]);
            }
        }

        static async GameTask Run(Lane lane, Func<CrewCtx, GameTask> task)
        {
            try
            {
                await task(lane.Ctx);
            }
            finally
            {
                lane.Done = true;
                lane.Marks.Clear();
                lane.Ctx.Dispose();
                lane.Fresh = true;
                lane.Goal = new Goal { Kind = "wait" };
            }
        }
    }

    /// <summary>Chooses which lane is shown, and draws the markers of all.</summary>
    private sealed class Board(CrewCtx c, Lane[] lanes)
    {
        private HashSet<string> _drawn = [];
        private Lane? _front;
        private double _t = 1;
        private string _list = "";

        public void Clear()
        {
            foreach (var marker in _drawn) c.Marker(marker, null);
            _drawn.Clear();
        }

        public void Show()
        {
            if ((_t += c.S.Dt) > 0.3 || _front is null || _front.Done)
            {
                _t = 0;
                Choose();
            }
            var fresh = false;
            foreach (var lane in lanes) fresh |= lane.Fresh;
            if (!fresh) return;
            Draw();
            List();
        }

        private void Choose()
        {
            var open = 0;
            foreach (var lane in lanes) if (!lane.Done) open++;
            Lane? best = null;
            var least = double.PositiveInfinity;
            var i = 0;
            foreach (var lane in lanes)
            {
                if (lane.Done) continue;
                var score = Score(lane, i++, open);
                if (score >= least) continue;
                least = score;
                best = lane;
            }
            if (best == _front) return;
            if (_front is not null) _front.Front = false;
            _front = best;
            foreach (var lane in lanes) lane.Fresh = true;
            if (_front is not null) _front.Front = true;
        }

        private double Score(Lane lane, int i, int open)
        {
            var from = c.Eva is { Active: true } eva ? eva.Pos : c.G.Ship.Pos;
            return (lane.Goal.Kind == "wait" ? 5000 : 0) - lane.Ctx.Urge() * 1000
                + (lane.Goal.Pos?.Invoke() is { } to ? to.DistanceTo(from) : 30)
                + (i == c.Rank % open ? 0 : 25) - (lane == _front ? 8 : 0);
        }

        private void Draw()
        {
            if (_front is { Fresh: true } front)
            {
                c.Goal(front.Goal);
                c.Objective(front.Text, front.Hint);
            }
            var now = new HashSet<string>();
            foreach (var lane in lanes)
            {
                lane.Fresh = false;
                foreach (var (name, m) in lane.Marks)
                {
                    var id = $"{lane.Id}_{name}";
                    now.Add(id);
                    c.Marker(id, m.Pos, m.Label, lane == _front || m.Kind == "life" ? m.Kind : "poi", m.MinDist, lane == _front ? m.Edge : false);
                }
            }
            foreach (var marker in _drawn) if (!now.Contains(marker)) c.Marker(marker, null);
            _drawn = now;
        }

        private void List()
        {
            var tasks = new List<CrewTask>(3);
            var key = new StringBuilder();
            foreach (var lane in lanes)
            {
                if (lane.Title.Length == 0 || tasks.Count == 3) continue;
                tasks.Add(new CrewTask(lane.Id, lane.Title, lane.Done, lane.Goal));
                key.Append(lane.Id).Append(lane.Title).Append(lane.Done).Append(lane.Goal.Kind).Append('|');
            }
            var list = key.ToString();
            if (list == _list) return;
            _list = list;
            c.Crew.Ui.Tasks(tasks);
        }
    }

    /// <summary>Second line below the objective, only for this player.</summary>
    public void Role(string? text, string? hint = null)
    {
        _roled = !string.IsNullOrEmpty(text);
        Crew.Ui.Role(text, hint);
    }
}
