namespace Echolot.Core.Story.Coop;

/// <summary>
/// Port of src/story/crew/sofar.ts: "so far", three sentences per mission for everybody who gets in later (CREW.md 2.7): what
/// was, what is known, what comes now. Only things from the radio and the logbook.
/// </summary>
public static class Sofar
{
    /// <summary>By mission, "m0" to "m10". (SOFAR in the browser version.)</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<LText>> All = new Dictionary<string, IReadOnlyList<LText>>
    {
        ["m0"] =
        [
            new("März 2080, die Umlaufbahn der Erde.",
                "March 2080, in orbit around Earth."),
            new("Seit elf Tagen hört ein Teleskop auf der Mondrückseite einen Rhythmus, der von Jupiter kommt.",
                "For eleven days a telescope on the far side of the Moon has been hearing a rhythm that comes from Jupiter."),
            new("Die Kormoran soll den Speicherkern der Station holen.",
                "The Kormoran is on its way to fetch the station's memory core."),
        ],
        ["m1"] =
        [
            new("Ein Teleskop auf der Mondrückseite hört seit elf Tagen einen Rhythmus aus der Richtung von Jupiter.",
                "For eleven days a telescope on the far side of the Moon has been hearing a rhythm from the direction of Jupiter."),
            new("Die Station Daedalus steht leer, und ihre Leitung zur Erde ist langsam.",
                "Daedalus station stands empty, and its line to Earth is slow."),
            new("Also holt ihr den Speicherkern selbst und hört nach.",
                "So you are fetching the memory core yourselves, and having a listen."),
        ],
        ["m2"] =
        [
            new("Auf dem Mond habt ihr das Signal gehört: zwei Schläge, eine Pause.",
                "On the Moon you heard the signal: two beats, a pause."),
            new("Es kommt von Jupiter. Dort ging 2054 die Sonde Nereus verloren, das Projekt von Mikas Mutter.",
                "It comes from Jupiter. The Nereus probe was lost there in 2054, the project of Mika's mother."),
            new("Zum Vergleich hört ihr zuerst bei der Venus nach.",
                "To have something to compare it with, you are listening at Venus first."),
        ],
        ["m3"] =
        [
            new("In den Wolken der Venus lebt etwas: hohle Fäden, die im Wind treiben.",
                "Something lives in the clouds of Venus: hollow threads that drift on the wind."),
            new("Den Rhythmus kennen sie nicht. Sie schweigen.",
                "They don't know the rhythm. They are silent."),
            new("Die zweite Vergleichsmessung macht ihr auf dem Mars.",
                "The second comparison reading will be taken on Mars."),
        ],
        ["m4"] =
        [
            new("Auch auf dem Mars lebt etwas, an einer Höhlenwand, die nie Sonne sieht.",
                "Something lives on Mars too, on a cave wall that never sees the Sun."),
            new("Zwei Horchposten, einer auf dem Mond und einer auf dem Mars, zeigen auf denselben Punkt: Jupiters Mond Europa.",
                "Two listening posts, one on the Moon and one on Mars, point to the same place: Jupiter's moon Europa."),
            new("Auf dem Weg dorthin taucht ihr in die Wolken des Jupiter.",
                "On the way there you are diving into the clouds of Jupiter."),
        ],
        ["m5"] =
        [
            new("In den Wolken des Jupiter schweben Wesen, so groß wie Häuserblocks.",
                "In the clouds of Jupiter there are floating creatures as big as city blocks."),
            new("Sie atmen in dem Rhythmus, den ihr sucht. Gemacht haben sie ihn nicht, nur gehört.",
                "They breathe in the rhythm you are looking for. They didn't make it, they only heard it."),
            new("Er kommt von Europa, aus dem Wasser unter dem Eis.",
                "It comes from Europa, from the water under the ice."),
        ],
        ["m6"] =
        [
            new("Unter dem Eis von Europa liegt die Sonde Nereus, und um sie herum leben die Sänger.",
                "Under the ice of Europa lies the Nereus probe, and around it live the singers."),
            new("Der Rhythmus ist ein Herzschlag: Mikas, vor der Geburt. Seit sechsundzwanzig Jahren singen sie ihn zurück.",
                "The rhythm is a heartbeat: Mika's, before birth. For twenty-six years they have been singing it back."),
            new("Jetzt kommt er auch vom Saturn, und dort war Nereus nie.",
                "Now it is coming from Saturn too, and Nereus was never there."),
        ],
        ["m7"] =
        [
            new("Auf dem Saturnmond Enceladus leben Fächer im Eis, und auch sie leuchten im Takt.",
                "On Saturn's moon Enceladus there are fans living in the ice, and they glow to the beat as well."),
            new("Sie haben einen dritten, leisen Schlag dazugetan. Wer den Rhythmus weitergibt, fügt etwas hinzu.",
                "They have added a third, quiet beat. Whoever passes the rhythm on adds something."),
            new("Die nächste Spur führt zum Titan, an ein Meer aus flüssigem Erdgas.",
                "The next trace leads to Titan, to a sea of liquid natural gas."),
        ],
        ["m8"] =
        [
            new("Auf dem Titan geht ein einziger Takt elf Stunden lang.",
                "On Titan a single beat takes eleven hours."),
            new("Dann kam die Nachricht: Nereus sendet nicht mehr, und auf Europa ist es still.",
                "Then the news came: Nereus has stopped sending, and Europa is silent."),
            new("Das letzte Echo ist noch unterwegs nach außen, und ihr holt es ein.",
                "The last echo is still on its way outwards, and you are catching up with it."),
        ],
        ["m9"] =
        [
            new("Beim Uranus ist das letzte Echo an euch vorbeigezogen, mit vier Stimmen.",
                "At Uranus the last echo passed you by, with four voices."),
            new("Nereus sendet nicht mehr. Danach kommt nichts mehr.",
                "Nereus has stopped sending. Nothing will come after it."),
            new("Auf dem Neptunmond Triton wollt ihr vor dem Echo da sein.",
                "You want to reach Neptune's moon Triton before the echo does."),
        ],
        ["m10"] =
        [
            new("Auf dem Triton habt ihr das letzte Echo gehört. Aus einem Herzschlag war ein Lied geworden.",
                "On Triton you heard the last echo. A heartbeat had become a song."),
            new("Ihr habt entschieden, was danach kommt.",
                "You decided what comes after it."),
            new("Jetzt geht es nach Hause.",
                "Now you are going home."),
        ],
    };

    /// <summary>The three sentences in the current language; null = nothing to tell, only the black picture.</summary>
    public static IReadOnlyList<string>? Of(string step) => All.TryGetValue(step, out var lines) ? [.. lines.Select(l => l.ToString())] : null;
}
