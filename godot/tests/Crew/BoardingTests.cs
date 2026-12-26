using System.Diagnostics;
using System.Net;
using Echolot.Core;
using Echolot.Core.Crew;
using Echolot.Core.Crew.Net;
using Echolot.Core.Game;

namespace Echolot.Tests.Crew;

/// <summary>One player in the main menu of their own game, with a real connection and real clocks.</summary>
internal sealed class Desk
{
    private readonly StoryBench _bench;
    private readonly Lang _lang;
    private double _shift, _loose = 1;

    public Desk(MemoryStorage storage, CrewMemory memory, Func<NetWay, INet>? open = null, Lang lang = Lang.En, string name = "")
    {
        (Storage, Memory, _lang) = (storage, memory, lang);
        StoryBench bench = null!;
        Boarding boarding = null!;
        var queue = TaskQueue.Current;
        var here = Loc.Here;
        Loc.Here = lang;
        bench = new StoryBench(storage, sound: null, seed: (uint)storage.GetHashCode(), record: false);
        // As the main menu leaves it (MenuFlow.ToMenu).
        bench.G.SetMode("menu");
        bench.G.Get<Flight>("flight")!.Cam = "chase";
        boarding = new Boarding(bench.G, memory, open);
        if (name.Length > 0) boarding.Name.Put(name);
        boarding.Aboard += _ => Lobby = new LobbyModel(bench.G, boarding, memory);
        (Loc.Here, TaskQueue.Current) = (here, queue);
        (_bench, Boarding) = (bench, boarding);
    }

    public MemoryStorage Storage { get; }
    public CrewMemory Memory { get; }
    public Boarding Boarding { get; }
    public LobbyModel? Lobby { get; private set; }
    public GameCore G => _bench.G;
    public CrewSystem Crew => Boarding.Crew!;
    public bool Left { get; private set; }

    public void Do(Action action)
    {
        var (lang, queue, shift, loose) = (Loc.Here, TaskQueue.Current, Rhythm.Shift, Rhythm.Loose);
        (Loc.Here, TaskQueue.Current, Rhythm.Shift, Rhythm.Loose) = (_lang, G.Tasks, _shift, _loose);
        try
        {
            action();
            G.Tasks.Run();
        }
        finally
        {
            (_shift, _loose) = (Rhythm.Shift, Rhythm.Loose);
            (Loc.Here, TaskQueue.Current, Rhythm.Shift, Rhythm.Loose) = (lang, queue, shift, loose);
        }
    }

    public void Step(double dt) => Do(() =>
    {
        if (Left) return;
        G.Tasks.Run();
        if (Lobby is null) Boarding.Tick();
        _bench.Step(dt);
        Lobby?.Refresh();
        if (Boarding.Crew is { Left: null } c) c.Left = () => Left = true;
    });
}

/// <summary>The way from "Fly together" to the launch, and every refusal, over a real relay on this computer.</summary>
public sealed class BoardingTests : RelayBench
{
    private readonly List<Desk> _desks = [];

    private void Until(Func<bool> done, string what, double seconds = 6)
    {
        var clock = Stopwatch.StartNew();
        var last = 0.0;
        while (!done())
        {
            var now = clock.Elapsed.TotalSeconds;
            Assert.True(now < seconds, $"Took too long: {what} ({string.Join("; ", _desks.Select(d => $"{d.Boarding.Notice.Say}, stopped: {d.Boarding.Stopped}, lobby: {d.Lobby is not null}"))})");
            foreach (var d in _desks) d.Step(Math.Clamp(now - last, 0.001, 0.1));
            last = now;
            Thread.Sleep(10);
        }
    }

    private Desk Sit(string name, string relay, MemoryStorage? storage = null, CrewMemory? memory = null, Func<NetWay, INet>? open = null, Lang lang = Lang.En)
    {
        var d = new Desk(storage ?? new MemoryStorage(), memory ?? new CrewMemory(), open, lang, name);
        d.G.Settings.Relay = relay;
        _desks.Add(d);
        return d;
    }

    private static string AddressOf(Relay relay) => $"ws://{relay.Endpoints[0]}{Relay.Path}";

