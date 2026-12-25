# Engine-Vertrag

Lies zuerst PLAN.md (§3 Konventionen!). `window.__echolot` ist die `Game`-Instanz `g` (src/core/game.ts). Systeme = Klassen mit `name`, `init/update/late/onRef` (Interface `GameSystem`), registriert in `src/main.ts` per `g.add(new X(g))`, abrufbar mit `g.get('name')`.

**Frame:** `input.beginFrame` → `world.update` → alle `system.update(dt)` (Simulation; genau eins schreibt `g.view.{pos,quat,fov,near,focus,focusOn}`) → Kamera steht → `lighting()` (setzt `U.*`) → alle `system.late(dt)` (hier Objekte mit `g.world.place(obj, truePos)` kamerarelativ setzen!) → Gelände/Himmel → Render-Pipeline (Szene HDR MSAA → Atmosphäre → `pipeline.passes` (ScreenPass) → Bloom → Belichtung → AgX → FXAA).

**Koordinaten:** Alle wahren Positionen in Ref-Achsen (körperfest, Zentrum = `world.ref`), Meter, Double. Kamera in der Szene = Ursprung. Wechselt der Ref-Körper, wird `onRef(from,to)` gerufen: eigene Zustände dort mit `world.convert(pos, quat|null, [vecs], to)` umrechnen (Aufruf passiert VOR `world.ref`-Wechsel). „Oben" = `pos.normalize()`. Boden: `g.terrain.altitude(p)`, `heightAt(dir)`, `normalAt(p, eps)`. `g.surfaceReady`, Ereignis `surfaceReady`.

**Reversed-Z:** Tiefe = near/z, 0 = unendlich, clear = 0. Nie gl_FragDepth. `depthTest` normal lassen, three dreht die Funktionen um. In ScreenPasses: `DEPTH_GLSL` aus render/pipeline.ts (`rayDir`, `sceneDist`), Uniforms uDepth/uInvProjRot/uNear.

**Licht:** `U` in render/shared.ts (gleiche Uniform-Objekte in eigene Materialien übernehmen: `uniforms: {...U, eigene}`): uSunDir, uSunColor (mit Atmosphäre), uSunRaw, uAmbSky, uAmbGround, uUp, uPlanet, uLamp*. Einheiten: Sonne bei 1 AE = 10; three-Standardmaterialien passen dazu automatisch (3 DirectionalLights = Kaskaden einer Sonne, über ShaderChunk-Patch in csm.ts; `castShadow/receiveShadow` setzen). KEINE weiteren Lichter zur Szene hinzufügen (Neukompilierung/Kosten): es gibt genau 2 SpotLights `g.lamps[0|1]` (Position kamerarelativ, `target.position` ebenso, `intensity` in denselben Einheiten·m²; 0 = aus). Leuchtendes = emissive. IBL kommt aus `g.env`. Leuchtdichten relativ zu `g.pipeline.refLum` denken: Bei Neptun ist alles 900× dunkler, die Belichtung zieht nach. Emissives darum mit `g.pipeline.refLum` skalieren, wenn es im Bild gleich hell wirken soll.
ShaderMaterials: `gl_FragColor` linear HDR ausgeben, kein tonemapping/colorspace-Chunk.

**Modi** `g.mode`: menu | flight | cruise | eva | dive | cinematic; `g.setMode(m)` → Ereignis `mode {from,to}`. `g.paused`, `g.timeScale`.

**Eingabe:** `g.input.held('aktion')`, `.pressed('aktion')`, `.look()`, Tasten in core/input.ts. `g.input.virtual[aktion]=1` / `g.input.press('aktion')` simuliert (für Tests + Durchlaufskript).

**Schiff:** `g.ship` (game/shipState.ts), `g.get('flight')` (game/flight.ts): `cam 'cockpit'|'chase'`, `place(dir, alt, heading)`, `startAuto(target)`, `liftOff()`, `addShake(a)`, `locked`. `g.get('cruise')`: `start({body, place?}, sekunden?)`, `skip()`, `estimate(body)`, `active`, `progress`, `days`.

**Assets:** `g.assets.model('ship/ship.glb')` (geteiltes GLTF; clone selbst), `.texture(path,{srgb,repeat})`, `.json(path)`, `.gunzip(path)`. Pfade relativ zu public/assets.

**Story-Haken** (Anker je Schauplatz, api-Methoden, `cue`-Ereignisse, Menü-Anbindung): docs/STORY_HOOKS.md.

**Ereignisse (g.events):** mode, ref, surface, surfaceReady, camera, gear, lights, decouple, autoland, liftoff, touchdown {v,hard}, bump {reason,v}, crash {v}, floor (id), cruiseStart {body,place,days,distance}, cruiseEnd, eva:exit, eva:enter, step {kind,surface,power}, scanned {id,life}, interact {id}, story {step}, say {id,duration}, objective, receiver (on), choice.

