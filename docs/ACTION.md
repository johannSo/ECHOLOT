# Vertrag: Kampf, Bauen, Spannung

Was gebaut wird, steht in `docs/PLAN_ACTION.md` (Regeln, Zahlen, Ablauf; Kapitel 7 Technik). Hier: wer was besitzt und wie die Teile zusammenpassen.
Es gelten `docs/ENGINE.md` (Achsen, `world.place`, `late()`, keine neuen Lichter, Emissives mit `g.pipeline.refLum`) und PLAN.md §3. Code dicht wie im Bestand, Kommentare deutsch,
jeder sichtbare Text über `L('deutsch', 'english')` (Prüfung `node tools/i18n.mjs`), Namen: **Schürfer / prospector**, **Horchposten / listening post**, **Horcher / Listener**, **Trichter / horn**, **Messstrahl / scanner beam**.

## Schon vorhanden (Hauptstrang)
- `input.ts`: `held('scan')` gilt auch für die linke Maustaste (nur bei gefangener Maus).
- `scan.ts`: `ScanPoint.beam(dt)` + `fill()` = Gegner. Liegt der Punkt im Strahl und wird gehalten, ruft scan je Bild `beam(dt)`. Nie „erfasst“, kein Logbuch. `label` darf ein Getter sein. `scan.jam()` = Strahl tot bis zum Loslassen (Ereignis `scan:jam`), `scan.fight = true` = nur Gegner anbieten (jedes System setzt es selbst und nimmt es zurück).
- `receiver.ts`: `Source.tone: true` = reiner Trägerton ohne Herzschlag; `receiver.tone`.
- `eva.ts`: `knock(v: Vector3): boolean` (von den Füßen reißen), `footH` (Sohlenhöhe über Boden, 0 am Boden), `o2`.
- `settings.resist`: `'normal' | 'ruhig'`. Bei `ruhig` erscheint alles, aber nichts schadet (kein Sauerstoff-, Proben-, Mastverlust, kein Rückstoß).
- `guide.ts` nörgelt nicht, solange `posts.placing` oder `machines.heat > 0.3`.
- Alle Systeme laufen auch ohne Grafik (Node-Test): Modelle kommen dort nie an, `terrain` ist ein schlichter Hügel. Logik darf nie auf ein Modell warten.
- Spielstand: `story.flags.machines[id]`, `story.flags.posts[id]` (nur JSON). `story.autosave()` nach jedem Treffer, jedem gesetzten Posten.
- Uhr: nur `dt` aus `update(dt)` aufsummieren. `dt === 0` = Pause. Fremde Körper: bei `onRef` umrechnen oder verwerfen.

