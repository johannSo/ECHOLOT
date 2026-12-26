using Echolot.Core.World;

namespace Echolot.Core.Ui;

/// <summary>Port of src/ui/facts.ts: short texts about every body, for the map. Numbers: NASA/JPL Fact Sheets.</summary>
public static class Facts
{
    private static readonly Dictionary<string, LText> Texts = new()
    {
        ["sun"] = new("Ein gewöhnlicher Stern und 99,86 Prozent der Masse von allem, was du auf dieser Karte siehst.", "An ordinary star, and 99.86 per cent of the mass of everything you see on this map."),
        ["mercury"] = new("Kleinster Planet. Tagsüber 430 Grad, nachts minus 180. In den Polkratern liegt Eis.", "The smallest planet. 430 degrees by day, minus 180 by night. There is ice in the polar craters."),
        ["venus"] = new("Fast so groß wie die Erde, unter Wolken aus Schwefelsäure. In 53 Kilometern Höhe herrschen Druck und Wärme wie an einem Sommertag.", "Almost as big as Earth, under clouds of sulphuric acid. 53 kilometres up, pressure and warmth are those of a summer's day."),
        ["earth"] = new("Zuhause. Der einzige Ort, an dem du ohne Anzug vor die Tür kannst.", "Home. The only place where you can step outside without a suit."),
        ["moon"] = new("Der Erde immer dieselbe Seite zugewandt. Hinter ihm ist es funkstill.", "Always keeps the same side turned to Earth. Behind it, the radio falls silent."),
        ["mars"] = new("Rostroter Staub, dünne Luft, der tiefste Grabenbruch des Sonnensystems.", "Rust-red dust, thin air, the deepest rift valley in the solar system."),
        ["phobos"] = new("Ein Brocken von 22 Kilometern, der dreimal am Tag um den Mars läuft und ihm langsam näher kommt.", "A lump 22 kilometres across that circles Mars three times a day and is slowly drawing closer to it."),
        ["deimos"] = new("Zwölf Kilometer Geröll unter einer dicken Schicht Staub.", "Twelve kilometres of rubble under a thick layer of dust."),
        ["ceres"] = new("Zwergplanet im Asteroidengürtel. Die hellen Flecken sind Salz aus verdunstetem Wasser.", "A dwarf planet in the asteroid belt. The bright patches are salt left by evaporated water."),
        ["jupiter"] = new("Größter Planet. Sein Magnetfeld reicht bis zum Saturn, sein Radiorauschen bis zur Erde.", "The largest planet. Its magnetic field reaches as far as Saturn, its radio noise as far as Earth."),
        ["io"] = new("Über vierhundert aktive Vulkane, durchgeknetet von Jupiters Gezeiten.", "More than four hundred active volcanoes, driven by the kneading of Jupiter's tides."),
        ["europa"] = new("Eine Eisschale über einem Ozean, der mehr Wasser hält als alle Meere der Erde.", "A shell of ice over an ocean that holds more water than all the seas of Earth."),
        ["ganymede"] = new("Größter Mond überhaupt und der einzige mit eigenem Magnetfeld.", "The largest moon of all, and the only one with a magnetic field of its own."),
        ["callisto"] = new("Die älteste Oberfläche im System, seit vier Milliarden Jahren kaum verändert.", "The oldest surface in the system, hardly changed in four billion years."),
        ["saturn"] = new("Die Ringe sind fast reines Wassereis, meist nur zehn Meter dick.", "The rings are almost pure water ice, mostly only ten metres thick."),
        ["mimas"] = new("Ein Krater von 130 Kilometern auf einem Mond von 400.", "A 130-kilometre crater on a 400-kilometre moon."),
        ["enceladus"] = new("Fünfhundert Kilometer klein. Am Südpol sprüht er seinen Ozean ins All.", "Five hundred kilometres small. At its south pole it sprays its ocean into space."),
        ["tethys"] = new("Fast nur Eis, mit einem Graben, der drei Viertel um den Mond reicht.", "Almost nothing but ice, with a canyon that runs three quarters of the way round."),
        ["dione"] = new("Helle Eisklippen, hunderte Meter hoch, ziehen sich über die Rückseite.", "Bright cliffs of ice, hundreds of metres high, run across its trailing side."),
        ["rhea"] = new("Saturns zweitgrößter Mond, ein alter, kalter Schneeball.", "Saturn's second largest moon, an old, cold snowball."),
        ["titan"] = new("Dichtere Luft als die Erde. Regen, Flüsse und Meere aus flüssigem Erdgas.", "Denser air than Earth. Rain, rivers and seas of liquid natural gas."),
        ["iapetus"] = new("Eine Hälfte schwarz wie Teer, die andere weiß wie Schnee.", "One half black as tar, the other white as snow."),
        ["uranus"] = new("Auf die Seite gekippt. Ein Pol hat 42 Jahre Sonne, dann 42 Jahre Nacht.", "Tipped onto its side. A pole gets 42 years of sun, then 42 years of night."),
        ["miranda"] = new("Sieht aus wie zerbrochen und wieder zusammengesetzt. Eine Klippe ist bis zu 20 Kilometer hoch.", "Looks as if it broke and was put back together. One cliff is up to 20 kilometres high."),
        ["ariel"] = new("Lange Gräben und die hellste Oberfläche der Uranusmonde.", "Long canyons and the brightest surface of all the moons of Uranus."),
        ["umbriel"] = new("Dunkel und verkratert, bis auf einen hellen Ring am Rand.", "Dark and cratered, except for one bright ring near the edge."),
        ["titania"] = new("Größter Uranusmond, von Verwerfungen durchzogen.", "The largest moon of Uranus, crossed by faults."),
        ["oberon"] = new("Äußerster der großen Uranusmonde, mit einem Berg von elf Kilometern.", "The outermost of the large moons of Uranus, with a mountain eleven kilometres high."),
        ["neptune"] = new("Windigster Planet: bis zu 2000 Kilometer pro Stunde, fast ohne Sonnenlicht.", "The windiest planet: up to 2,000 kilometres per hour, with almost no sunlight."),
        ["triton"] = new("Umkreist Neptun rückwärts, ein Eingefangener. Stickstoffgeysire brechen durch das Eis.", "Circles Neptune backwards, a captive. Nitrogen geysers break through the ice."),
        ["pluto"] = new("Zwergplanet mit einem Herz aus Stickstoffeis und blauem Dunst am Horizont.", "A dwarf planet with a heart of nitrogen ice and blue haze on the horizon."),
        ["charon"] = new("Halb so groß wie Pluto. Beide wenden einander immer dieselbe Seite zu.", "Half the size of Pluto. The two always keep the same face turned to each other."),
    };