## Schnittstellen der Systeme (Besitzer schreibt, andere benutzen genau so)
```ts
// 'ui' src/ui/  (DOM-Overlay, kein three)
ui.subtitle(who:'falk'|'lot'|'johanna', text:string, seconds:number): void
ui.objective(text:string|null, hint?:string): void
ui.prompt(id:string, text:string|null, opts?:{key?:string, progress?:number}): void     // z.B. „F  Klappe öffnen"
ui.marker(id:string, m:{pos:()=>Vector3|null /*wahr*/, label:string, kind:'goal'|'ship'|'poi'|'life'|'target', minDist?:number}|null): void
ui.notify(text:string, kind?:'info'|'warn'|'log'): void
ui.title(big:string, small?:string, seconds?:number): Promise<void>       // Kapitel-/Ortstitel
ui.choice(q:string, options:{id:string,label:string,detail?:string}[]): Promise<string>
ui.fade(to:0|1, seconds:number, color?:string): Promise<void>            // steuert g.pipeline.fade
ui.letterbox(on:boolean): void;  ui.hud(visible:boolean): void
ui.credits(): Promise<void>;  ui.openMap(): void; ui.openLog(id?:string): void; ui.menuOpen:boolean
// Karte wählt Ziel → g.events.emit('travel',{body,place?}); Story/Navigation entscheidet und ruft cruise.start

// 'interact' src/game/interact.ts
interact.add({id, pos:()=>Vector3 /*wahr*/, radius:number, label:string, hold?:number, modes?:Mode[], enabled?:()=>boolean, use:()=>void}); interact.remove(id)
// 'scan' src/game/scan.ts – R halten; Trefferkegel um Blickrichtung
scan.add({id, pos:()=>Vector3, radius:number, range:number, label:string, life?:boolean, log:string, enabled?:()=>boolean}); scan.remove(id); scan.has(id)
// 'log' src/story/logbook.ts: unlock(entryId), entries (src/story/log.json: {id,title,place,kind,text,facts[],source,en:{title,place,text,facts[],source}}; das Spiel liest die gewählte Sprache über log.ts, Funk ebenso über lines.ts)
// 'eva' src/game/eva.ts
eva.exit():Promise<void>; eva.enter():Promise<void>; eva.active; eva.pos:Vector3; eva.vel; eva.quat; eva.yaw/pitch; eva.o2 0..1; eva.lamp:boolean; eva.view:'first'|'third'; eva.setPose(pos, heading); eva.colliders: Set<{mesh:Mesh /*BVH, Welttransform aktuell*/, origin:Vector3}>; eva.playClip(name):Promise<void>; eva.locked
// 'sites' src/entities/sites/: lädt Schauplatz, sobald world.ref = Körper und Kamera < 40 km
sites.whenReady(placeId):Promise<Site>; Site { place:Place; origin:Vector3 /*wahr*/; quat:Quaternion /*lokal→Ref: X=Ost, Y=oben, Z=Süd*/; anchor(name):Vector3 /*wahr*/; api:any }
// 'receiver' src/game/receiver.ts – der „Horcher": receiver.source={pos:()=>Vector3|null, voices:number, strength:number}|null; on:boolean; level 0..1; wave:Float32Array
// 'dive' src/game/dive.ts: dive.begin():Promise<void> (Abstieg), dive.end(), dive.pos/quat, dive.nearest…; eigene Welt unter Europas Eis
// 'story' src/story/: missions/*.ts, story.go(step), story.flags, Speicherstand
// 'sound' src/audio/director.ts – koppelt Spielzustand an AudioEngine; g.get('sound').engine
// 'shipView' src/entities/shipView.ts – Modell, Cockpit, Triebwerksflammen, Staub, Hitze
```
Ein System, das ein anderes noch nicht findet, ruft es optional auf (`g.get('ui')?.notify(...)`), damit das Spiel nach jedem Schritt läuft.

## Testen
`npm run dev` läuft dauerhaft auf http://127.0.0.1:5173 (nicht beenden; HMR lädt neu). Bilder: `tests/shot.sh out.png "<js mit g>" frames breite höhe` (max. 2 Browser gleichzeitig maschinenweit; nie direkt mehrere starten). `await settle(1500)` lädt Gelände ohne zu zeichnen; `await run(n, dt)` rechnet Bilder. Eigene Playwright-Skripte ebenso mit `flock /tmp/echolot-gl-1.lock` kapseln. Zwischenstände 640×360, 1280×720 nur zur Beurteilung. Fehler in fremden Dateien während paralleler Arbeit: 1–2 min warten, dann erneut.

