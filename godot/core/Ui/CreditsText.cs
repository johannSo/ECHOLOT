using System.Text.RegularExpressions;
using Echolot.Core.Crew;

namespace Echolot.Core.Ui;

public enum CreditKind { Heading, Item, Paragraph }

/// <summary>A piece of the page "Sources and thanks".</summary>
public sealed record CreditBlock(CreditKind Kind, string Text);

public enum RollKind { Mark, Small, Heading, Line, Quote, Cast }

/// <summary>A line of the rolling credits.</summary>
/// <param name="Name">Only for Cast: who has played the person in Text.</param>
public sealed record RollLine(RollKind Kind, string Text, string? Name = null);

/// <summary>
/// Port of the texts in src/ui/credits.ts: the page "Sources and thanks" and the rolling credits. The licences come from
/// credits/*.md, in English from credits/en/*.md, embedded unchanged.
/// </summary>
public static partial class CreditsText
{
    private sealed record Section(LText Title, IReadOnlyList<LText> Lines);

    private static readonly IReadOnlyList<Section> Data =
    [
        new(new("Karten, Höhen und Bilder", "Maps, elevations and images"),
        [
            new("NASA und das Jet Propulsion Laboratory", "NASA and the Jet Propulsion Laboratory"),
            new("United States Geological Survey, Astrogeology Science Center", "United States Geological Survey, Astrogeology Science Center"),
            new("European Space Agency", "European Space Agency"),
            new("Lunar Reconnaissance Orbiter, Mars Global Surveyor, Mars Reconnaissance Orbiter", "Lunar Reconnaissance Orbiter, Mars Global Surveyor, Mars Reconnaissance Orbiter"),
            new("Cassini-Huygens, Galileo, Juno, Voyager 1 und 2, MESSENGER, Dawn, New Horizons", "Cassini-Huygens, Galileo, Juno, Voyager 1 and 2, MESSENGER, Dawn, New Horizons"),
            new("Deep Space Climate Observatory, Solar Dynamics Observatory", "Deep Space Climate Observatory, Solar Dynamics Observatory"),
            new("Solar System Scope (INOVE), CC BY 4.0", "Solar System Scope (INOVE), CC BY 4.0"),
            new("Sternkatalog Hipparcos der ESA, Sternnamen der IAU (CC BY 4.0)", "ESA Hipparcos star catalogue, IAU star names (CC BY 4.0)"),
        ]),
        new(new("Oberflächen und Gestein", "Surfaces and rock"),
        [
            new("ambientCG von Lennart Demes, CC0", "ambientCG by Lennart Demes, CC0"),
            new("Poly Haven, CC0", "Poly Haven, CC0"),
            new("NASA Astromaterials 3D", "NASA Astromaterials 3D"),
        ]),
        new(new("Klänge und Stimmen", "Sounds and voices"),
        [
            new("VSCO 2 Community Edition und Versilian Community Sample Library, CC0", "VSCO 2 Community Edition and Versilian Community Sample Library, CC0"),
            new("University of Iowa Electronic Music Studios", "University of Iowa Electronic Music Studios"),
            new("USC Red Library, Gold Tape und Sunset Editorial, CC0", "USC Red Library, Gold Tape and Sunset Editorial, CC0"),
            new("Designer’s Choice UCS Collection von Nicholas A. Judy, CC0", "Designer’s Choice UCS Collection by Nicholas A. Judy, CC0"),
            new("Stimmen künstlich erzeugt mit VoxCPM2 von OpenBMB", "Voices artificially generated with VoxCPM2 by OpenBMB"),
        ]),
        new(new("Bahnen und Rotation", "Orbits and rotation"),
        [
            new("JPL Solar System Dynamics", "JPL Solar System Dynamics"),
            new("IAU Working Group on Cartographic Coordinates and Rotational Elements", "IAU Working Group on Cartographic Coordinates and Rotational Elements"),
        ]),
        new(new("Bilder der Systemkarte", "System map images"),
        [
            new("NASA/JPL-Caltech, SSI, JHUAPL, SwRI, USGS, ESA, UCLA, MPS, DLR, IDA", "NASA/JPL-Caltech, SSI, JHUAPL, SwRI, USGS, ESA, UCLA, MPS, DLR, IDA"),
            new("gemeinfrei, bezogen über Wikimedia Commons und NASA Photojournal, Farbsättigung angepasst", "public domain, obtained via Wikimedia Commons and NASA Photojournal, colour saturation adjusted"),
        ]),
        new(new("Werkzeuge", "Tools"),
        [
            new("three.js, three-mesh-bvh, Vite, TypeScript", "three.js, three-mesh-bvh, Vite, TypeScript"),
            new("AgX nach Troy Sobotka und Benjamin Wrensch", "AgX after Troy Sobotka and Benjamin Wrensch"),
        ]),
        new(new("Schriften", "Typefaces"),
        [
            new("Barlow und Barlow Condensed von Jeremy Tribby", "Barlow and Barlow Condensed by Jeremy Tribby"),
            new("B612 Mono von Airbus, Intactile Design und ENAC", "B612 Mono by Airbus, Intactile Design and ENAC"),
            new("SIL Open Font License 1.1", "SIL Open Font License 1.1"),
        ]),
    ];