    /// <summary>Genitive of a planet: "Mond des Jupiter".</summary>
    private static readonly Dictionary<string, string> Of = new()
    {
        ["sun"] = "der Sonne", ["earth"] = "der Erde", ["mars"] = "des Mars", ["jupiter"] = "des Jupiter", ["saturn"] = "des Saturn", ["uranus"] = "des Uranus",
        ["neptune"] = "des Neptun", ["pluto"] = "des Pluto",
    };

    public static string About(string id) => Texts.TryGetValue(id, out var text) ? text : "";

    public static string KindOf(BodyDef b)
    {
        if (b.Id == "sun") return Loc.L("Stern", "Star");
        if (b.Id is "ceres" or "pluto") return Loc.L("Zwergplanet", "Dwarf planet");
        if (b.Parent != "sun")
        {
            var planet = Bodies.Get(b.Parent!).Name;
            return Loc.L("Mond " + (Of.GetValueOrDefault(b.Parent!) ?? planet.De), "Moon of " + planet.En);
        }
        return b.Id switch
        {
            "jupiter" or "saturn" => Loc.L("Gasriese", "Gas giant"),
            "uranus" or "neptune" => Loc.L("Eisriese", "Ice giant"),
            _ => Loc.L("Gesteinsplanet", "Rocky planet"),
        };
    }

    public static string LandText(BodyDef b)
    {
        if (b.Landable) return b.G < 0.2 ? Loc.L("Landung möglich. Du wiegst dort fast nichts.", "Landing possible. You weigh almost nothing there.") : Loc.L("Landung möglich.", "Landing possible.");
        if (b.Id == "sun") return Loc.L("Keine Landung. Annäherung bis auf sieben Millionen Kilometer.", "No landing. Closest approach seven million kilometres.");
        if (b.Id == "venus")
        {
            return Loc.L("Keine Landung: 460 Grad und 92 bar am Boden. Die Wolken in 53 Kilometern Höhe sind erreichbar.",
                "No landing: 460 degrees and 92 bar on the ground. The clouds 53 kilometres up are within reach.");
        }
        if (b.Id == "earth") return Loc.L("Keine Landung: Dafür fehlt der Kormoran der Hitzeschutz. Nur Umlaufbahn.", "No landing: the Kormoran lacks the heat shield for it. Orbit only.");
        if (b.Kind == "gas") return Loc.L("Kein fester Boden. Flug bis in die oberen Wolken möglich.", "No solid ground. You can fly down into the upper clouds.");
        return Loc.L("Keine Landung vorgesehen. Nur Umlaufbahn.", "No landing planned. Orbit only.");
    }

    /// <summary>Length of a day in days: until the same side faces the stars again.</summary>
    public static double DayLength(BodyDef b) => b.Locked && b.Orbit is { } orbit ? 360 / orbit.N : b.Wd != 0 ? 360 / Math.Abs(b.Wd) : 0;

    /// <summary>File of the small picture; there is none of the Sun, it is drawn instead.</summary>
    public static string? Thumb(string id) => id == "sun" ? null : $"ui/thumbs/{id}.webp";
}
