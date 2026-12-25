# Story-Haken – was die Missionen von anderen Systemen erwarten

Die Missionen (src/story/missions/) sind gegen diesen Vertrag geschrieben. **Alles ist optional**: Fehlt ein Anker/eine Methode, benutzt die Story
einen Ersatzpunkt am Gelände (Versatz in Metern Ost/Nord vom Ort) und läuft weiter. Wer den Haken liefert, bekommt die bessere Szene.
`anchor(name)` liefert eine wahre Position (Ref-Achsen, Doubles), auf Bodenhöhe bzw. an der angegebenen Stelle. Unbekannte Namen: `null`/`undefined` oder Fehler werfen (wird gefangen).
api-Methoden dürfen fehlen, `void` oder Promises liefern.

## Schauplätze: `sites.whenReady(id)`
| id | Anker (Ersatzversatz O/N in m) | api |
|---|---|---|
| `daedalus` | `landing` (0/−90) freie, ebene Landestelle · `rack` (22/14) Empfängerschrank, Handhöhe · `view` (35/40) Punkt mit Blick auf die Antennen | `openRack()` Klappe auf · `takeCore()` Speicherkern entnommen (verschwindet, LEDs aus) · `state(n)` 0 zu, 1 offen, 2 leer (sofort setzen, für geladene Stände) |
| `candor` | `landing` (0/0) · `overhang` (−70/60) Eingang des Überhangs · `biofilm` (−85/70) Wand mit Rostschleier, Augenhöhe | `light(on)` optional · `react()` Film zieht sich deutlich zurück |
| `conamara` | `landing` (0/0) · `capsule` (55/25) Luke der Tauchkapsel „Lot" (Stehpunkt davor) · `crack` (60/30) Spalt | `openCapsule()` · `capsuleGone(on)` während des Tauchgangs unsichtbar |
| `damascus` | `landing` (0/0) · `crack` (45/40) Rand/Einstieg der Spalte · `fans` (70/60) Mitte der Fächerkolonie, Augenhöhe | `pulse(voices)` Kolonie schlägt mit (ab jetzt sichtbar im Takt) |
| `ligeia` | `landing` (0/0) · `shore` (60/40) Uferkante, begehbar · `film` (85/60) Filmtreiber auf dem Methan, Mitte | `measure(on)` optional: Film kräuselt sich im beschleunigten Takt |
| `triton_feld` | `landing` (105/30) Ostufer · `klareis` (−32/40) klares Eis über der großen Chorgruppe, Weg dorthin führt auf Neptun zu · `klopfer` (−40/51) Klopfer-Gerät (Stativ) · `geyser` (400/300) | `mood('calm'\|'silent'\|'answer')` Lichtchor · `wave()` eine einzelne Lichtfront vom Spieler zum Horizont (das letzte Echo) · `knocker(on)` Klopfer sendet · `packKnocker()` |
| Venus | – | über `g.get('clouds').venusStreaks` (nearest/along/strength) |
| `jupiter_wolken` | `schweber` Mitte des nächsten Schwebers (Höhe ≈ −4…+6 km um das 1-bar-Niveau) | `density(p)` egal · `sync(on)` Tiere atmen hörbar/sichtbar im Takt · `begin()` / `end()` |
| Enceladus-Fontänen | – | über `g.get('plumes')` (nearestJet/density) |
| `verona` | `edge` Kante der Klippe | – |

`jupiter_wolken` ist kein Ort in PLACES. Die Schweber-Szene wird über `sites.whenReady('jupiter_wolken')` oder ein System mit `scene('jupiter_wolken') → {anchor, api}` (`g.get('clouds')?.scene`) gesucht.

## EVA (`eva`)
Laut ENGINE.md. Aussteigen/Einsteigen registriert eva.ts selbst im Interact-System (`ship_exit`, `ship_hatch`), Sauerstoffnotfall behandelt eva.ts (`eva:rescue`).
Benutzte Clips (`playClip`): `interact`, `kneel_scan`, `look_down`.

