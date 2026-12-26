using Echolot.Core.Crew;
using Echolot.Core.Game;
using Echolot.Core.Story;
using Echolot.Core.World;

namespace Echolot.Core.Ui;

/// <summary>What the map asks of the story, the posts and the drive. Missing parts allow everything.</summary>
public sealed class MapSources
{
    public Func<TravelTarget?> Nav { get; init; } = () => null;
    public Func<string, string?, Permission> CanTravel { get; init; } = (_, _) => new Permission(true);
    public Func<Permission> CanLaunch { get; init; } = () => new Permission(true);
    /// <summary>The story is over, everything is open.</summary>
    public bool Done { get; init; }
    public int Posts { get; init; }
    public int AllPosts { get; init; }
    public Func<string, bool> HasPost { get; init; } = _ => false;

    public static MapSources Of(GameCore g)
    {
        var story = g.Get<StorySystem>("story");
        var posts = g.Get<IPosts>("posts");
        return new MapSources
        {
            Nav = () => story?.Nav,
            CanTravel = (body, place) => story?.CanTravel(body, place) ?? new Permission(true),
            CanLaunch = () => story?.CanLaunch() ?? new Permission(true),
            Done = story?.Done == true,
            Posts = posts?.Count ?? 0,
            AllPosts = posts?.Total ?? 0,
            HasPost = id => posts?.Has(id) == true,
        };
    }
}

/// <summary>Where somebody in the crew would like to go. Place: null = orbit.</summary>
internal readonly record struct CrewWish(Member Who, string Body, string? Place)
{
    public static IEnumerable<CrewWish> Of(ICrew crew)
    {
        var wishes = crew.Signals(Signal.Course);
        foreach (var member in crew.Members)
        {
            if (!wishes.TryGetValue(member.Slot, out var v) || v is not [var body, ..] || body < 0 || body >= Bodies.All.Count) continue;
            var at = v.Length > 1 ? (int)v[1] - 1 : -1;
            yield return new CrewWish(member, Bodies.All[(int)body].Id, at >= 0 && at < Places.All.Count ? Places.All[at].Id : null);
        }
    }
}

/// <summary>A destination on the panel. Id: null = orbit.</summary>
public sealed record MapPlace(string? Id, string Name, string Where);

/// <summary>Somebody would like to go to this body. Color as in the page of the browser, "#rrggbb".</summary>
public readonly record struct MapWish(string Color, string Text);

/// <summary>Port of the panel beside the map, pick() in src/ui/map.ts: everything about one body and the destinations there.</summary>
public sealed class MapInfo
{
    private const double LightSpeed = 299792458;

    private readonly GameCore g;
    private readonly MapSources _sources;
    private readonly Dictionary<string, double> _days = [];
    private readonly bool _here;

    public BodyDef Body { get; }
    public string Name => Body.Name;
    public string Kind { get; }
    public string About { get; }
    public string Landing { get; }
    /// <summary>About the listening post, or null.</summary>
    public string? Post { get; }
    /// <summary>Who in the crew would like to go here.</summary>
    public IReadOnlyList<MapWish> Wishes { get; }
    /// <summary>Orbit first.</summary>
    public IReadOnlyList<MapPlace> Destinations { get; }
    public IReadOnlyList<(string Label, string Value)> Readings { get; }
    /// <summary>The chosen destination, null = orbit.</summary>
    public string? Place { get; private set; }
    /// <summary>Course can be set.</summary>
    public bool Open { get; private set; }
    /// <summary>Below the button: why not, or how long it takes.</summary>
    public string Advice { get; private set; } = "";
    /// <summary>Text of the button. Whoever does not fly can only suggest.</summary>
    public string Go => g.Crew is { Pilot: false } ? Loc.L("Vorschlagen", "Suggest") : Loc.L("Kurs setzen", "Set course");

    public MapInfo(GameCore game, MapSources sources, string id, string? place)
    {
        g = game;
        _sources = sources;
        Body = Bodies.Get(id);
        _here = g.World.Ref.Id == id;
        Kind = Facts.KindOf(Body);
        About = Facts.About(id);
        Landing = Facts.LandText(Body);
        Post = sources.HasPost(id)
            ? (sources.Done
                ? Loc.L($"Hier steht ein Horchposten ({sources.Posts} von {sources.AllPosts}).", $"There is a listening post here ({sources.Posts} of {sources.AllPosts}).")
                : Loc.L("Hier steht ein Horchposten.", "There is a listening post here."))
              + By(id)
            : sources.Done && Body.Landable ? Loc.L("Hier fehlt noch ein Horchposten.", "No listening post here yet.") : null;
        Wishes = g.Crew is { } crew ? [.. CrewWish.Of(crew).Where(w => w.Body == id).Select(w => new MapWish(w.Who.Color, Say(w)))] : [];
        var destinations = new List<MapPlace> { new(null, Loc.L("Umlaufbahn", "Orbit"), "") };
        foreach (var p in Places.All) if (p.Body == id && !p.Hidden) destinations.Add(new MapPlace(p.Id, p.Name, Fmt.LatLon(p.Lat, p.Lon)));
        Destinations = destinations;
        Readings = Read();
        Choose(place);
    }