## Himmelskörper mit Wolken, Ringe, Fontänen (`gas`, `clouds`, `plumes`)
- `g.get('gas')`: `views[id]` (GasView für jupiter, saturn, uranus, neptune, venus; `.globe`, `.rings?.tauAt(r)` = optische Tiefe der Ringe), `earth`.
- `g.get('clouds')`: Volumen beim Eintauchen. `density(p)` 0..1 (wahre Position im Ref-System), `here`, `visibility` (m), `fade` (0..1 Einblendung Kugel → Volumen), `streakHere`, `layers(id?)`, `layerAt(alt, id?)` (deutscher Schichtname oder null). Koppelt Schiffslicht an die Wolken und regelt darin `pipeline.exposureBias` (setzt danach auf 1 zurück).
- `venusStreaks.nearest(p, n)`, `.along(p, meter)`, `.strength(p)` 0..1: dunkle Absorberstreifen in ~53 km Höhe.
- `g.get('plumes')`: `density(p)` 0..1, `here`, `sources(id?)` (`{name, dir}`), `stripeDir(off, s)`, `nearestJet(p)` (Richtung zum nächsten kräftigen Strahl auf Enceladus).
- Prüfstand: `tests/skylab.html` (nur diese Systeme; `?vol=1` volle Volumenauflösung, `?nosurf` ohne Gelände), Bildserien mit `tests/multi.sh ORDNER B H liste.json`.

## Gelände, Boden, Geröll (`g.terrain`, `rocks`)
- `src/world/height.ts`: `HeightField.height(x,y,z,spacing)` läuft gleich im Worker und im Hauptthread (Kollision = Bild); Begleitkanäle `alb`, `rock`, `pad` der letzten Auswertung. Formen je Stil in `CFG` und den Methoden `mars/europa/enceladus/…`.
- `src/world/looks.ts`: Bodenmaterial je Körper. `tone` [Belichtung, Kontrast] gilt in Bodennähe (Rocks.late setzt `pipeline.sceneGain/contrast`, klingt bis 2,5 Radien Höhe aus), `cast` Farbkorrektur, `tintA/tintB` die zwei Bodenarten, `strata` Schichtung je Pixel, `skyTint` Farbe des gespiegelten Horizonts. Wer `cast`/`saturation` ändert: `tools/terrain/color_lo.py <id>` neu laufen lassen (Tabelle LOOK dort), sonst springt die Farbe zwischen Fernkugel und Gelände.
- `g.terrain.sunLit(p)` 0…1 Fernschatten der Berge; `farU` als Uniforms für eigene Materialien (`FARSH_GLSL`). `U.uShine` = Richtung + Anteil des Planetenscheins am Himmelslicht (`skyVis` in `SURF_GLSL`).
- `g.get('rocks')`: `nearest(p, r)` → `{pos, r, top}[]` (ab 0,3 m, Ergebnis wird wiederverwendet), `push(p, v, up, rad)` schiebt Figuren aus Blöcken, `count`, `pending`, `enabled`.
- Kantenglättung wirkt über festem Boden (`pipeline.keepGrain` > 0) nur an Tiefenkanten (zweite Differenz von 1/z) und sehr harten Kontrasten; Texturkörnung bleibt scharf.
- Prüfstand: `tests/lab.html` (nur Kern, Gelände, Geröll), Bildserien mit `tests/terrain_shots.sh <körper> <präfix> "name:lat,lon,höhe,neigung,kurs,sonnenhöhe,sonnenazimut|js"`. Senkrecht nach unten (−89°) aus 1,2 km zeigt Fehler in der Form am schnellsten.

## Last, Stufen, Belichtung
- **Qualitätsstufen:** eine Tabelle in `src/render/quality.ts` (`tier(settings)`): Pixelverhältnis, Bildmaßstab, MSAA, Himmelsschritte, Netztoleranz, Schattengröße und -takt, Reichweite des Gerölls. Neue Regler dort eintragen, nicht `quality === …` streuen.
- **Gelände:** Jede Kachel hat vier Netzstufen (Schritt 1/2/4/8). Der Worker misst ihre Abweichung, gezeichnet wird die gröbste unter `tol` Bildpunkten, im Schatten unter `castTol` Texeln. Beim Laden wird nur gemeinsam mit den Nachbarn verfeinert (keine Stufen mit nackten Schürzen). `nearReady` = Umgebung fertig, `settled(p, r)` = dort endgültige Höhe; Geröll erscheint erst dann.
- **Schatten:** drei Kaskaden, die mittlere alle `mid`, die ferne alle `far` Bilder. Große Netze der Schauplätze teilt `chunkStatic` in Stücke, `thriftyCasters` lässt sie in Kaskaden weg, in denen sie nichts beitragen; dünne Teile mit `markThin(mesh)` melden. Beides läuft in `sites/index.ts` von selbst.
- **Belichtung:** Das Messbild begrenzt helle Flächen (Planet im Fenster) und rechnet `exposureBias` mit ein; `pipeline.protect` übersteuert. Nach `resetExposure` für Bilder mindestens drei Frames warten.
- **Dynamische Auflösung** (`Game.adapt`): zwei Schritte ohne 8 % kürzere Bilder → alte Auflösung zurück, Sperre ab 60 s.
- **Grafikspeicher:** `SiteBase.clear()` gibt Geometrien und Texturen der über `model()` geholten GLBs frei (`Assets.release`), die Bilder bleiben im Hauptspeicher. Darum Bilder geteilter Modelle nie `close()`n. Fehlgeschlagene Ladeversuche warten 2 bis 30 s.
- **Zählen:** `tests/budget.sh ORDNER STUFE ort …` gibt Dreiecke je Durchgang in vier Richtungen und am Schiff aus (höchstens/sonst = Bild mit und ohne ferne Kaskaden).