## Tauchen (`dive`) – Missionen m5
`dive.begin()`: Promise löst sich auf, wenn die Kapsel **im freien Wasser** steuerbar ist; darf 15–45 s dauern (Schmelzfahrt). `dive.end()`: Promise, wenn man wieder auf dem Eis steht (eva) . `dive.active`, `dive.pos`, `dive.vel` (Vector3).
Während des Abstiegs: `dive.depth` (m) für die Anzeige.
`dive.anchor(name)` im Koordinatensystem von `dive.pos`: `graze` (Weideplatz an der Eisdecke, ~200 m vom Start) · `singer` (Begegnungspunkt des ersten Sängers, ~450 m) · `nereus` (Sonde, ~900 m) – notfalls Ersatz.
`dive.api`: `approach()` erster Sänger kommt heran und umrundet die Kapsel · `procession()` alle ziehen Richtung Nereus · `reveal()` Szene am Wendepunkt (Sänger versammeln sich, Puls läuft sichtbar mit) · `lightNereus(on)`.

## Schiffsansicht (`shipView`)
`shipView.power?.(0..1)`: Cockpit dunkel → an (Spielbeginn m0). Sonst Ereignisse `cue {id:'cockpit_off'|'cockpit_boot'}`.

## UI
`ui.fade(0,…)` = Schwarz (Farbe), `ui.fade(1,…)` = Bild (wie `g.pipeline.fade`). Zusätzlich: `ui.choice` – Knöpfe tragen `data-choice="<id>"` (Durchlaufskript klickt sie). `Enter` überspringt Funksprüche (Aktion `skip`).
Hauptmenü ruft: `story.hasSave(): {step,title,date}|null` · `story.newGame()` · `story.continueGame()` · `story.quitToMenu()` (speichert, bricht Mission ab).
Karte/Navigation: `story.nav: {body, place?}|null` empfohlenes Ziel · `story.canTravel(body, place?): {ok, reason?}` · Karte sendet `travel {body, place?}`; die Story startet den Reiseflug. `T` fliegt zum empfohlenen Ziel.
Logbuch: `log.entries`, `log.has(id)`, `log.unlock(id)`, Ereignis `log {id,title,first}`.

## Ton (`sound`)
`sound.engine.voice(id): number|Promise<number>` Dauer in s (0 = nicht vorhanden) · `sound.engine.stopVoice?.()` bei Überspringen · `sound.pulse?.(voices, level)` je Herzschlag vom Horcher (auch Ereignis `pulse {voices, level, omni}` zu Beginn jedes Taktes).

## Ereignis `cue {id}` – Regie-Einsätze für Musik und Bild
| id | Moment |
|---|---|
| `new_game` · `cockpit_off` · `cockpit_boot` · `m0_free` | Schwarzblende mit Herzschlag, Systeme hoch, Erde im Fenster |
| `m1_station` · `signal_first` | an der Station · Signal zum ersten Mal hörbar (Musik weg, nur der Puls) |
| `m2_descent` · `life_first` | Eintauchen · erstes Leben |
| `m3_cave` · `life_mars` · `bearing` | Überhang · Biofilm · Peilung nach Europa |
| `m4_descent` · `life_jupiter` | Jupiter-Wolken · Schweber |
| `m5_descent` · `m5_water` · `m5_singers` · `m5_wreck` · `m5_reveal` · `m5_johanna` · `m5_answer` · `m5_surface` | Europa; `m5_wreck`: Musik fast still, `m5_reveal`: Wendepunkt, `m5_johanna`: Stimme allein, `m5_answer`: volles Thema |
| `m6_rings` · `m6_plume` · `m6_fans` | Saturn, Enceladus |
| `m7_shore` · `m7_silence` | Titan · Nachricht: Nereus verstummt |
| `m8_silence` · `m8_echo` · `m8_johanna` | Uranus |
| `m9_arrival` · `m9_dark` · `m9_choir` · `m9_echo` · `m9_last` · `m9_answer` / `m9_listen` | Triton; `m9_last`: völlige Stille |
| `m10_home` · `m10_earth` · `m10_end` · `free` | Heimflug, Erde, Schluss, freies Erkunden |
| `crash` | Rumpfbruch/Tod, Abblende |

## Sonst gesendet
`story {step, stage, title}` · `story:goal {kind,...}` (maschinenlesbares Ziel, `story.goal`) · `say {id,who,duration}` · `say:end {id}` · `choice {id}` · `save` · `pulse {voices, level, omni}` · `scan:start/scan:stop {id}` · `interact:hold {id, progress}`.
