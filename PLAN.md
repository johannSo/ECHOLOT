# ECHOLOT – Plan & Vertrag (lebendes Dokument)

> Browser-3D-Weltraumspiel. Echtes Sonnensystem, 2080. Du bist Mika Arndt, allein an Bord der **Kormoran**.
> Alles sichtbar Existierende ist echt oder plausibel; einzig die Kreaturen sind erfunden. KEINE Alien-Technik, kein Aliensignal.
> Anspruch: Indie-Studio-Demo. **Poliert schlägt mehr Inhalt. Platzhalter verboten.**

## 1. Story in einem Absatz
Das Mondrückseiten-Teleskop Daedalus hört in Jupiters Radiorauschen einen Rhythmus. Mika folgt ihm: Mond → Venus (Wolken) → Mars → Jupiter → Europa.
**Wendepunkt (Europa):** Das Signal ist nicht fremd. Es ist der Ping-Code der verschollenen Sonde *Nereus* (gestartet 2049) – Mikas eigener Herzschlag
vor der Geburt, von Mikas Mutter Johanna als Ping hinterlegt. Die Wesen unter dem Eis antworten seit 26 Jahren darauf – und haben ihn weitergesungen:
durch Jupiters Magnetschweif zum Saturn (Enceladus, Titan), weiter zu Uranus und Neptun. Jede Welt hat eine eigene Stimme hinzugefügt.
Nereus' Batterie stirbt, die Kette verstummt von innen nach außen. Mika fliegt dem **letzten Echo** hinterher bis Triton und entscheidet: antworten oder lauschen. Heimkehr.
Dialog: `src/story/lines.json` (Quelle der Wahrheit für Stimme und Untertitel). Mika ist geschlechtsneutral (Du-Anrede) und stumm.

## 2. Hauptmissionen (id → Ort → Spielkern)
| id | Ort | Kern |
|---|---|---|
| m0 | Erdorbit | Cockpit hochfahren, Fluglage, Schub, Ziel wählen, Reiseflug |
| m1 | Mond, Krater Daedalus (5.9°S 179.4°E) | Landen, aussteigen, zur Radiostation, Speicherkern bergen, Signal erstmals hören |
| m2 | Venus, 53 km Höhe | Wolkentauchgang, Höhe halten, Probe; erstes Leben (Schwebfäden) |
| m3 | Mars, Candor Chasma (Valles Marineris) | Landen, Felsüberhang/Höhle, Rostschleier-Biofilm im Lampenlicht |
| m4 | Jupiter, Wolkenoberseite ~1 bar | Schweber (Ballonwesen), die im Takt atmen |
| m5 | Europa, Conamara Chaos (9.5°N 87°E) | Landen, Tauchkapsel „Lot" durch Spalte in Eisschalen-See, Pulsen folgen, Sänger, **Nereus**, Wendepunkt |
| m6 | Enceladus, Damaskus-Sulcus (Südpol) | Fontänen durchfliegen (Probe), landen, Spalte, Fächerkolonie im Eis |
| m7 | Titan, Ufer Ligeia Mare | Dunst-Abstieg, Methanufer, Filmtreiber; Nachricht: Nereus verstummt |
| m8 | Uranus (Orbit; Miranda optional landbar) | Messung in der Stille, Echo zieht vorbei |
| m9 | Triton, Südpolkappe | Geysire, Klareis-Feld, Lichtchor unter den Füßen, letztes Echo, **Entscheidung** |
| m10 | Heimflug/Erde | Epilog, Abspann, danach freies Erkunden |
Optional mit eigenen Logbuch-Einträgen: Merkur, Io, Ganymed, Kallisto, Saturnringe, Miranda, Sonne, weitere Monde.

## 3. Welt & Konventionen (NICHT verhandelbar)
- **Einheiten:** Meter, Sekunden, kg, Radiant. Positionen in JS-Doubles (`Vector3` ist double-fähig, solange nicht in Float32Array).
- **Szenen-Achsen = körperfeste Achsen des Referenzkörpers** (`world.ref`). Y = Nordpol, X = (lat 0, lon 0), Z = −(lon 90°E) → `dir = (cosφ·cosλ, sinφ, −cosφ·sinλ)`, λ = Ost-Länge.
- **Floating Origin:** Kamera steht in der Render-Szene immer bei (0,0,0). Jedes Szenenobjekt hat eine wahre Position (double, Ref-Körper-Zentrum = 0) und wird pro Frame auf `true − cameraTrue` gesetzt. Hilfe: `world.place(obj, truePos)`.
- **Eine Szene, eine Kamera, Reversed-Z mit 32F-Depth** (near 0.05, far 1e13). Nie logarithmic depth, nie eigene Depth-Tricks.
- Himmel/Sonne/andere Körper drehen sich um uns: `world.sunDir`, `world.bodyPos(id)`, `world.bodyQuat(id)` sind schon in Ref-Achsen.
- Zeit: `world.jd` (Julianisches Datum). Echte Ephemeriden (Kepler-Elemente JPL), IAU-Rotation. Läuft 1× im Spiel, Zeitraffer nur im Reiseflug.
- Lichteinheiten: Sonnen-Beleuchtungsstärke an der Erde = `SUN_E=10` (willkürliche HDR-Einheit), sonst 1/r² gedämpft: Belichtung passt sich an (Auto-Exposure), aber Neptun DARF dunkler/kühler wirken.
- HDR linear bis zum Tonemapping in `render/post`. Farbmanagement: Albedo-Texturen sRGB, Rest linear.
- Sprache: Deutsch und Englisch (Oberfläche, Untertitel, Stimmen); Paare im Code über `L(de, en)` aus `src/core/i18n.ts`, Prüfung mit `node tools/i18n.mjs`.