## Ton (`sound`)
`src/audio/`: `director.ts` (System, hört auf Ereignisse), `score.ts` (Musik als Zustandsautomat), `foley.ts` (was in der Welt klingt), `action.ts` (Schürfer, Bauen, Eis, Blitz, Sturm, Zählrohr, Trägerton; `docs/ACTION.md`), `heart.ts` (Herzschlag), `AudioEngine.ts` (Klanggraph, Laden, Stimmen), `spaces.ts` (errechnete Raumantworten), `manifest.json` (erzeugt).
- **Aufrufe:** `sound.unlock()` aus einer Nutzergeste · `sound.engine.voice(id): Promise<number>` (Sekunden, 0 = fehlt; Verzeichnis `assets/voice/index.json`) · `engine.stopVoice()` · `engine.preloadVoice(ids)` · `engine.define(id, bus, make)` (gerechneter Klang statt Datei, danach wie jeder andere über `play`) · `engine.getVoiceLevel()` · `sound.pulse(voices, level)` · `sound.applySettings(s)`. Eigene Einzelklänge: `sound.engine.play(id, {gain, rate, pan, lowpass, bus})`, Dauerklänge `engine.loop(id, key).set({gain, rate, lowpass})`; Kennungen in `docs/ASSETS.md`.
- **Alles übrige über Ereignisse:** `cue`, `story`, `say:end`, `mode`, `paused`, `settings`, `cruiseEnd`, `step`, `touchdown`, `liftoff`, `bump`, `crash`, `floor`, `hatch`, `gear`, `lights`, `autoland`, `decouple`, `visor`, `receiver`, `interact`, `scan:*`, `scanned`, `objective`, `photo`, `lightning {distance, power}`, `eva:hardland`, `dive:*`. Wer eines davon sendet, muss nichts weiter tun. Gelesen werden `ship.*`, `eva.exertion/o2/jet`, `dive.phase/thrust/vel/anchor`, `cruise.progress`, `plumes.here`, `receiver.level/voices`, `flight.cam`, Anker `fans`, `film`, `schweber`.
- **Neuer Musikeinsatz:** Zeile in `CUES` (score.ts): Stück, Pegel, Öffnung, Stille, Szene, Ebenen, Umgebungspegel `amb`. Ein Einsatz gilt bis zum nächsten Einsatz oder Handlungsschritt.
- **Takt:** 2,4 s = Herzschlag = ein 3/4-Takt bei 75 BPM. `engine.epoch` trägt das Raster, `engine.nextBar()` die nächste Eins. Der sichtbare Schlag (`beatCount` in rhythm.ts) wird über `sync.shift` weich darauf gezogen; ohne Ton läuft er frei.
- **Medien:** `cabin`, `chase_vacuum`, `chase_air`, `suit_vacuum`, `suit_air`, `water`, `menu`. Außenluft (Kategorie `air`) richtet sich nach `ship.pressure`; im Vakuum ist sie stumm. Kategorie `ground` ist der Weg durch Boden und Stiefel; `engine.setContact(0..1)` nimmt ihn beim Springen weg. `action.world(id, pos, gain, reach)` spielt einen Klang an einem wahren Ort auf beiden Wegen, mit Richtung, Dämpfung und Laufzeit in der Luft.
- **Prüfen:** `node tests/audio_check.mjs [szene …] [--out ordner] [--wav] [--voice ordner]` rechnet die echte Regie offline durch und misst Lautheit, Spitzen, Knackser, Stille und den Abstand der Stimme je Zeile. `tests/audio_check.sh` ist dasselbe mit der gemeinsamen Browsersperre. `node tests/score_story.mjs` spielt in 10 s die ganze Handlung mit der echten Regie auf stummer Engine und schreibt den Musikverlauf mit (nach neuen `cue`s laufen lassen). `node tools/audio/test.cjs` prüft jede Datei. Der Entwicklungsserver kennt nur Dateien, die beim Start in `public/` lagen: nach neuen Klängen neu starten.

