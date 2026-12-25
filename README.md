# ECHOLOT

*[English version](README.en.md)*

Ein Weltraumspiel im Browser. März 2080: Du bist Mika Arndt, allein an Bord der *Kormoran*. Ein Teleskop auf der Mondrückseite hört in Jupiters Radiorauschen einen Rhythmus, und du folgst ihm vom Mond bis Triton. Oder ihr seid zu zweit, zu dritt oder zu viert an Bord. Sonne, Planeten und Monde stehen, kippen und leuchten nach echten Daten. Erfunden sind nur die Geschichte, das Schiff und die Lebewesen.

Die Handlung dauert ungefähr eine Stunde. Danach steht das ganze System zum freien Erkunden offen.

## Starten

Du brauchst [Node.js](https://nodejs.org) ab Version 18 und einen aktuellen Chrome oder Edge. Im Spielpaket liegt das Spiel fertig gebaut in `dist/`; es wird nichts installiert und nichts nachgeladen.

```bash
node start.mjs
```

Der Browser öffnet sich von selbst. Doppelklick geht auch: `start.bat` (Windows), `start.command` (macOS), `start.sh` (Linux). Direktes Öffnen von `dist/index.html` klappt nicht, weil Browser dabei das Laden der Spieldaten sperren.

Kopfhörer und Vollbild (F11) lohnen sich. Ruckelt es, hilft **Einstellungen → Qualität → Niedrig**.

### Aus diesem Repository

Das Repository enthält alle Spieldaten in `public/`, aber kein fertiges `dist/`. Baue es einmal selbst:

```bash
npm install && npm run build
node start.mjs
```

### „Der Start hat nicht geklappt“ mit `[object Event]`

Dann fehlen meist Spieldaten; am Browser liegt es in dem Fall nicht, auch wenn die Meldung das nahelegt. Prüfe, ob `public/` vollständig ist, und baue neu. Im ursprünglichen Quellpaket `echolot-quellen.zip` fehlt dieser Ordner: Nimm dieses Repository oder das Spielpaket `echolot-spiel.zip`.

Beende vorher mit Strg+C ein ECHOLOT, das noch läuft, sonst öffnet sich wieder das alte.

## Zusammen spielen

Zwei bis vier Leute fliegen ein Schiff durch dieselbe Geschichte; am besten geht es zu dritt. Eine Person steuert, die anderen hören, messen und suchen an drei Sensorköpfen außen am Schiff. Am Boden steigen alle aus. Plätze tauscht ihr jederzeit, und Freunde können auch mitten in der Reise dazukommen.

Im Hauptmenü wählt eine Person **Gemeinsam fliegen → Schiff bereitstellen**. Das Spiel zeigt einen Code aus fünf Zeichen. Die anderen geben ihn unter **Gemeinsam fliegen** ein, suchen sich eine Figur aus und drücken **Bereit**. Dann legt ihr ab.

**Mit dem heruntergeladenen Spiel, im selben Netz.** Nur eine Person braucht den Download und Node.js.

1. Sie startet das Spiel mit `node start.mjs` und stellt ein Schiff bereit.
2. Fragt die Firewall nach, erlaubt sie Node in privaten Netzen.
3. Das Spiel zeigt einen Link. Die anderen öffnen ihn in Chrome oder Edge auf ihrem Computer.

Das Fenster mit `start.mjs` bleibt offen, solange ihr spielt. `node start.mjs --lan` öffnet das eigene Netz schon beim Start und schreibt die Adresse ins Fenster. Wohnt ihr nicht zusammen, braucht ihr dafür ein gemeinsames VPN; erkennt das Spiel dessen Adresse nicht, hilft `--lan=ADRESSE`.

**Auf einem eigenen Server.** Alle öffnen einfach den Link, egal wo sie sind; niemand braucht den Download. Wie du das einrichtest, steht unter [Auf einem Server](#auf-einem-server).

**Als Seite auf claude.ai.** Alle melden sich dort an. Wem die Seite gehört, der lädt die anderen oben über **Teilen** namentlich ein, gibt ihnen das Recht zum Kommentieren (Commenter) und schickt ihnen den Link. Nur Ansehen reicht für Leute außerhalb der eigenen Organisation nicht: Ihnen gibt claude.ai dann die Modelle und Karten nicht heraus. Wer die Seite öffnet, sieht euer Schiff unter **Gemeinsam fliegen** in der Liste.

Gut zu wissen:

- Gespeichert wird auf dem Rechner jedes Mitspielers. Beim nächsten Mal steht eure Reise in der Lobby zur Auswahl. Eine Reise, die jemand allein angefangen hat, könnt ihr als Kopie mitnehmen.
- Reißt die Verbindung ab, geht es nach dem Neuladen der Seite von selbst weiter. Geht jemand, fliegen die anderen weiter.
- Alle brauchen dieselbe Fassung des Spiels. Wird die Seite auf claude.ai neu veröffentlicht, endet die laufende Reise für alle; der Spielstand bleibt. Auch eine neue Fassung auf dem eigenen Server unterbricht die Reise.
- Deutsch und Englisch lassen sich in einer Mannschaft mischen.
- Einen Sprachkanal hat das Spiel nicht. Manche Funksprüche hört nur eine Person: Erzählt sie den anderen. Sitzt ihr im selben Raum, schaltet das in der Lobby ein; dann kommen diese Sätze nur als Untertitel.
- Geprüft ist das gemeinsame Spiel bisher nur auf einem einzelnen Rechner, mit mehreren Browserfenstern und mit Testspielern. Ein Abend mit echten Leuten, ein zweiter Computer im Heimnetz und die Seite auf claude.ai mit mehreren Konten stehen noch aus.

## Auf einem Server

Das `Dockerfile` baut das Spiel und startet `start.mjs` auf Port 4280. Davor gehört ein Proxy, der https übernimmt und WebSockets durchlässt.

| Einstellung | Bedeutung |
|---|---|
| `PUBLIC_URL` | Adresse, unter der alle das Spiel öffnen, zum Beispiel `https://echolot.example.com`, ohne Pfad. Ohne sie geht nur das Alleinspiel |
| `PORT` | Port, voreingestellt 4280 |
| `LISTEN` | Adresse, auf der das Spiel lauscht. Das Dockerfile setzt `0.0.0.0`, sonst gilt `127.0.0.1` |

```bash
docker build -t echolot .
docker run -d --restart unless-stopped -p 127.0.0.1:4280:4280 -e PUBLIC_URL=https://echolot.example.com echolot
```

**Mit [ServerOS](https://serveros.com):**

1. Lass die Domain per DNS auf den Server zeigen.
2. Wähle auf der Seite der Maschine **Deploy service → Your own code** und trage die Adresse dieses Repositorys ein.
3. Stelle Port 4280 ein und lege die Einstellung `PUBLIC_URL` an.
4. Trage unter **Address** dieselbe Domain ein.

Gut zu wissen:

- Nur eine Instanz starten: Die Schiffe liegen im Arbeitsspeicher, Leute auf verschiedenen Instanzen finden sich nicht.
- Eine Anmeldung gibt es nicht. Wer die Adresse kennt, kann spielen; zusammen spielen können höchstens 28 Leute gleichzeitig.
- Das Image ist ungefähr 800 MB groß.

## Sprache

Das Spiel spricht Deutsch und Englisch: Stimmen, Untertitel, Menüs, Logbuch und Cockpit. Beim ersten Start richtet es sich nach der Sprache deines Browsers. Umschalten kannst du auf dem Ladebildschirm, im Hauptmenü und in den Einstellungen. Das Spiel lädt dafür neu, dein Fortschritt bleibt erhalten.

## Steuerung

F1 zeigt die Übersicht im Spiel, mit den Tasten deiner Tastatur. Ein Gamepad funktioniert ebenfalls.

| Im Schiff | |
|---|---|
| Maus | Nase ausrichten |
| W / S, A / D | Schub voraus und zurück, seitlich |
| Leertaste / C | steigen und sinken, abheben |
| Q / E | rollen |
| Umschalt, X | voller Schub, bremsen bis zum Stillstand |
| V | Cockpit oder Außenkamera |
| G, **B** | Fahrwerk, Landeautomatik |
| **T**, M | Automatik zum Ziel oder Reiseflug, Systemkarte |

| Zu Fuß | |
|---|---|
| W A S D, Umschalt | gehen, schneller gehen |
| Leertaste | springen |
| **F** | benutzen, aus- und einsteigen |
| L, O, V | Helmlampe, Sonnenvisier, Blick von außen |

| Überall | |
|---|---|
| **R** oder linke Maustaste halten | anpeilen und erfassen; derselbe Strahl schaltet Schürfer ab und zersprengt Eis |
| N, J, P | Horcher, Logbuch, Fotomodus |
| **T** | Automatik zum Ziel, auch zu Fuß und in der Kapsel; auf dem Rückweg direkt zur Leiter |
| **Enter** | nächster Funkspruch; gehalten: ganzes Gespräch überspringen |
| Esc | Pause; zu mehreren das Menü, die anderen fliegen dabei weiter |

| Zusammen | |
|---|---|
| **1** | ans Steuer |
| **2**, **3**, **4** | Sensorkopf am Mast, am Bauch, am Heck |
| V | vom Kopf zurück in die Kabine |
| Leertaste am Kopf | Kraft geben |
| K, U | Marke setzen, den anderen etwas zurufen |
| I | zu den anderen aufschließen |
| **F** bei Freunden | aufhelfen, Luft teilen |

In der Tauchkapsel gelten die Schiffstasten; **E** sendet einen Sonar-Ping.

## Was fertig ist

- **Geschichte:** elf Kapitel von der Erdumlaufbahn über Mond, Venus, Mars, Jupiter, Europa, Enceladus, Titan und Uranus bis Triton und zurück, mit Wendepunkt unter Europas Eis und zwei Enden. Alle Funksprüche sind vertont und untertitelt.
- **Sonnensystem:** Sonne, acht Planeten, 21 Monde, Ceres und Pluto in echter Größe, Neigung und Stellung zum Datum im Spiel. Landen kannst du auf elf Welten: Merkur, Mond, Mars, Io, Europa, Ganymed, Kallisto, Enceladus, Titan, Miranda und Triton. Venus und Jupiter erlebst du in den oberen Wolken, die übrigen aus der Umlaufbahn.
- **Schiff:** die *Kormoran* mit Ausstiegsluke, Leiter und ausmodelliertem Cockpit; die Bildschirme zeigen die Werte des Flugmodells.
- **Zu Fuß:** Gang und Sprung richten sich nach der Schwerkraft des Ortes. In der Tauchkapsel geht es unter Europas Eis.
- **Schürfer:** verlassene Bergbauroboter, die auf den Boden hämmern und nach Wasser horchen, also auch nach dir. Spring über den Staubring und halte den Messstrahl in den offenen Trichter. Es gibt keine Waffen, und gegen Lebewesen kämpfst du nie.
- **Horchposten:** Auf elf Welten stellst du nach Gehör eine Station auf, drei davon in der Geschichte, die übrigen beim freien Erkunden.
- **Spannung:** Eisbrocken in den Fontänen von Enceladus, nahe Blitze auf Jupiter, eine Böenfront auf Titan, vor der dein Mast verankert sein will. Verlieren kannst du dabei nichts Dauerhaftes, die Geschichte geht immer weiter. Wer es ohne Druck mag, stellt **Einstellungen → Gegenwehr → Ruhig** ein.
- **Lebewesen:** acht erfundene Arten, jede mit Eintrag im Logbuch.
- **Ton:** Musik, die auf Ort und Lage reagiert. Im Vakuum hörst du nur, was Rumpf und Anzug übertragen.

## Was absichtlich fehlt

- **Landung auf Venus und Erde.** Den Venusboden überlebt kein bemanntes Schiff, und für die Erde fehlt der *Kormoran* der Hitzeschild.
- **Landung auf kleinen Monden, Ceres und Pluto.** Dort hätte es keine ausgearbeiteten Orte gegeben.
- **Waffen, Handel, Basisbau.** Das Spiel dreht sich ums Fliegen, Gehen und Zuhören. Auch die Schürfer besiegst du mit gutem Gehör.
- **Steuerung per Touchscreen.** Gebaut ist es für Tastatur und Maus oder Gamepad.

## Abweichungen vom echten Weltraum

- **Reisezeit.** Ein erfundener Dauerschubantrieb bringt dich in Wochen oder Monaten statt in Jahren ans Ziel. Der Reiseflug rafft diese Tage auf etwa eine halbe Minute; Datum und Planeten laufen dabei richtig weiter.
- **Fliegen.** Nah am Boden fliegt das Schiff langsam, in großer Höhe viel schneller, als ein echtes könnte. Ein Bordrechner bremst die Drift; mit der Taste für „Antriebsregelung lösen“ treibst du frei.
- **Weite Wege.** Je weiter das Ziel, desto schneller sind Schiff, Tauchkapsel und Anzug unterwegs; nah am Ziel gilt wieder das ruhige Tempo. Ein echter Raumanzug läuft nicht so schnell, eine echte Tauchkapsel fährt keine 14 m/s.
- **Sonnenstand.** Das Schiff kommt an, wenn das Licht am Landeplatz passt.
- **Gelände.** Echt vermessen sind Mond, Merkur, Mars und Enceladus, Titan nur grob. Bei Io, Europa, Ganymed, Kallisto, Triton und Miranda stimmt die Lage der Formen, die Höhe ist aus Fotos geschätzt. Feine Details unterhalb der Kartenauflösung sind überall berechnet.
- **Nie fotografierte Gebiete.** Die Nordhälften von Triton und den Uranusmonden sind ergänzt.
- **Farben.** Sie folgen veröffentlichten Spektren und Fotos, sind aber Näherungen. Die Belichtung passt sich an wie bei einer Kamera; draußen bei Neptun wäre es für das Auge dunkler.
- **Eis in den Fontänen.** Echte Fontänen auf Enceladus bestehen aus feinem Eisstaub. Brocken, die einem Schiff gefährlich werden, sind erfunden.
- **Schürfer.** Einen solchen Roboter gibt es nicht. Seismische Suche mit Schlag und Horchen dagegen ist auf der Erde üblich, auch Apollo hat sie auf dem Mond benutzt.
- **Das Leben und die Signalkette sind erfunden.** Die Planetenstellung dafür nicht: 2080 stehen Jupiter, Saturn und Uranus von der Sonne aus fast in einer Linie. Neptun steht dagegen auf der anderen Seite der Sonne; dass das Echo auch Triton erreicht, ist erfunden.

## Was geprüft ist und was nicht

- Die Geschichte wurde in einem echten Browser von einem Testprogramm gespielt, das dieselben Wege geht wie du: fliegen, landen, aussteigen, laufen, benutzen, zuhören. Der letzte Durchlauf lief in beiden Sprachen auf dem ausgelieferten Stand von einem frischen Start bis zum Abspann, ohne Fehlermeldung. An allen wichtigen Stellen wurden Bilder gemacht und mit Fotos von Raumsonden verglichen.
- **Nicht gemessen: die Bildrate auf einer echten Grafikkarte.** Die Testmaschine hatte keine. Die Grenzen für Dreiecke, Schatten und Speicher sind auf Notebooks ausgelegt, die Auflösung passt sich im Betrieb selbst an. Bestätigen muss das ein Gerät mit Grafikkarte.
- **Nicht mit Ohren gehört: der Ton.** Pegel, Übergänge, Schleifen und die Aussprache der Stimmen sind nur mit Messprogrammen geprüft.
- Die Qualitätsstufe „Hoch“ wurde an sieben Schauplätzen der Handlung angesehen, „Mittel“ durchgehend.
- Das Gamepad wurde nur simuliert, nicht mit einem echten Gerät ausprobiert.

## Was als Nächstes verbessert werden sollte

1. Auf mehreren Notebooks spielen und die Qualitätsstufen nach gemessener Bildrate einstellen. Am teuersten sind die Wolken von Venus und Jupiter.
2. Stimmen mit Schauspielern aufnehmen. Die jetzigen sind künstlich erzeugt.
3. Texturen von Schiff, Cockpit und Astronaut komprimieren; das spart Speicher auf der Grafikkarte und Ladezeit.
4. Die Klippenkante auf Miranda ist aus der Nähe weicher als echter Eisbruch.
5. Weitere Landeplätze mit eigenen Funden abseits der Handlung, vor allem auf Merkur, Io, Ganymed und Kallisto.

## Bilder

Aktuelle Bilder aus dem Spiel liegen in `docs/screenshots/`: `auswahl` (hohe Qualität), `handlung` (ein kompletter Durchlauf der Reihe nach), `gemeinsam` (eine Reise zu dritt, niedrige Qualität) und `oberflaeche` (Menüs, Karte, Logbuch).

## Quellen

Alle verwendeten Karten, Fotos, Klänge, Schriften und Programme stehen mit Herkunft und Lizenz in `CREDITS.md` und im Spiel unter **Quellen und Dank**.

Selbst bauen: `npm install && npm run build`. Für Plattformen mit begrenzter Dateizahl fasst `node tools/hosted.mjs` danach die Stimmen je Sprache zu einer Datei zusammen und packt die Höhenkarten verlustfrei kleiner. Der Plan mit dem Verlauf der Arbeit steht in `PLAN.md`.