    private static readonly LText Intro = new(
        "Himmel, Planeten und Landschaften beruhen auf Karten und Messungen echter Raumsonden. Was feiner ist als ihre Auflösung, hat der Rechner ergänzt. Erfunden sind die Geschichte, das Schiff und die Lebewesen.",
        "The sky, the planets and the landscapes are based on maps and measurements from real space probes. Anything finer than their resolution was filled in by computer. The story, the ship and the life forms are invented.");

    // ---------- Sources ----------

    public static string Title => Loc.L("Quellen und Dank", "Sources and thanks");

    /// <summary>The whole page below its title.</summary>
    public static List<CreditBlock> Sources()
    {
        var blocks = new List<CreditBlock> { new(CreditKind.Paragraph, Intro) };
        foreach (var section in Data)
        {
            blocks.Add(new CreditBlock(CreditKind.Heading, section.Title));
            foreach (var line in section.Lines) blocks.Add(new CreditBlock(CreditKind.Item, line));
        }
        var assembly = typeof(CreditsText).Assembly;
        var folder = $"credits/{Loc.Code}/";
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith(folder, StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
            blocks.AddRange(Parse(reader.ReadToEnd()));
        }
        return blocks;
    }

    [GeneratedRegex(@"^#{1,6} ")]
    private static partial Regex HeadingMark();

    [GeneratedRegex(@"^([-*+]|\d+\.) ")]
    private static partial Regex ItemMark();

    [GeneratedRegex(@"^:?-*:?$")]
    private static partial Regex TableRule();

    [GeneratedRegex(@"`([^`]+)`|https?:[^\s)<|]+")]
    private static partial Regex Code();

    [GeneratedRegex(@"!\[[^\]]*\]\([^)]*\)")]
    private static partial Regex Picture();