    private Desk Opened(string relay, string name = "Ada")
    {
        var d = Sit(name, relay);
        d.Do(d.Boarding.Open);
        Until(() => d.Lobby is not null, "opening");
        return d;
    }

    private Desk Joining(string relay, string code, string name, MemoryStorage? storage = null)
    {
        var d = Sit(name, relay, storage);
        d.Do(() =>
        {
            d.Boarding.Code.Put(code);
            d.Boarding.Join();
        });
        return d;
    }

    private Desk Joined(string relay, string code, string name, MemoryStorage? storage = null)
    {
        var d = Joining(relay, code, name, storage);
        Until(() => d.Lobby is { Over: null }, name + " joins");
        return d;
    }

    private void StopsWith(Desk d, Stop why, double seconds = 10) => Until(() => d.Boarding.Stopped == why, $"{why}, not {d.Boarding.Stopped}", seconds);

    [Fact]
    public void From_FlyTogether_to_the_launch()
    {
        using var relay = Relay.Start(new RelayOptions { Listen = [new(IPAddress.Loopback, 0)] });
        var a = Opened(AddressOf(relay));
        Assert.True(a.Lobby!.Lead);
        Assert.True(a.Lobby.Cards[0].Mine);
        Assert.Equal("Fly alone", a.Lobby.Go.Label);
        Assert.True(a.Lobby.CopyBright);

        var b = Joined(AddressOf(relay), a.Lobby.Code, "Bo");
        Until(() => a.Lobby.Seats.Count(s => s.On) == 2 && b.Lobby!.Seats.Count(s => s.On) == 2, "both see each other");
        Assert.Equal("Bo", a.Lobby.Seats[1].Name);
        Assert.True(a.Lobby.Seats[1].CanRemove);
        Assert.False(b.Lobby!.Seats[0].CanRemove);
        Assert.Equal(LobbyStep.FreeCard, b.Lobby.Guide(true, false));
        Assert.True(a.Lobby.Go.Disabled);
        Assert.Equal("Not ready yet: Bo", a.Lobby.Notice.Say);

        Until(() => b.Lobby.Cards[0].Disabled, "Mika is taken");
        b.Do(() => b.Lobby.Pick(Who.Mika));
        Assert.Equal(LobbyStep.Stay, b.Lobby.Guide(false, true));
        b.Do(() => b.Lobby.Pick(Who.Kim));
        Until(() => b.Lobby.Cards[(int)Who.Kim].Mine && a.Lobby.Cards[(int)Who.Kim].State == "Bo", "the card is confirmed");
        Assert.Equal(LobbyStep.Ready, b.Lobby.Guide(false, true));
        b.Do(b.Lobby.ToggleReady);
        Until(() => a.Lobby.Go is { Disabled: false, Bright: true }, "the host may cast off");
        Assert.Equal("Cast off", a.Lobby.Go.Label);
        Until(() => b.Lobby.Notice.Say == "Everyone is ready. Ada is about to cast off.", "the guest knows");
        a.Do(a.Lobby.CastOff);
        Until(() => a.Lobby.Begun && b.Lobby.Begun, "both are on the way", 10);
        Assert.Equal("m0", a.G.Get<Core.Story.StorySystem>("story")!.Step);
        Assert.True(a.Memory.Berth is { Host: true, Started: true, Slot: 0 });
        Until(() => b.Memory.Berth is { Host: false, Started: true, Slot: 1 }, "the berth of the guest");
        Assert.Equal("cockpit", a.G.Get<Flight>("flight")!.Cam);
    }