## Tauchgang unter Europas Eis (`dive`, `src/game/dive.ts`, `src/entities/dive/`)
- **Eigene Welt auf Kameraebene 3** (`LAYER`): solange `g.mode === 'dive'`, sieht die Kamera nur `dive.group`; Gelände, Himmel und fremde Bildstufen ruhen, `late()` setzt Umgebungslicht und Belichtung, `end()` stellt alles zurück. Wer hier etwas zeigen will: Objekt in `dive.group`, `layers.set(3)`, Material mit `waterize(material, {key})` (Absorption, Druckwellen).
- **Koordinaten:** lokal (x, y, z), y = 0 Eisunterseite, −z = Kurs 000. Nach außen (`pos`, `anchor()`, `g.view.pos`) gilt lokal + (0, `RY`, 0), damit `pos.normalize()` wie überall „oben" ist. Weg, Anker, Schlote: `layout.ts`.
- **Ablauf:** `await begin()` (~20 s: Schmelzfahrt folgt der Länge von `m5_04`, Durchbruch, dann steuerbar) · `await end()` (~14 s, zurück aufs Eis an die alte Stelle). `preload()` läuft beim Landen auf Europa von selbst, `unload()` beim Verlassen.
- **Handlung:** `anchor('graze'|'singer'|'nereus'|'shaft')` (der Sänger wandert) · `api.approach()`, `api.procession()`, `api.lightNereus(on)`, `api.reveal()`. Während `story.cine` dreht die Kapsel zum Drehbuchblick und schwebt am Wrack zur Bühne `STAGE`; `m5_reveal/m5_johanna/m5_answer` dämpfen die Lampen.
- **Lesen:** `phase` (`off/descent/water/ascent`), `active`, `depth`, `iceDepth`, `floorDepth`, `ceilDist`, `floorDist`, `vel`, `quat`, `thrust` 0..1, `lamp`, `view` (`inside/chase`), `locked` (Steuerung sperren).
- **Ereignisse:** `dive:begin`, `dive:breakthrough`, `dive:water`, `dive:ping {d}`, `dive:answer {pos}`, `dive:approach`, `dive:procession`, `dive:beacon`, `dive:wave {n}` (Welle je Herzschlag nach `reveal`), `dive:bump {v}`, `dive:end`, `dive:surface`.
- **Kosten** (hoch, 1280×720, mit Schattendurchgang): 60–100 Zeichenaufrufe, 0,34–0,97 Mio. Dreiecke; am teuersten ist der Wendepunkt.
- Prüfstand: `tests/divelab.html` (nur Kern und Tauchszene), Bildserien mit `URL0=http://127.0.0.1:5173/tests/divelab.html tests/multi.sh …`.