    [GeneratedRegex(@"\[([^\]]+)\]\((\u0001\d+\u0001)\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"\*{1,3}([^*]+)\*{1,3}")]
    private static partial Regex Emphasis();

    [GeneratedRegex(@"<br\s*\/?>")]
    private static partial Regex Break();

    [GeneratedRegex(@"<\/?[a-z]+>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"\u0001(\d+)\u0001")]
    private static partial Regex Kept();

    /// <summary>Takes the marks away. File names and addresses stay as they are: underscores and &lt;id&gt; mean nothing there.</summary>
    private static string Clean(string s)
    {
        var kept = new List<string>();
        s = Code().Replace(s, m =>
        {
            kept.Add(m.Groups[1].Success ? m.Groups[1].Value : m.Value);
            return $"\u0001{kept.Count - 1}\u0001";
        });
        s = Picture().Replace(s, "");
        s = Link().Replace(s, "$1 ($2)");
        s = Emphasis().Replace(s, "$1");
        s = Break().Replace(s, " ");
        s = Tag().Replace(s, "");
        return Kept().Replace(s, m => kept[int.Parse(m.Groups[1].ValueSpan, System.Globalization.CultureInfo.InvariantCulture)]).Trim();
    }

    /// <summary>Headings, lists, tables and paragraphs of a Markdown file; the first row of a table names its columns and is left out.</summary>
    public static List<CreditBlock> Parse(string markdown)
    {
        var blocks = new List<CreditBlock>();
        var inTable = false;
        foreach (var raw in markdown.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) inTable = false;
            else if (HeadingMark().IsMatch(line))
            {
                blocks.Add(new CreditBlock(CreditKind.Heading, Clean(line.TrimStart('#')[1..])));
                inTable = false;
            }
            else if (line[0] == '|')
            {
                var cells = line.Split('|')[1..^1].Select(Clean).ToList();
                if (cells.TrueForAll(c => TableRule().IsMatch(c))) continue;
                if (inTable) blocks.Add(new CreditBlock(CreditKind.Item, string.Join(", ", cells.Where(c => c.Length > 0))));
                inTable = true;
            }
            else if (ItemMark().IsMatch(line)) blocks.Add(new CreditBlock(CreditKind.Item, Clean(ItemMark().Replace(line, ""))));
            else if (!line.StartsWith("---", StringComparison.Ordinal) && !line.StartsWith("```", StringComparison.Ordinal))
            {
                if (blocks.Count > 0 && blocks[^1].Kind != CreditKind.Heading && raw.StartsWith("  ", StringComparison.Ordinal))
                    blocks[^1] = blocks[^1] with { Text = blocks[^1].Text + " " + Clean(line) };
                else blocks.Add(new CreditBlock(CreditKind.Paragraph, Clean(line)));
            }
        }
        blocks.RemoveAll(b => b.Text.Length == 0);
        return blocks;
    }

    // ---------- Rolling credits ----------

    /// <param name="crew">Flying together: everybody who belongs to the crew instead of Mika alone.</param>
    public static List<RollLine> Roll(ICrew? crew = null)
    {
        var lines = new List<RollLine>
        {
            new(RollKind.Mark, "ECHOLOT"),
            new(RollKind.Small, Loc.L("Eine Reise durch das echte Sonnensystem", "A journey through the real solar system")),
        };

        void Add(string title, IEnumerable<string> names)
        {
            lines.Add(new RollLine(RollKind.Heading, title));
            foreach (var name in names) lines.Add(new RollLine(RollKind.Line, name));
        }

        var people = crew is null ? [] : CrewTexts.People(crew);
        Add(Loc.L("An Bord der Kormoran", "Aboard the Kormoran"), crew is null ? ["Mika Arndt"] : []);
        foreach (var (who, name) in people) lines.Add(new RollLine(RollKind.Cast, CrewTables.FullName[(int)who], name));
        Add(Loc.L("Im Funk", "On the radio"),
        [
            Loc.L("Ines Falk, Raumflugkontrolle Darmstadt", "Ines Falk, Mission Control Darmstadt"),
            Loc.L("LOT, Bordrechner", "LOT, ship's computer"),
            Loc.L("Johanna Arndt, Projekt Nereus", "Johanna Arndt, Nereus project"),
            .. people.Any(p => p.Who == Who.Sascha) ? (string[])[Loc.L("Professor Lenz · auf Ines Falks Tastatur", "Professor Lenz · on Ines Falk's keyboard")] : [],
        ]);
        Add(Loc.L("Unter dem Eis, in den Wolken, auf dem Methan", "Under the ice, in the clouds, on the methane"),
        [
            Loc.L("Schwebfäden der Venus", "Drift threads of Venus"),
            Loc.L("Rostschleier des Mars", "Rust veil of Mars"),
            Loc.L("Schweber des Jupiter", "Floaters of Jupiter"),
            Loc.L("Weider und Sänger Europas", "Grazers and singers of Europa"),
            Loc.L("Fächer von Enceladus", "Fans of Enceladus"),
            Loc.L("Filmtreiber des Ligeia Mare", "Film drifters of Ligeia Mare"),
            Loc.L("Lichtchor von Triton", "Choir of light of Triton"),
        ]);
        foreach (var section in Data) Add(section.Title, section.Lines.Select(x => (string)x));
        lines.Add(new RollLine(RollKind.Small, Loc.L("Die vollständige Liste steht im Hauptmenü unter „Quellen und Dank“.", "The full list is in the main menu under “Sources and thanks”.")));
        Add(Loc.L("Mit Dank an", "With thanks to"),
        [
            Loc.L("alle, die Sonden bauen, starten und jahrzehntelang auf Antwort warten", "everyone who builds probes, launches them and waits decades for an answer"),
            Loc.L("und an alle, die ihre Bilder und Messungen der Welt schenken", "and everyone who gives their images and measurements to the world"),
        ]);
        lines.Add(new RollLine(RollKind.Quote, Loc.L("Man wirft ein Lot aus und wartet.", "You let down a line, and you wait.")));
        return lines;
    }
}

/// <summary>Movement of the rolling credits in runCredits() of src/ui/credits.ts.</summary>
/// <param name="height">Height of the picture.</param>
/// <param name="length">Height of the whole text.</param>
public sealed class CreditsRoll(double height, double length)
{
    private readonly double _end = height * 0.56 - length;
    private double _hold;

    /// <summary>Upper edge of the text.</summary>
    public double Y { get; private set; } = height * 0.72;
    /// <summary>Six times as fast, while the key is held.</summary>
    public bool Fast { get; set; }
    /// <summary>The last lines have stood still for five seconds.</summary>
    public bool Done { get; private set; }

    public void Tick(double dt)
    {
        Y -= dt * (Fast ? 6 : 1) * height * 0.062;
        if (Y >= _end) return;
        Y = _end;
        _hold += dt;
        if (_hold > 5) Done = true;
    }
}