## Schnittstellen
```ts
// machines.ts  name 'machines'
machines.spawn({ id, body, at: () => Vector3|null /*Wunschpunkt wahr*/, need, fixed?, leash? /*30 m*/, near? /*wacht selbst auf, true = 25 m oder eigene Zahl*/, wait? /*() => boolean: wach, fährt und schlägt aber nicht, solange LOT noch erklärt*/ }): Machine  // gleiche id = dieselbe Maschine; stellt hits/off/Lage aus flags her
machines.get(id) · machines.remove(id) · machines.wake(id) · machines.sleep(id) · machines.heat /*0..1 Musik*/ · machines.active: Machine|null · machines.dodge: boolean /*jetzt abspringen (Bot, Tests)*/
Hinweis `machine`: erst „Bereit zum Springen“ (ohne Taste), dann „Jetzt springen“ (Taste, orange, `hot`); solange er steht, schweigt der Hinweis `scan`. Marke `schuerfer_ziel` (Art `gauge`): Ring am Trichter = Fortschritt des Strahls, Rauten = Treffer. Schlafende Maschinen haben den Scanpunkt `schuerfer_ruht_<id>`
Machine: id, pos (wahrer Fußpunkt), horn(): Vector3, hits, need, off, awake, phase: 'schlaf'|'fahrt'|'anker'|'schlag'|'horcht'|'aus', open: boolean /*Strahl zählt*/, placed: boolean /*steht im Gelände; vorher ist pos nur der Wunschpunkt*/, hint: string /*Satz zur Phase für die Zielzeile, übersetzt*/, battery: boolean /*false setzen = Batterie entnommen, wird gespeichert*/
Ereignis 'machine' { id, kind: 'wake'|'drive'|'anchor'|'blow'|'ring'|'listen'|'close'|'hit'|'jam'|'struck'|'off', n?, pos }
// posts.ts  name 'posts'
posts.place({ id, body, kind: 'antenne'|'posten'|'mast', best: () => Vector3|null, accept?, src?: {voices, tone?} }): Placing   // eine zur Zeit
posts.placing: Placing|null;  Placing: { id, kind, done, level /*0..1 Empfang*/, word: string|null /*Grund, warum es hier nicht geht*/, close /*zu nah am Schiff: keine Vorschau, der Grund steht in der Horcher-Anzeige*/, pos /*Vorschau, wahr*/, cancel() }
posts.spot(center: Vector3, seed?: number, near=15, far=35): Vector3|null  // guter Platz: flach, frei, nicht am Schiff, nicht in Methan
posts.has(id) · posts.at(id): Vector3|null · posts.count · posts.total /*11*/ · posts.grant(id) /*alter Spielstand*/ · posts.take(id)
posts.sending: string|null /*eigener Posten im Umkreis von 40 m läuft: Satz für die Horcher-Anzeige statt „nur Rauschen“*/
Ereignis 'post' { id, kind: 'start'|'placed'|'taken'|'moved' /*Schiff ist darauf gelandet, dazu from*/, pos }. Quelle und Kabel (carry), Anker und Seile (storm) ziehen bei 'moved' mit um.  Aufstellen läuft über interact-Kennung `post_place` (F 1,2 s), Zurücknehmen `post_take` (nur freies Erkunden)
posts.offer(body): Placing|null /*freies Erkunden: Auftrag, Marke `post_frei`; läuft von selbst bei `eva:exit` nach dem Ende, Einsteigen verwirft*/ · posts.tilt(id, q: Quaternion|null, lift?) /*Zusatzdrehung um den Fuß, wahre Achsen, und Anheben in m (fallender Mast kippt über den Tellerrand)*/. Titan bekommt auch im freien Erkunden den Mast, der Mond die Antenne; Seile hat nur ein Mast
place() mit schon vorhandener Kennung liefert sofort done = true, ohne Ereignis. spot() und at() geben einen Vektor zurück, der posts gehört (nicht ändern); spot() merkt sich das Ergebnis, `best: () => posts.spot(mitte, 3)` je Bild ist richtig so und weicht einem umgesetzten Schiff aus.
Annahme: Abstand des besten Platzes zur Strecke Spieler–Vorschau ≤ accept (4 m). Am ausgesuchten Platz gilt nie „zu steil“. Gründe: Zu leise, Zu steil, Zu uneben, Im Weg, Kein Himmel, Zu nah am Schiff, Im Methan. Spielstand { body, lat, lon, h, y?, k }; grant() ohne Ort, der Platz findet sich beim nächsten Besuch.
// ice.ts  name 'ice'
ice.begin({ center: () => Vector3|null }) · ice.end() · ice.state: 'aus'|'läuft'|'pause'|'fertig' · ice.sample 0..1 · ice.target: Vector3|null /*dringendstes Stück*/ · ice.heat
ice.hint /*Tastenzeile für den Auftrag, ändert sich mit T*/ · ice.t /*s ohne Pausen*/ · ice.hits · ice.auto /*T: Automatik zielt, R bleibt Handarbeit*/.  Zielmarke (`ice`) setzt ice.ts selbst; Etappenwechsel (`story`) beendet
ice.label, ice.note /*„Eisprobe 64 %“ und zweite Zeile „Treffer, 10 % verloren“*/ · ice.sight(from, dir) /*Strahlachse: im Cockpit der Blick, außen die Nase*/ · ice.ring(out): r /*Zielring auf der Achse, 0 = kein Gefecht*/ · ice.held /*Stück im Strahl*/ · ice.tail /*es kommt nichts mehr, der Fänger füllt doppelt so schnell*/ · ice.assist() /*T bzw. Steuerkreuz rechts, ruft guide.ts*/.  Zielring, Rissring und Probe zeichnet hud.ts; Landeziel und Himmelskörper sind währenddessen aus (markers.ts)
flight.cap /*Höchsttempo in m/s, Umschalt hebt es auf; ice.ts setzt 180, sonst Infinity*/ · input.take(aktion) /*Druck für dieses Bild verbraucht*/ · ScanPoint.miss() /*eigene Strahlachse: Ablage durch Strahlbreite, > 1 = daneben*/ · warm(g, ...objekte), warmMaterial, warmPass aus render/warm.ts /*Programme vorab übersetzen: Schürfer beim Aufstellen, Sturm bei der Ankunft auf Titan, Blitz bei jolts.arm()*/
Ereignis 'ice' { kind: 'wave'|'spawn'|'crack'|'break'|'hit'|'done', big?, pos?, n? /*Welle 1 bis 3*/, calm? /*Treffer bei ruhig*/, sample? /*done*/ }
// jolts.ts  name 'jolts' (Jupiter): jolts.arm() scharf stellen, jolts.disarm(); jolts.count.  Ereignis 'jolt' { n } zugleich mit 'lightning' { distance ~1 km, power: 1, near: true } (bolt_near hängt an 'jolt', den fernen Donner dann weglassen).  jolts.geiger = Klicks je Sekunde auf Europa zu Fuß (außen ~5, an Bord und Kapsel ~0,1, sonst 0)
// storm.ts  name 'storm' (Titan)
storm.begin({ mast: Vector3, seconds?: 40 }) · storm.anchors: Vector3[] /*3, 12 m um den Mast*/ · storm.set(i) /*Anker sitzt*/ · storm.raise() /*Mast wieder auf*/ · storm.end()
storm.phase: 'aus'|'zieht auf'|'da'|'vorbei' · storm.left /*s*/ · storm.fallen · storm.loose: number|null · storm.heat
storm.done /*vorbei, Mast steht, kein loser Anker*/ · storm.fixed: boolean[3] /*sitzt*/ · storm.gust /*0..1 Wind am Mast*/ · storm.dir /*Windrichtung, vom Meer zum Land*/ · begin({ …, post?: 'titan' }) Kennung des Postens
Ereignis 'storm' { kind: 'start'|'anchor'|'creak'|'front'|'fall'|'impact' /*schlägt auf, ~4 s nach 'fall'*/|'raise'|'over' /*Wind durch, auch wenn der Mast liegt*/, n? }
Ablauf: F auf Anker i → `set(i)` (nur solange `!fixed[i] && !fallen`). Fehlt 3,4 s nach Ankunft der Front noch einer, fällt der Mast (einmal). F 2 s am Mast bei `fallen` → `raise()` (die übrigen Anker greifen dabei), dann `set(loose)`. Etappe fertig bei `done`; bei `ruhig` ist das auch ohne Anker so. Uhr läuft nur in `eva`. Sitzen alle drei Anker früher, eilt sie voraus: die Front ist 5 bis 9 s nach dem dritten da. Verlässt das Schiff Titan (`phase` wird 'aus') oder landet es auf dem Mast, beginnt der Sturm am Mast von vorn.
Laden mitten im Sturm: Mast steht im Spielstand (`posts.has('titan')`), also `begin({ mast: posts.at('titan') })` erneut rufen: 40 s von vorn, gleiche Ankerplätze (`flags.storm`). Am Ende der Etappe `end()`: Sturm klingt aus, Mast, Anker und Seile bleiben für immer stehen.
```