## Kormoran (`shipView`, `src/entities/shipView.ts`, `src/entities/ship/`, `src/game/shipSystems.ts`)
Achsen: −Z Bug, +X Steuerbord, +Y oben, Ursprung wie `g.ship.pos`, Teller bei y = −3. Alle Anker in Schiffsachsen; `toWorld(p, out?)` → wahre Position (berücksichtigt das Einfedern `sink`).
- **Handlung:** `power(0..1)` Bordstrom (Zwischenwerte: Selbsttest der Bildschirme; Flutlicht, Beschriftung und Lampen folgen). Stichworte `cockpit_off` / `cockpit_boot` tun dasselbe ohne Aufruf. `capsuleDoors(open)` Klappen der Kapselbucht (2,5 s). `g.ship.hatchTarget` 0/1 fährt Luke und Leiter (5 s).
- **Anker:** `anchors.eye` Augpunkt, `exit` Standplatz vor der Leiter, `ladderBottom/ladderTop`, `hatchLight`, `dock` Kopplungsstutzen, `capsuleBay`. `ext.ports[name]` = alle Leerobjekte aus ship.glb (`eng_main_0..2`, `eng_lift_0..3`, `rcs_*`, `light_*`), `dir` = Austritts-/Lichtrichtung.
- **Kollision:** `ext.collider()` liefert Rumpf, Beine, Teller und Leiter als ein Netz (aus LOD1); `eva.setShipBody()` übernimmt es beim Laden.
- **Lampen (zwei gemeinsame Spotlichter `g.lamps`):** Flug und Reise: beide gehören den Landescheinwerfern (`ship.lights`), Stärke regelt sich nach Bodenabstand. In der Außenansicht auf der Nachtseite (hoch über Grund oder Landelicht aus) beleuchten beide als Rumpfstrahler von den Flossen aus das Schiff; geparkt im Dunkeln fährt auf dem Heck ein Teleskopmast aus, Lampe 1 ist sein Licht (sichtbare Leuchten: `FLOODS`, `MAST` in ship/exterior.ts); im Hauptmenü hellen sie das Titelbild auf. Zu Fuß: `eva` schreibt zuerst (Helm), danach `shipView`: brennt das Schiffslicht und ist das Schiff näher als 90 m, werden die Helmlampen auf Lampe 0 zusammengelegt und Lampe 1 zeigt den Landescheinwerfer. Im Tauchgang und bei `cinematic` fasst `shipView` die Lampen nicht an. Im Dunkeln schaltet das Ausfahren des Fahrwerks die Scheinwerfer ein.
- **Schatten:** `g.shadows.extents[0]`: Cockpit 2,5 m, Außenansicht 12,5 m, zu Fuß 9 m. Die Technik wirft Schatten über LOD1 (nur im Schattendurchgang gezeichnet).
- **Bildstufe `shipfx`** (Ordnung 14, nur aktiv, wenn etwas zu sehen ist): Triebwerks- und Lagedüsenstrahlen, Staub, Eintrittsglut, Lichtkegel in Dunst. `mark` = Landespur (Verdeckung, Tellerabdrücke, Ausblasspur), ein Netz, das den Boden multipliziert. Staub, Glut und Kegel werden in halber Auflösung gezeichnet und tiefenrichtig hochgerechnet, Strahlen und Körner in voller.
- **Selbstleuchtendes im Cockpit** (Anzeigen, Tasten, Flutlicht, Beschriftung) hängt nicht an `refLum`, sondern über `EYE`/`cpA()` in cockpitScreens.ts an der gemessenen Belichtung des vorigen Bildes (`pipeline.exp[0]`): im Bild immer gleich hell. Nach `resetExposure` misst das Cockpit ein Bild lang mit dunklen Anzeigen und stellt dann noch einmal frisch ein.
- **Bordsysteme `systems`** (`ShipSystems`): Tanks, Kabinenluft, Strom, `thrust[3]`/`lift` (träge), `chamber`, `nozzleT`, `hullT` (K). `ship.heatFlux` (W/m², Sutton-Graves) und `ship.hullHeat` (0..1 aus der Wandtemperatur 650…1800 K) kommen aus `flight`.

## Leben und Wetter in den Wolken (`cloudlife`, `src/entities/cloudlife.ts`) und Zeichenebene `CLOUD_LAYER`
- **Durchsichtiges in Wolken:** Die Wolkenstufe legt sich über alles, was keine Tiefe schreibt. Was in Wolken sichtbar bleiben soll (Wesen, Teilchen, Flammen, Glas), kommt mit `g.get('clouds').addOverlay(obj)` auf Ebene 2 (`CLOUD_LAYER` aus `render/clouds.ts`); `removeOverlay(obj)` beim Entladen. Bei aktivem Volumen wird es danach gezeichnet (vormultipliziertes Alpha, gegen die Szenentiefe geprüft), sonst ganz normal. `clouds.overlayZ` = Entfernung (m) für Netze ohne eigene Tiefe. Eigene Lichter brauchen `layers.enable(2)`.
- `clouds.density(p)` darf mit beliebigen Vektoren aufgerufen werden (kein gemeinsamer Zwischenspeicher mehr). Blitze: `clouds.flashes[]`, `clouds.storm` (Häufigkeit), Ereignis `lightning {distance, power}`.
- **Venus:** Schwebfäden laden unter 75 km, Zahl folgt weich `clouds.streakHere` (`cloudlife.threads` 0..1). Scheinbare Strömung ist gedeckelt, damit sie bei Reisetempo sichtbar bleiben. Messziel `schwebfaden` (Logbuch `leben_schwebfaden`), solange `threads > 0,45`.
- **Jupiter:** Szene `jupiter_wolken`, erreichbar über `clouds.scene(id)`: `anchor('schweber')` = Mitte des nächsten großen Tiers (wahre Position, 0…7 km über 1 bar, möglichst hoch), `api.begin()` lädt früh, `api.sync(on)` zieht die Atemzüge in ~6 s in den gemeinsamen Takt, `api.end()`. Setzt sich unter 26 km in freie Luft ~7 km voraus und neu, wenn man sich über 26 km entfernt. Haut gibt bei Berührung nach (Schiff und Tier weichen aus).
- **Wetter:** `gust` 0..1 (Böen aus der Wolkendichte), `stress` 0..1 (Nähe zur Tiefengrenze: Warnung `AUSSENDRUCK`, Zittern). Greift nur additiv in `flight.shake`, `ship.rate`, `ship.vel` ein.
- **Gewitter:** `clouds.flashes[i] {pos, w}`, `clouds.storm` (Häufigkeit), Ereignis `lightning {distance, power}`.
- **Volumen:** Marsch in 1/4 Auflösung (`mittel`; `hoch` 1/3, `niedrig` 1/5), zeitlich auf 1/2 hochgerechnet. Entfernungen stehen dort in 100 m (halbe Genauigkeit endet bei 65504).

