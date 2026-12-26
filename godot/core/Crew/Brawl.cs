using Echolot.Core.Game;
using Echolot.Core.Maths;

namespace Echolot.Core.Crew;

/// <summary>Numbers of the fight with several players (BRAWL in src/crew/brawl.ts), in s and m.</summary>
public static class BrawlRules
{
    /// <summary>So far away whoever computes the machine may be; if they have it already, a little further.</summary>
    public const double Near = MachineRules.Far, Keep = MachineRules.Far + 30;
    /// <summary>So long nobody computes before the next one takes over.</summary>
    public const double Vacant = 0.35;
    /// <summary>Hits still count for so long after the horn has closed: the line needs that much.</summary>
    public const double Late = 0.3;
    /// <summary>Hearing: noise fades so fast (1/s), value of silence, added to the distance.</summary>
    public const double Calm = 0.4, Still = 0.05, Ear = 6;
    /// <summary>Somebody else has to be so much louder; further away it hears nobody.</summary>
    public const double Louder = 1.3, Range = 60;
    /// <summary>So far two people stay apart.</summary>
    public const double Arm = 0.75;
    /// <summary>Holding it from behind: reach, duration, and so much longer it listens.</summary>
    public const double Grip = 2, Hold = 1.2, Plus = 1.6;
    /// <summary>So far the roles are handed out.</summary>
    public const double Team = 40;
}

/// <summary>
/// Port of src/crew/brawl.ts: prospectors against several players (CREW.md 4, 6.1). One computes the machine (the owner), the
/// others run along by the common clock: driving, anchoring and hammering always take the same time, so blow and ring come at
/// the same moment everywhere, however slow the line is. Whether the ring reaches somebody is decided by their own computer.
/// Everybody fills up the beam for themselves, the owner adds it up.
/// </summary>
/// <remarks>This file: who computes. Brawl.Rounds.cs: owner and followers per frame. Brawl.Roles.cs: roles, texts, sending.</remarks>
public sealed partial class Brawl(GameCore g) : IBrawl
{
    private readonly GameCore g = g;
    /// <summary>In the order in which they were met.</summary>
    private readonly List<Fight> _fights = [];

    /// <summary>What this computer knows about a machine.</summary>
    private sealed class Fight(string id)
    {
        public string Id => id;
        /// <summary>Keys of waking it and of holding it.</summary>
        public readonly string Wake = "wach_" + id, Halt = "halt_" + id;
        /// <summary>Number of the beam in the packets.</summary>
        public readonly int Code = id == "zwei" ? 17 : 16;
        /// <summary>Slot of whoever computes it.</summary>
        public int? Owner;
        public bool Mine;
        /// <summary>Seconds without an owner.</summary>
        public double None;
        /// <summary>Newest packet of the owner, and its time.</summary>
        public MachinePacket? Packet;
        public double At = -1;
        public readonly Track<MachinePacket> Track = new();
        public int? Target;
        public readonly double[] Ear = new double[CrewTables.Max];
        public readonly double[] O2 = [1, 1, 1, 1];
        /// <summary>Phase in which it listened around last.</summary>
        public MachinePhase? Heard;
        /// <summary>Own share of the beam; for so many frames it still counts as being on it.</summary>
        public double Fill;
        public int Lit;
        /// <summary>Rest of the time after closing in which hits count.</summary>
        public double Late;
        /// <summary>The last ring had somebody within its reach.</summary>
        public bool Reach;
        public bool Ringing;
        /// <summary>These shares have counted for the last hit already, their sender just does not know it yet.</summary>
        public readonly double[] Spent = new double[CrewTables.Max];
        /// <summary>Held in this round already.</summary>
        public bool Held;
        /// <summary>Role by slot, handed out once a round.</summary>
        public readonly Part?[] Parts = new Part?[CrewTables.Max];
        public int Round;
        /// <summary>Round and target they belong to.</summary>
        public (int Round, int? Target)? Dealt;
        /// <summary>Label at the horn, built once for each name.</summary>
        public string Named = "", Text = "";
        public Lang NamedIn;
    }

    public string Name => "brawl";

    private ICrew Crew => g.Crew!;
    private Machines? Machines => g.Get<Machines>("machines");
    private Eva? Eva => g.Get<Eva>("eva");

    private Fight? Find(string id)
    {
        foreach (var f in _fights) if (f.Id == id) return f;
        return null;
    }

    private Fight Of(string id)
    {
        if (Find(id) is { } known) return known;
        var f = new Fight(id);
        _fights.Add(f);
        AddGrip(f);
        return f;
    }

    public int? Target(string id) => Find(id) is { } f && Machines?.Get(id) is { Awake: true, Off: false } ? f.Target : null;
    public bool Owns(string id) => Find(id) is { Owner: not null } f ? f.Mine : Crew.Host;
    public double Fill(string id) => Machines?.Get(id)?.Fill ?? 0;
    public Part? Part(string id) => Find(id)?.Parts[Crew.Me];
    public bool Live(Prospector x) => Find(x.Id) is { } f && (f.Mine || f.Packet is not null);