Handlung (`ctx.ts`): 
```ts
c.fight(pid, machine, { text?, label?, optional?: () => boolean /*true = Etappe geht ohne Sieg weiter*/ }): Promise<boolean>  // wechselt zwischen zwei festen Zielobjekten: `scan` r 8 auf den Trichter, solange er offen ist, sonst `walk` r 5 zur Maschine
c.placeByEar(pid, { id, body, kind, best, src?, text, label, hint? }): Promise<Vector3>  // legt posts.place an, Horcher an, Ziel `walk` auf den besten Platz, endet mit 'post' placed
```
Dazu in `ctx.ts`/`story.ts`:
```ts
c.prop(knoten, pos, { heading?, lie?, up?, clear? }): { hide() }  // Einzelteil aus horchposten.glb liegt da, bis hide() oder Etappenende
c.dark(fn)  // teure Suche (posts.spot) im schwarzen Bild des Ausstiegs, draußen sofort
c.aboard(text?, hint?)  // hint() geht vor (Maschine am Rückweg)
Goal.close: true  // T führt bis ganz ans Ziel statt bis auf 12 m
Stage.built: 'moon'|'mars'|'titan'  // Etappe stellt diesen Posten auf; Spielstände dahinter bekommen ihn geschenkt
story.carry (`story/carry.ts`): take('quelle'|'antenne'|'batterie', id?) in die linke Hand, drop() Hand leer, stand(id, teil, pos, blickAuf?, posten?) stellt es dauerhaft ab (`flags.props`), mit `posten` liegt ein Kabel bis zu dessen Fuß, has/at/remove(id). Ereignis 'prop' {kind:'take'|'set', n, id?, pos?}
story.roam (`story/free.ts`): nach dem Ende Sätze free_b1/free_b2, Schürfer 'callisto' und 'ganymede' 72 bis 78 m neben dem gelandeten Schiff; ein in der Handlung stehen gelassener (Mond) bekommt dort Marke, Auftrag und Hinweis; vorher nichts
schuerfer(g, id, at?, abweichung?)  // src/story/schuerfer.ts: Tabelle aller Maschinen (id = Körper); nach dem Laden stehen gespeicherte von selbst wieder da
```
`placeByEar` schaltet den Horcher ein (Spieler drückt N), T geht bis zum besten Platz, nach 45 s Suche erscheint dort eine Marke; steht der Posten schon, kommt es sofort zurück. Beim Kampf ist `goal.id` die Kennung der Maschine.
Der Prüfspieler: `brave: true` (storysim `--brave`) nimmt auch die Maschine auf dem Mond an; Stil `ruhig` setzt `settings.resist = 'ruhig'` und springt nie. Etappen neu: `m3/schuerfer`, `m3/posten`.
Der Prüfspieler (`autoplay.ts`) springt, wenn `machines.dodge` wahr wird, stellt mit F auf, sobald `posts.placing.word === null` und das Ziel erreicht ist, und zielt im Eiskampf auf `ice.target`.