## Schauplätze (`sites`, `src/entities/sites/`)
Vollständige Schnittstelle zum Bauen eines Ortes: Kopf von `sites/common.ts`. Ein Ort = eine Datei `<placeId>.ts` mit `export default class … extends SiteBase`; geladen ab 40 km, entladen ab 60 km oder bei Körperwechsel. Achsen lokal: X Ost, Y oben, Z Süd, Ursprung am Boden.
- `g.get('sites').whenReady(id)` → `Site` (dasselbe Objekt über Entladen hinweg), `.site(id)` oder null; `Site.anchor(name)` wahre Position oder null, `.api`, `.origin`, `.quat`. Ereignis `site {id}` nach dem Laden.
- **daedalus:** `landing`, `rack` (Schrankgriff, 1,4 m über Boden), `view`; `openRack()`, `takeCore()`, `state(0|1|2)`. **candor:** `landing`, `overhang`, `biofilm` (Filmmitte an der Rückwand); `react()` 9 s deutlicher Rückzug. **ligeia:** `landing`, `shore` (Uferkante), `film`; `measure(on)`.
- `Pad.add` (world/height.ts): additive Hügel/Gruben in places.ts (`raise`, `hx/hz/rot`, `r0…r1`, `off` [O, N], `front`, `jag`), auch innerhalb des Landekreises.
- `rocks.exclude` (Set aus `{c, r}`, danach `rocks.refresh()`): kein Streugeröll; Schauplätze nehmen `clearRocks(x, z, r)`.
- Höhlenlicht: `tools/sites/bake_occ.mjs` backt Himmels-/Bodensicht eines Felsmodells in ein 3D-Raster (`sites/data/*.bin`), `volume()` gibt es an Boden- und Felsmaterial; `site.indoor` (0…1) dimmt `scene.environmentIntensity` für die Figur.
- Prüfen: `tests/site_shots.sh <ort> <ordner> "name:Ost,Nord,Höhe,Kurs°,Neigung°[,FOV][|js]" …`; im js helfen `await walk(ost, nord, kurs, neigung, lampe, außen)` und `await goTo('anker')`, `window.__res` wird ausgegeben.