    [Fact]
    public void Empty_fields_ask_for_what_is_missing()
    {
        var d = Sit("", "");
        // The keys go to the field that is missing.
        var asked = new List<Core.Ui.TextInput>();
        d.Boarding.Wants += asked.Add;
        d.Do(d.Boarding.Open);
        Assert.Equal("What is your name? A first name will do.", d.Boarding.Notice.Say);
        d.Do(() => d.Boarding.Name.Put("Cy"));
        d.Do(d.Boarding.Join);
        Assert.StartsWith("A code has five characters", d.Boarding.Notice.Say);
        Assert.Equal([d.Boarding.Name, d.Boarding.Code], asked);
        d.Do(() =>
        {
            d.Boarding.GoHome(true);
            d.Boarding.Code.Put("ab3cd");
        });
        Assert.Equal("AB3CD", d.Boarding.Code.Text);
        Assert.False(d.Boarding.CanJoin);
        d.Do(d.Boarding.Join);
        Assert.StartsWith("At home you also need the address", d.Boarding.Notice.Say);
        d.Do(() => d.Boarding.Address.Insert("http://192.168.7.9:4281/#crew=XY2ZK"));
        Assert.Equal(("192.168.7.9:4281", "XY2ZK"), (d.Boarding.Address.Text, d.Boarding.Code.Text));
        Assert.True(d.Boarding.CanJoin);
    }

    [Fact]
    public void Without_a_relay_it_says_so_and_offers_home()
    {
        var d = Sit("Ada", "");
        d.Do(d.Boarding.Open);
        Until(() => d.Boarding.Stopped is not null, "answer", 1);
        Assert.Equal(Stop.NotSetUp, d.Boarding.Stopped);
        Assert.True(d.Boarding.OffersHome);
        Assert.False(d.Boarding.Busy);
        d.Do(() => d.Boarding.GoHome(true));
        Assert.Null(d.Boarding.Stopped);
        Assert.Equal("home", d.Storage.Get(Boarding.WayKey));
    }

    [Fact]
    public void Relay_gone_says_so_within_10_s_and_offers_home()
    {
        int port;
        using (var relay = Relay.Start(new RelayOptions { Listen = [new(IPAddress.Loopback, 0)] })) port = relay.Endpoints[0].Port;
        var d = Joining($"ws://127.0.0.1:{port}{Relay.Path}", "AB3CD", "Bo");
        StopsWith(d, Stop.NoRelay);
        Assert.True(d.Boarding.OffersHome);
    }

    [Fact]
    public void Wrong_code_waits_and_goes_on_when_the_ship_comes()
    {
        using var relay = Relay.Start(new RelayOptions { Listen = [new(IPAddress.Loopback, 0)] });
        var b = Joining(AddressOf(relay), "AB3CD", "Bo");
        StopsWith(b, Stop.Nobody);
        Assert.True(b.Boarding.CanJoin);
        // Whoever then opens a ship keeps this code, because the others were told it.
        b.Do(b.Boarding.Open);
        Until(() => b.Lobby is not null, "opening");
        Assert.Equal("AB3CD", b.Lobby!.Code);
    }

    [Fact]
    public void Full_locked_and_removed_are_said_before_boarding()
    {
        using var relay = Relay.Start(new RelayOptions { Listen = [new(IPAddress.Loopback, 0)] });
        var at = AddressOf(relay);
        var a = Opened(at);
        var code = a.Lobby!.Code;
        var keys = new MemoryStorage();
        var b = Joined(at, code, "Bo", keys);
        Joined(at, code, "Cy");
        Joined(at, code, "Di");
        Until(() => a.Lobby.Seats.All(s => s.On), "four aboard");
        var e = Joining(at, code, "Ed");
        StopsWith(e, Stop.Full);
        a.Do(() => a.Lobby.Kick(b.Crew.Me));
        Until(() => b.Lobby!.Stopped == Stop.Removed, "removed");
        Assert.Equal("You are no longer on board.", b.Lobby!.Over!.Value.Say);
        // The free seat goes to whoever has been waiting, without another press of a button.
        Until(() => e.Lobby is { Over: null }, "the waiting one gets the seat", 12);
        b.Do(b.Lobby.Quit);
        Until(() => b.Left, "leaves");
        var again = Joining(at, code, "Bo", keys);
        StopsWith(again, Stop.Removed);
        a.Do(() => a.Lobby.Lock(true));
        var f = Joining(at, code, "Fe");
        StopsWith(f, Stop.Locked);
    }