    // ---------- Who computes ----------

    /// <summary>Outside, to be heard and so close.</summary>
    private static bool Out(Member m, Prospector x, double r) =>
        m is { Lost: false, Loading: false, Gap: < 3, Body: { Dive: false } body } && body.Pos.DistanceTo(x.Pos) < r;

    /// <summary>The host if they are outside nearby, otherwise the nearest one.</summary>
    private int? Heir(Prospector x)
    {
        int? nearest = null;
        var least = double.PositiveInfinity;
        var members = Crew.Members;
        for (var i = 0; i < members.Count; i++)
        {
            var m = members[i];
            if (!Out(m, x, BrawlRules.Near)) continue;
            if (m.Slot == Crew.Boss) return m.Slot;
            var d = m.Body!.Pos.DistanceTo(x.Pos);
            if (d >= least) continue;
            least = d;
            nearest = m.Slot;
        }
        return nearest;
    }

    /// <summary>No ship lifts off in a moment.</summary>
    private bool Calm => Crew.At.Launch is not { } at || at - Crew.Now() > 5;

    public double Close(Prospector x)
    {
        var least = double.PositiveInfinity;
        if (!Of(x.Id).Mine || !Calm) return least;
        var members = Crew.Members;
        for (var i = 0; i < members.Count; i++)
            if (Out(members[i], x, BrawlRules.Near)) least = Math.Min(least, members[i].Body!.Pos.DistanceTo(x.Pos));
        return least;
    }

    public bool Start(Prospector x)
    {
        var f = Of(x.Id);
        if (f.Mine)
        {
            x.Many = Math.Max(x.Hits + 1, NeededFor(x));
            x.Told = null;
            x.Plus = 0;
            f.Heard = null;
            return true;
        }
        if (!Claimed(f.Wake)) Crew.Claim(f.Wake);
        return false;
    }

    /// <summary>Claimed by me.</summary>
    private bool Claimed(string key)
    {
        var claims = Crew.Claims(key);
        for (var i = 0; i < claims.Count; i++) if (claims[i] == Crew.Me) return true;
        return false;
    }

    /// <summary>Hits needed by so many players.</summary>
    private int NeededFor(Prospector x)
    {
        var scale = Crew.Scale;
        return x.Id switch
        {
            "moon" => scale.Moon,
            "mars" => scale.Mars,
            "zwei" => 2,
            _ => scale.Free,
        };
    }

    private static bool Shared(string id)
    {
        for (var i = 0; i < CrewTables.Machines.Count; i++) if (CrewTables.Machines[i] == id) return true;
        return false;
    }

    /// <summary>When two compute at once: the lower one goes on.</summary>
    private int Rank(int slot) => slot == Crew.Boss ? -1 : slot;

    public void Sync(Prospector x, double dt, bool here)
    {
        if (!Shared(x.Id)) return;
        var f = Of(x.Id);
        var rivals = Crew.Rivals(x.Id);
        Rival? rival = rivals.Count > 0 ? rivals[0] : null;
        if (f.Mine)
        {
            // Two compute: the higher rank goes on, the hits of both count.
            if (rival is { } other) Learn(x, f, other.M);
            if ((rival is { } q && Rank(q.Slot) < Rank(Crew.Me)) || !here || !Out(Crew.My, x, BrawlRules.Keep))
            {
                f.Mine = false;
                f.Owner = null;
                f.None = 0;
            }
        }
        if (!f.Mine)
        {
            if (rival is { } owner) Hear(x, f, owner, here);
            else Alone(x, f, dt, here);
        }

        if ((x.Awake || x.Off) && Claimed(f.Wake)) Crew.Unclaim(f.Wake);
        if ((x.Plus > 0 || !x.Awake || x.Phase == MachinePhase.Drive) && Claimed(f.Halt)) Crew.Unclaim(f.Halt);
        if (f.Mine && here && x is { Placed: true, Awake: false, Off: false } && Crew.Claims(f.Wake).Count > 0 && Calm) Machines!.Wake(x.Id);
    }

    /// <summary>Somebody else computes it.</summary>
    private void Hear(Prospector x, Fight f, in Rival owner, bool here)
    {
        f.Owner = owner.Slot;
        f.None = 0;
        var m = owner.M;
        if (owner.At != f.At)
        {
            if (owner.At < f.At) f.Track.Clear();
            f.At = owner.At;
            f.Packet = m;
            f.Target = m.Target;
            var quat = MathX.LookQuat(m.Fwd, m.Pos.Normalized());
            f.Track.Push(new Sample<MachinePacket>(owner.At, x.Order.Body, m.Pos, m.Fwd * m.Speed, quat, m), Crew.Now());
        }
        Learn(x, f, m);
        if (here) Settle(x, m);
    }