    /// <summary>Who has set up the post.</summary>
    private string By(string id) => g.Crew?.Ui.WhoDid("post_" + id) is { Length: > 0 } who ? Loc.L($" Aufgestellt von {who}.", $" Set up by {who}.") : "";

    private static string Say(in CrewWish wish)
    {
        var place = wish.Place is { } at ? ": " + (string)Places.Get(at).Name : "";
        return (wish.Who.Me ? Loc.L("Dein Vorschlag", "Your suggestion") : Loc.L($"{wish.Who.Name} möchte hierhin", $"{wish.Who.Name} would like to go here")) + place;
    }

    private List<(string, string)> Read()
    {
        var b = Body;
        var gas = b.Kind == "gas";
        var w = g.World;
        var rows = new List<(string, string)>
        {
            ("Radius", Fmt.Number(b.R / 1e3, b.R < 1e5 ? 1 : 0) + " km"),
            (gas ? Loc.L("Schwerkraft bei 1 bar", "Gravity at 1 bar") : Loc.L("Schwerkraft", "Gravity"), b.G / 9.81 < 0.01 ? Loc.L("unter 0,01 g", "under 0.01 g") : Fmt.Number(b.G / 9.81, 2) + " g"),
            (b.Id == "sun" ? Loc.L("Temperatur", "Temperature") : gas ? Loc.L("Temperatur bei 1 bar", "Temperature at 1 bar") : Loc.L("Mittlere Temperatur", "Mean temperature"), Fmt.TempText(b.TempK)),
            (b.Kind == "rocky" || b.Id is "earth" or "venus" ? Loc.L("Luftdruck am Boden", "Surface pressure") : Loc.L("Luftdruck", "Air pressure"), PressureOf(b)),
        };
        var day = Facts.DayLength(b);
        if (day != 0) rows.Add((b.Locked ? Loc.L("Tag und Umlauf", "Day and orbit") : "Rotation", Fmt.Rotation(day)));
        if (b.Id != "sun") rows.Add((Loc.L("Von der Sonne", "From the Sun"), Fmt.DistText(w.InertialPos(b.Id).Length)));
        if (_here)
        {
            rows.Add((Loc.L("Deine Höhe", "Your altitude"), Fmt.DistText(g.Ship.Pos.Length - b.R)));
            return rows;
        }
        var distance = w.BodyPos(b.Id).DistanceTo(g.Ship.Pos) - b.R;
        rows.Add((Loc.L("Entfernung", "Distance"), Fmt.DistText(distance)));
        rows.Add((Loc.L("Licht braucht", "Light takes"), Fmt.Span(distance / LightSpeed)));
        return rows;
    }

    private static string PressureOf(BodyDef b)
    {
        if (b.Kind is "gas" or "star") return Loc.L("kein Boden", "no ground");
        return b.Atmo is { } air ? Fmt.PressureText(air.P0) : Loc.L("Vakuum", "Vacuum");
    }

    /// <summary>Chooses a destination and says what stands against it.</summary>
    public void Choose(string? place)
    {
        Place = place;
        var travel = _sources.CanTravel(Body.Id, place);
        var against = travel.Ok ? "" : travel.Reason ?? Loc.L("Nicht erreichbar", "Out of reach");
        if (_here && place is null) against = Loc.L("Hier bist du gerade.", "You are here.");
        else if (against.Length == 0 && g.Mode == "cruise") against = Loc.L("Unterwegs lässt sich der Kurs nicht ändern.", "You can't change course on the way.");
        Open = against.Length == 0;
        if (!Open)
        {
            Advice = against;
            return;
        }
        Advice = _here
            ? Loc.L("Kurze Umsetzung in der Umlaufbahn.", "A short hop within orbit.")
            : Loc.L($"Flugzeit {Days(place)}, für dich etwa eine halbe Minute.", $"Flight time {Days(place)}, about half a minute for you.");
        if (_sources.CanLaunch().Ok || (g.Mode != "eva" && !g.Ship.Landed)) return;
        Advice += " " + (g.Mode == "eva" ? Loc.L("Vorher zurück an Bord.", "Return to the ship first.") : Loc.L("Vorher abheben.", "Lift off first."));
    }

    private string Days(string? place)
    {
        if (g.Get<Cruise>("cruise") is not { } cruise) return Loc.L("unbekannt", "unknown");
        if (!_days.TryGetValue(place ?? "", out var days)) _days[place ?? ""] = days = cruise.DaysTo(Body.Id, place);
        return Fmt.Days(days);
    }
}