## 4. Technik
Three.js (WebGL2) + TypeScript + Vite. Kein React. Physik selbst geschrieben. `three-mesh-bvh` für Mesh-Kollision. Worker für Terrain.
Budget auf Laptop-iGPU (Iris Xe/M1) @1080p, dynamische Auflösung (0.55–1.0): ≤ 350 Draw Calls, ≤ 1.2 M Dreiecke, ≤ 16 ms. Auslieferung ≤ 160 MB gesamt, Erstladung bis Menü ≤ 25 MB; Körperdaten werden bei Bedarf geladen und wieder freigegeben.
Achtung: Diese Maschine hat keine GPU (SwiftShader, 4 Kerne). Bildrate hier ist NICHT aussagekräftig; Aufwand über Draw Calls/Dreiecke/Shader-Kosten beurteilen.

## 5. Stil
Referenz: Apollo-/Hasselblad-Fotografie, Cassini/Juno/HiRISE, nicht Science-Fiction-Kino. Hartes Licht im Vakuum, schwarze Schatten mit Rückstreuung vom Boden, Mond-Opposition-Effekt, ehrliche Farben (nicht übersättigte „enhanced" Karten).
UI: ruhig, dünn, präzise – wie Fluginstrumente: warmes Weiß `#EDE6D6`, ein Akzent Signal-Orange `#FF7A33`, ein kühler Zweitton `#8FB7C9` nur für Messwerte des Horchers. Keine Neon-Cyan-Hologramme. Schrift: Barlow/Barlow Condensed (UI), B612 Mono (Instrumente – echte Cockpitschrift von Airbus). Lokal ausgeliefert.

## 6. Verzeichnisse
`src/core` Schleife, Input, Events, Einstellungen, Speicher · `src/world` Körper, Ephemeriden, Bezugssysteme, Höhenfunktion · `src/render` Renderer, Post, Atmosphäre, Schatten, Himmel, Terrain, Gasriesen, Ringe, Partikel · `src/entities` Schiff, Cockpit, Astronaut, Kreaturen, Requisiten · `src/game` Flug, Laufen, Tauchen, Reiseflug, Scanner · `src/story` Drehbuch, Missionen, Logbuch · `src/audio` · `src/ui` · `tools/` Asset-Pipeline (reproduzierbar) · `public/assets/` ausgelieferte Assets · `docs/` Referenzen, Screenshots.

## 7. Fortschritt
Siehe unten; jede Phase wird hier abgehakt.
- [x] Werkzeugprüfung: Blender 5.3 (bpy), Python, Playwright/Chromium (SwiftShader, keine GPU), offene Netzquellen, lokale TTS-Modelle
- [x] Drehbuch (130 Zeilen), Architekturvertrag (docs/ENGINE.md)
- [x] Engine-Kern: Ephemeriden, Bezugssysteme, Reversed-Z-Pipeline, Atmosphäre, Schattenkaskaden, Quadtree-Gelände, Flug, Reiseflug
- [x] Phase 1 Assets: geo_rocky, geo_sky, ship, cockpit, astronaut, creatures, props, music_sfx, voice
- [x] Phase 2a Systeme: ui, story, eva, skyworlds, terrainart
- [x] Phase 2b: shipView, sites, dive, sound
- [x] Phase 3 Integration und Story-Durchlauf per Bot (m0–m10, beide Enden ohne Fehler)
- [x] Phase 4 Art-Director-Runden je Schauplatz gegen Referenzfotos
- [x] Phase 5 frischer Komplettdurchlauf, README, CREDITS, Auslieferung
- [x] Nachbesserung nach Spielerkritik: Marke auf jeder Strecke, Tempo nach Entfernung, Automatik (T), Gespräche überspringen (Enter)
- [x] Englische Fassung: Sprachumschalter (Laden, Hauptmenü, Einstellungen), 801 Textpaare, Beschriftungen auf Modellen, 130 Funksprüche neu gesprochen; Durchlauf in beiden Sprachen auf dem ausgelieferten Stand
- [x] Bauen, Kampf und Spannung (`docs/PLAN_ACTION.md`): Schürfer auf vier Welten, Horchposten auf elf, Eis in der Fontäne, Blitze auf Jupiter, Böenfront auf Titan; 17 neue Funksprüche je Sprache; 39 Befunde aus fünf Gegenprüfungen behoben
- [x] Gemeinsames Spiel für zwei bis vier (`docs/CREW.md`): Lobby, Sensorköpfe, sichtbare Freunde, geteilte Gefechte, Geschichte für jede Zahl von Leuten; 45 Befunde aus fünf Gegenprüfungen, 44 behoben; ganze Reise im Browser zu dritt und zu zweit und noch einmal allein auf dem ausgelieferten Bau
- [ ] Offen: ein Abend mit echten Leuten (Konten auf claude.ai, zweiter Rechner im Heimnetz), Bildrate mit Freunden auf echter Grafikkarte, Probe mit Kopfhörern

Notiz: Die reale Ephemeride ergibt für März 2080 heliozentrische Längen Jupiter −58°, Saturn −54°, Uranus −59° – die Kette durch den Magnetschweif passt tatsächlich.