    /// <summary>Nobody computes it: after a moment the next one takes it over.</summary>
    private void Alone(Prospector x, Fight f, double dt, bool here)
    {
        f.None += dt;
        if (f.None > 1)
        {
            f.Owner = null;
            f.Packet = null;
            f.Track.Clear();
        }
        if (!here || f.None <= BrawlRules.Vacant || Heir(x) != Crew.Me) return;
        f.Mine = true;
        f.Owner = Crew.Me;
        f.Heard = x.Phase;
        f.Late = 0;
        f.Reach = true;
        x.Told = x.Phase == MachinePhase.Listen ? f.Packet?.Listen : null;
        var members = Crew.Members;
        for (var i = 0; i < members.Count; i++) f.O2[members[i].Slot] = members[i].O2;
    }

    /// <summary>Hits, shutting down and the battery only grow: what somebody else knows counts here as well.</summary>
    private void Learn(Prospector x, Fight f, MachinePacket p)
    {
        var news = false;
        if (!f.Mine) x.Many = p.Need;
        while (x.Hits < p.Hits && x.Hits < 20)
        {
            x.Hits++;
            news = true;
            f.Fill = 0;
            if (!x.Off) Machines!.Emit(x, "hit", x.Hits);
        }
        if (p.Off && !x.Off)
        {
            Machines!.Shut(x);
            news = true;
        }
        if (!p.Battery && x.Battery) x.Battery = false;
        if (news) Machines!.Save(x, true);
    }

    /// <summary>If it rests or does not stand here yet: exactly where the owner sees it.</summary>
    private void Settle(Prospector x, MachinePacket p)
    {
        var machines = Machines!;
        if (!p.Awake && x.Awake) machines.Sleep(x.Id);
        if (p.Awake && !x.Awake && !x.Off)
        {
            x.Awake = true;
            x.Enter(MachinePhase.Drive, -MachineRules.Start);
            machines.Emit(x, "wake");
        }
        if (g.Terrain is not { } terrain || (p.Awake && x.Placed)) return;
        var up = p.Pos.Normalized();
        if (x.Placed && x.Pos.Normalized().DistanceTo(up) * g.World.Ref.R < 0.05) return;
        var (east, north) = MathX.EastNorth(up);
        x.Pos = p.Pos;
        machines.Stand(x, terrain.HeightAt(up), Math.Atan2(p.Fwd.Dot(east), p.Fwd.Dot(north)));
        machines.Save(x);
    }

    // ---------- Sending ----------

    public void Update(double dt)
    {
        if (dt <= 0 || Machines is not { } machines) return;
        Apart(dt);
        var crew = Crew;
        var my = crew.My;
        double fill = 0;
        var beam = 0;
        _own.Clear();
        foreach (var f in _fights)
        {
            if (machines.Get(f.Id) is not { } x) continue;
            if (f.Mine && x.Placed && (!x.Off || x.Dead < 5)) _own.Add(x, f);
            if ((f.Fill > 0 || f.Lit > 0) && f.Fill >= fill)
            {
                fill = f.Fill;
                beam = f.Code;
            }
        }
        if (beam > 0)
        {
            my.Beam = beam;
            my.Fill = fill;
        }
        else if (my.Beam > 6)
        {
            my.Beam = 0;
            my.Fill = 0;
        }
        _own.Now = crew.Now();
        if (my.Body is { } body) _own.Sort(body.Pos);
        crew.Put(Feeds.Machines, _own.Count > 0 ? _own : null);
    }

    private readonly OwnMachines _own = new();

    /// <summary>
    /// The machines I compute, at most the two nearest. The packets are only built when somebody reads them: the session does so
    /// some ten times a second, but this is filled in every frame.
    /// </summary>
    private sealed class OwnMachines : IReadOnlyList<MachinePacket>
    {
        private readonly List<(Prospector X, Fight F)> _all = [];

        /// <summary>Clock of the crew when they were last computed.</summary>
        public double Now { get; set; }
        public int Count => Math.Min(2, _all.Count);

        public void Clear() => _all.Clear();
        public void Add(Prospector x, Fight f) => _all.Add((x, f));

        /// <summary>The nearest first, if not all of them can go along.</summary>
        public void Sort(in DVec3 from)
        {
            if (_all.Count < 3) return;
            for (var i = 1; i < _all.Count; i++)
                for (var j = i; j > 0 && _all[j].X.Pos.DistanceTo(from) < _all[j - 1].X.Pos.DistanceTo(from); j--) (_all[j], _all[j - 1]) = (_all[j - 1], _all[j]);
        }

        public MachinePacket this[int index]
        {
            get
            {
                var (x, f) = _all[index];
                return new MachinePacket
                {
                    Id = x.Id, Phase = x.Phase, Awake = x.Awake, Off = x.Off, Open = x.Open, Battery = x.Battery, Held = x.Plus > 0, Hits = x.Hits, Need = x.Need,
                    Target = f.Target, T = Math.Max(0, Now - x.T), Ring = x.Ring >= 0 ? Math.Max(0, Now - x.Ring) : null, Pos = x.Pos, Fwd = x.Fwd,
                    Horn = x.HornYaw, Fill = x.Fill, Speed = x.V, Listen = x.ListenTime,
                };
            }
        }

        public IEnumerator<MachinePacket> GetEnumerator()
        {
            for (var i = 0; i < Count; i++) yield return this[i];
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