## Modelle (`tools/props/build_schuerfer.py`, `build_posten.py` → `public/assets/props/`)
glTF, Meter, Y oben, **vorn = −Z**, Ursprung am Boden, eigene Knoten für alles, was sich bewegt.
- `schuerfer.glb` (≤ 8.000 Dreiecke, 1,7 m hoch): `rumpf`; `rad_L1..L3`, `rad_R1..R3` (drehen um lokales X); `hammer` (fährt lokal −Y bis 0,35 m); `fuss_1..4` (fahren −Y bis 0,18 m); `trichter` (dreht um Y), darin `blatt_0..5` (Drehung um lokales X: 0 = zu, +70° = offen); `lampe` (eigenes Material `lampe`, Emissive setzt das Spiel); leere Knoten `a_horn` (Mitte der offenen Trichtermündung), `a_schlag` (Aufschlagpunkt), `a_lampe`.
  Aufbau: `rumpf` trägt `hammer`, `trichter`, `lampe`, `batterie` (abnehmbar, gleiches Teil wie unten), `a_schlag`, `a_lampe`; Räder und Füße hängen daneben an der Wurzel (der Rumpf darf also allein ruckeln). `blatt_i` sitzt in `halter_i`: einfach `rotation.x = 70°` setzen, die Ruhelage ist überall 0. Aufschrift: Firma NORDKOLK (erfunden), Nummer S-117.