    [Theory]
    [InlineData("a1b2c3", Stop.Outdated)]
    [InlineData("older", Stop.ShipOutdated)]
    public void Another_version_says_who_has_to_update(string hash, Stop why)
    {
        using var relay = Relay.Start(new RelayOptions { Listen = [new(IPAddress.Loopback, 0)] });
        if (hash == "older") Assert.True(Check.Older(new VersionInfo(CrewTables.Proto - 1, "fda046", false)));
        var proto = hash == "older" ? CrewTables.Proto - 1 : CrewTables.Proto;
        var stranger = new RelayLink(new Uri(AddressOf(relay)), Nets.RoomOf("AB3CD"));
        var ready = stranger.Ready;
        var b = Joining(AddressOf(relay), "AB3CD", "Bo");
        Until(() =>
        {
            TaskQueue.Current.Run();
            return ready.IsDone;
        }, "stranger");
        stranger.Set(new() { ["h"] = new System.Text.Json.Nodes.JsonArray(proto, hash == "older" ? "fda046" : hash) });
        StopsWith(b, why);
        Assert.False(b.Boarding.OffersHome);
    }

    [Fact]
    public void Editions_end_with_the_content_of_this_game() => Assert.Equal(Check.ContentHash, Check.Editions[^1]);

    [Fact]
    public void At_home_the_game_listens_only_while_the_ship_is_open()
    {
        var memory = new CrewMemory();
        var a = Sit("Ada", "", memory: memory);
        a.Do(() => a.Boarding.GoHome(true));
        Assert.Null(memory.Net);
        a.Do(a.Boarding.Open);
        Until(() => a.Lobby is not null, "opening");
        var net = Assert.IsType<HomeNet>(memory.Net);
        Assert.True(net.Listening);
        Assert.True(a.Boarding.Carries);
        a.Do(a.Lobby!.Quit);
        Until(() => a.Left, "leaves");
        memory.Close();
        Assert.False(net.Listening);
        Assert.Null(memory.Net);
    }

    [Fact]
    public void Alone_it_is_the_normal_journey()
    {
        using var relay = Relay.Start(new RelayOptions { Listen = [new(IPAddress.Loopback, 0)] });
        var a = Opened(AddressOf(relay));
        a.Do(a.Lobby!.CastOff);
        Until(() => a.Left, "leaves");
        Assert.Equal(Solo.New, a.Memory.Alone);
        Assert.Null(a.Memory.Berth);
    }

    [Fact]
    public void A_new_start_brings_the_player_back_to_the_seat()
    {
        using var relay = Relay.Start(new RelayOptions { Listen = [new(IPAddress.Loopback, 0)] });
        var a = Opened(AddressOf(relay));
        var b = Joined(AddressOf(relay), a.Lobby!.Code, "Bo");
        var c = Joined(AddressOf(relay), a.Lobby.Code, "Cy");
        Until(() => a.Lobby.Seats.Count(s => s.On) == 3, "three aboard");
        var seat = b.Crew.Me;
        b.Do(() => b.Crew.Leave());
        Until(() => b.Left, "leaves");
        _desks.Remove(b);
        var again = Sit("Bo", AddressOf(relay), b.Storage, b.Memory);
        again.Do(again.Boarding.Begin);
        Until(() => again.Lobby is { Over: null }, "back aboard");
        Assert.Equal(seat, again.Crew.Me);
        Assert.NotNull(c.Lobby);
    }

    [Fact]
    public void If_all_start_anew_the_host_opens_the_ship_again()
    {
        using var relay = Relay.Start(new RelayOptions { Listen = [new(IPAddress.Loopback, 0)] });
        var a = Opened(AddressOf(relay));
        var code = a.Lobby!.Code;
        a.Do(() => a.Crew.Leave());
        Until(() => a.Left, "leaves");
        _desks.Remove(a);
        var again = Sit("Ada", AddressOf(relay), a.Storage, a.Memory);
        again.Do(again.Boarding.Begin);
        Until(() => again.Boarding.Notice.Say == "Your ship is not there right now.", "says so");
        Until(() => again.Lobby is not null, "opens it again");
        Assert.Equal(code, again.Lobby!.Code);
        Assert.True(again.Lobby.Lead);
    }
}