## Schauplätze Conamara, Damaskus, Klareis, Verona (`src/entities/sites/`)
- **conamara**: Anker `landing`, `capsule` (auf dem Steg vor der Kuppel), `crack` (am zugefrorenen Riss). `api.openCapsule()` Kuppel hoch und Licht an, `api.capsuleGone(on)` Kapsel fort, Seil im Schacht, unsichtbare Schranke um die Öffnung (immer). Das Lager steht 58 m WESTLICH des Landeplatzes: Jupiter geht hier nie unter und steht dahinter halb unter dem Horizont.
- **damascus**: Anker `landing`, `crack` (Eingang der Rampe), `fans` (Augenhöhe zwischen den ersten großen Fächern, rund 10 m tief). Über dem rauen Grund liegt eine Firnzunge (`Firn`): vom Rand mit 0,33 Steigung zu einer Kanzel vor der Kolonie, dahinter steiler auf den alten Grund; `FANS` setzt die Fächer von Hand (Wand per Strahl gesucht), `EncFan.boxes(min)` liefert Hindernisplatten, damit niemand im Netz steht. Zwei Rückenpaare und ein Graben (places.ts) führen den Tigerstreifen nach Nordosten weiter; `late()` tönt `uAmbSky` in der Nähe bläulich. `api.pulse(stimmen)` lässt Kolonie, Wände und Dampf mit dem Rhythmus aufleuchten (0 = Grundton). Unter der Spalte liegt eine Geländegrube (places.ts); ihr Boden ist tiefer als der des Modells.
- **triton_feld**: Anker `landing` (Ostufer), `klareis`, `klopfer`, `geyser`. Inszenierung: der Weg vom Schiff aufs Eis führt genau auf Neptun und seine Spiegelung zu, die Handlung hält 9 m vor `klareis` an; dort liegt `HELD`, die große Gruppe unter den Füßen (reiffrei über `uClear`), `KOL` setzt die übrigen Kolonien voraus/rechts dieser Blickrichtung. `TriChoir`-Option `spots` = von Hand gesetzte Rosetten. In der Nähe begrenzt der Schauplatz `pipeline.expMax`, damit das dunkle Eis dunkel bleibt. `api.mood('calm'|'silent'|'answer')`, `api.wave()` (eine Lichtfront vom Hörer bis zum Horizont, rund 13 s), `api.knocker(on)`, `api.packKnocker()`. Ereignis `knock` `{pos}` bei jedem Aufschlag. Die Eisfläche (Kreis, 2,1 km) ist ein eigenes undurchsichtiges Material mit Parallaxe-Ebenen; `TriChoir` zeichnet nur die Rosetten darauf (`iceSheet:false`) und gibt über `uniforms`, `CHOIR_GLSL`, `light(...)`, `setFront(...)` Rhythmus und Front an das Eis weiter.
- **verona**: Anker `landing`, `edge`. Absatz über der steilsten Stelle der Klippe (rund 5 km Höhenunterschied im Geländemodell). Das Gelände bricht an der Kante 62 m südwestlich scharf ab (Pad mit `front`); davor steht als Relief die Bruchkante mit Pfeilern und Nischen, hinter dem Absatz die Rückwand mit Schutthalden am Fuß. Uranus steht 72° hoch im Nordosten, also über der Rückwand und nie über dem Abgrund.
- **Eiswände** (Verona, Damaskus) sind Reliefs (`Sheet` in icekit.ts), keine gestapelten Blöcke. In Damaskus folgen sie dem alten Gang (per Strahl abgetastet) mit Rinnen, Simsen und runder Lippe.
- **icekit.ts** (Eisbaukasten): `IceMesh.block/raft` bauen kantiges Eis aus ebenen Vielecken (40–60 Dreiecke je Block), `iceMaterial(T, look)` macht daraus Fasen, Bruchmuster, Risse in Scheintiefe, Salzfuß, Reif und Schichtung (`k`). `raft` liefert den Umriss für Schutt; `brk`/`steps` für hohe Wände. Aufrufer: `solid(mesh, 'ice')` und Schatten setzen. `pit` = Himmelslicht verliert sich unter dem Rand einer Spalte; `shadowRange(mesh, min, max)` = nur in passenden Kaskaden Schatten werfen.
- **Aus der Umlaufbahn:** `tools/geo_rocky/karten_ton.py` tont die Karten von Europa (Lineae), Enceladus (Relief, Tigerstreifen nach `STRIPES`) und Miranda immer vom Stand 1a5cb41 aus. `Plumes.orbitTone()` deckelt über Europa und Enceladus die Belichtung (`pipeline.expMax`) und hellt Enceladus' Polarnacht im Anflug auf. Titans Boden verschwindet in atmosphere.ts oberhalb von 60–160 km im Dunst.
- `Place.sunSide` (1 Ost, -1 West): Himmelsseite der Sonne bei Ankunft, wertet `cruise` aus. `Pad.alb/albR/rag` (nur `add`): Boden verfärben, Kante ausfransen; `Pad.cell`: Kantalupen-Netz statt glatter Stufe. `EncFan.intensity`: Helligkeit des Leuchtens.

## Ergänzungen zum Boden (`SurfaceLook` in terrain.ts)
- `aerial`: Aussehen aus wenigen km Höhe bis in die Umlaufbahn (Hangneigung, Reliefkachel, Kartenkontrast, Hohlräume, Sättigung, Farbausgleich); am Boden ohne Wirkung. `salt`: rostrote Salze in Rissen (Europa).
- Die Bodenmaterialien der Schauplätze ersetzen Textzeilen aus terrain.ts und melden „Geländeshader hat sich geändert“, wenn eine davon fehlt. Nach jeder Änderung an terrain.ts deshalb jeden Schauplatz einmal öffnen.

## Tests im fensterlosen Browser
`tests/playthrough.mjs` bildet die Mausfessel nach. Fensterloses Chrome erzeugt bei echter Fessel ununterbrochen Mausereignisse ohne Bewegung (auch auf einer leeren Seite); beim langsamen Software-Rendern stauen sie sich zu Gigabytes, bis der Tab abstürzt. Chrome mit Fenster tut das nicht. `--mem` protokolliert den Speicher. Die echte Fessel prüft `HEADED=1 xvfb-run node tests/ui-flow.mjs <ordner>`.

## Wegführung (`guide`, `src/game/guide.ts`)
- **Ziel:** liest `story.activeGoal` und liefert `has`, `pos`, `dist`, `kind`. Schiff (`flight.goalV`, `lift`), Kapsel (`dive.swim`) und Anzug (`eva.drive`) rechnen ihr Tempo daraus. Jedes neue Bewegungsziel braucht deshalb `goal()` mit `pos` **und** eine Marke.
- **Automatik (T):** `offer` sagt, was gerade geht (`pilot/land/alt/dive/walk/home`), `toggle()` schaltet. Jede Steuertaste übernimmt.
- **Gespräche:** `radio.hurry` ist wahr, solange die Überspringen-Taste gehalten wird; `ctx.delay` läuft dann zehnmal so schnell.
- **Prüfen:** `node tests/playthrough.mjs --style normal|ruhig|auto|eilig`, danach `node tests/legs.mjs <playlog.json>`: Entfernung, Dauer, Stille und Marke je Strecke.