- `horchposten.glb`, Wurzelknoten je einzeln verwendbar, jeder steht mit Fuß auf y = 0: `posten` (Dreibein, Batteriekasten, Antenne, ~2,2 m), `antenne` (umgefallene Antenne vom Mond, passend zu `dipole_antenna.glb`, ~2 m), `mast` (schlanker Gittermast 5,5 m, `a_spitze` für Abspannseile), `quelle` (Stromquelle, Kasten mit Kühlrippen ~0,7 m), `anker` (Erdanker mit Öse, 0,4 m), `batterie` (Schürfer-Batterie, tragbar). Zusätzlich `led` im `posten` (Material `led`, Emissive setzt das Spiel), `a_seil_0..2` am `mast` (Ösen auf 4,4 m für die drei Abspannseile), `a_oese` am `anker`.

## Töne (`src/audio/`, Kennungen im Manifest)
`schuerfer_drive_loop, schuerfer_anchor, schuerfer_blow, schuerfer_ring, schuerfer_open, schuerfer_close, schuerfer_hit, schuerfer_off, beam_hit_loop, beam_jam, knock_suit, post_set, post_take, carrier_loop, geiger, ice_shatter, ice_hull, bolt_near, gust_loop, mast_creak, mast_fall, mast_hit, anchor_set, beam_confirm`. Alles hängt an den Ereignissen oben; die Systeme rufen selbst keinen Ton. Auf dem Mond trägt nur der Boden (dumpf, durch die Stiefel), im Sprung (`eva.footH` > 3 cm) ist er stumm. Verdrahtung und Ortung in `src/audio/action.ts`; ferne Schläge für die Handlung: `g.get('sound').action.knocks(pos?, gain?)` (drei Schläge durch den Fels, auch ohne Maschine).

## Besitz
| Teil | Dateien |
|---|---|
| Modelle | `tools/props/build_schuerfer.py`, `build_posten.py`, `public/assets/props/{schuerfer,horchposten}.glb` |
| Ton | `tools/audio/*`, `public/assets/audio/*`, `src/audio/*` |
| Schürfer | `src/game/machines.ts`, `src/render/ring.ts` u. ä., `tests/action_machines.ts` |
| Posten | `src/game/posts.ts`, `src/ui/map.ts` (Anzeige), `tests/action_posts.ts` |
| Eis, Blitz | `src/game/ice.ts`, `src/game/jolts.ts`, `tests/action_ice.ts` |
| Sturm | `src/game/storm.ts`, `src/entities/sites/ligeia.ts`, `tests/action_storm.ts` |
| Handlung | `src/story/*` (ohne `lines.json`-Texte), `tests/storysim.*`, `tests/action_story.ts` |
Fremde Datei nötig? Kleinste Änderung selbst machen und im Bericht nennen.

## Prüfen
- `node tests/action.mjs <name>` baut `tests/action_<name>.ts` und führt es in Node aus (Sekunden). Vorlage und Hilfen: `tests/action_kit.ts`.
- Browser: `tests/shot.sh`, `tests/eva-play.sh` (Sperre für zwei Browser). Entwicklungsserver läuft auf 5173. Jeder Befehl höchstens eine Minute, sonst teilen oder in den Hintergrund. Es gibt keine Grafikkarte: Bildrate ist kein Maß, Dreiecke und Aufrufe (`tests/budget.sh`) schon.
- `npx tsc --noEmit`, `node tools/i18n.mjs`, `node tests/storysim.mjs --suite` bleiben sauber.
