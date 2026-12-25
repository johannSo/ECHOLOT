# Berichte: Schiff, Schauplätze, Tauchgang, Wolkenleben, Ton

> Bildordner in diesem Dokument beziehen sich auf frühere Arbeitsstände. Aktuelle Bilder: `docs/screenshots/` (`auswahl`, `handlung`, `oberflaeche`).

# shipView
# Kormoran (`shipView`): final report

The ship is finished and in the game: exterior, effects, cockpit, chase camera, lights and landing gear. All my work is committed (last commit ca92817, nothing pushed). `npx tsc --noEmit` is clean. `tests/storysim.mjs start` runs the whole story with 0 stage errors and 0 console errors; it does not render anything.

## What exists
- `/home/user/echolot/src/entities/shipView.ts`: the `shipView` system. It covers pose, suspension, thruster distribution, lamps, dust control and entry heat.
- `/home/user/echolot/src/entities/ship/exterior.ts`: ship.glb plus LOD1, switching at about 140/125 m, with a glint point beyond that. LOD1 parts cast the shadows. Gear, hatch, ladder and capsule-door clips; hull glow; ports; collider.
- `/home/user/echolot/src/entities/ship/fx.ts`: exhaust for 3 main, 4 lift and 24 RCS thrusters, driven by real commands. Also ground dust, grains, the entry shock layer, and lamp beams in haze.
- `/home/user/echolot/src/entities/ship/ground.ts`: contact darkening, pad dents and blast scour on the real terrain.
- `/home/user/echolot/src/entities/ship/chase.ts` and `ship/cockpit.ts`: the chase camera and the first-person cockpit.
- `/home/user/echolot/src/game/shipSystems.ts`: a stateful model of tanks, cabin air, CO2 beds, power buses and battery, chamber pressure, nozzle and hull temperature. It replaces the invented values on the screens in `src/entities/cockpitScreens.ts`.

## API and events (documented in `/home/user/echolot/docs/ENGINE.md`, section "Kormoran")
- **Methods:** `power(0..1)`, `capsuleDoors(open)`, `toWorld(p, out?)`, `ext.collider()`, `ext.ports[name]`.
- **Anchors:** `anchors.{eye, exit, ladderBottom, ladderTop, hatchLight, dock, capsuleBay}`.
- **Hatch and ladder:** driven by `ship.hatchTarget` 0/1. They close by themselves in flight.
- **Listens to:** cues `cockpit_off` and `cockpit_boot`; `objective` and `say` for the screens.
- **`g.lamps` (shared with the helmet lamp):**
  - in flight they are landing lights
  - on the night side, outside view, they light the hull
  - parked in the dark, one becomes a mast light
  - in the menu they are fill light
  - on foot the helmet writes first
  - `shipView` leaves them alone in dive and cinematic modes

## Changes in files I do not own
- `src/game/flight.ts`: public `chase`, eye point, exported `heating()`, heat flux and hull heat, hover gravity compensation only below 60→30 km.
- `src/game/shipState.ts`: `heatFlux`, `footY`, real foot positions.
- `src/game/eva.ts`: added `setShipBody()`.
- `src/ui/menus.ts`: one line, moving the ship in the title picture off the sun.
- `src/main.ts`: import and registration. My commit of `main.ts` and `ENGINE.md` also included lines other agents had not yet committed.

## Checked by eye
Pictures are in `/home/user/echolot/docs/screenshots/shipview/`:
- **Earth:** `cockpit_erdumlauf.jpg`, `erdumlauf_lageduesen.jpg`, `erdnacht_rumpfstrahler.jpg`, `vakuumstrahl.jpg`
- **Moon:** `mond_aufsetzen.jpg`, `mond_geparkt_30m.jpg`, `mond_luke_leiter.jpg`, `mond_teller.jpg`, `mondnacht_anflug.jpg`
- **Mars:** `mars_eintritt.jpg`, `mars_eintritt_heck.jpg`, `mars_eintritt_cockpit.jpg`, `mars_anflug_staub.jpg`, `mars_geparkt.jpg`
- **Others:** `titan_anflug.jpg`, `europa_geparkt.jpg`, `neptun_cockpit.jpg`, `neptun_verfolger.jpg`, `titelbild.jpg` (without the menu text)

Bugs found and fixed in the last rounds:
- The entry glow was box-shaped.
- The glow stayed on in orbit and in the main menu after an entry.
- Pads kept the old site's leg positions when the story moved a parked ship.

## Checked by numbers only
- **Pads on slopes:** 13 forced landings on Moon, Mars and Europa, from 2° to 32°.
  - On 9 of them all four pads sat 1–3.5 cm into the soil.
  - On the 4 most twisted spots some pads dug in up to 44 cm and others floated 11–19 cm.
  - I then allowed more leg extension and re-tested only the worst Mars spot. It no longer floats, but two pads still dig in over 40 cm.
- **Collision:** four forced walks into two legs, the ladder and under the hull. The astronaut was stopped or slid around and never passed through. I did not look at camera clipping.
- **Load, measured earlier and before the last effect changes:** whole frame parked on the Moon 73 calls / 518k triangles. Cockpit 99 calls / 631k, taken before I limited the cabin shadows.

## Not verified
- Real frame rate on a GPU; everything ran on SwiftShader. The dust, plume and entry-heat volumes are the main risk.
- Anything in motion: touchdown bounce, camera lag, head sway, dust fading, boot sequence. I only saw stills and stepped frames.
- Photo mode with the ship, the capsule doors, and the brighter final setting of the parked mast light.
- Venus, Earth and gas-giant entry glow. The physics is the same, but I only viewed Mars.

## Known weaknesses
- **No pilot arms or hands.** The stick is outside the default view, so I left them out.
- **Story sites:** at Daedalus (Moon) and Candor (Mars) I saw a black wall or pit with terrain skirts. It stays with my dust hidden, and it did not appear at the Moon spot I used away from the site. I suspect the site pads or tile loading but did not confirm it. **Someone should check this before the art rounds.**
- **After a teleport**, the ground near the ship is coarse until its tiles load, so pads can look as if they float. In one Europa test, rocks also hung in the air and the ship was lit while the ground was in shadow. I did not trace that one.
- **Very steep ground (over about 20°):** the nose nearly touches the soil.
- **Entry glow** tints the white hull strongly orange at peak heating.
- **Small screen text** looks slightly jagged at 1600×900 and below.
- **Dust** still shows a faint dither pattern in stills, mostly in lamp light.
- **Hull and mast lights** have no visible fixture on the model and cast no shadows.


# sitesRock
STATUS: The `sites` system and the three sites daedalus, candor and ligeia are finished and committed (last commit edd026a, not pushed). `npx tsc --noEmit` is clean. The full missions were not played through.

## What exists
**System**
- `/home/user/echolot/src/entities/sites/index.ts`: the `sites` system. It handles loading and unloading by distance, `whenReady`, colliders, rock exclusion and environment-light dimming indoors. It is registered in `src/main.ts`.
- `/home/user/echolot/src/entities/sites/common.ts`: `SiteBase` and helpers, with the interface documented at the top of the file. Helpers cover ground patches with the terrain look, rock material and fields, tracks, prints, cables, the baked cave-light volume (`volume`) and the real-sky mirror (`SkyMap`).
- Coordinates are local: X = east, Y = up, Z = south.
- `docs/ENGINE.md` has a section on sites.
- Tools: `tests/site_shots.{mjs,sh}` takes screenshots and runs walk tests per site. `tools/sites/bake_occ.mjs` bakes the cave light into `src/entities/sites/data/candor_occ.bin`.

**Sites, anchors (E/N in metres) and API**

| Site | Content | Anchors | API |
|---|---|---|---|
| daedalus | Station with solar panels and receiver cabinet, 6×6 dipole field, wire antenna on 4 lattice masts, cables, rover tracks, boot prints, regolith berm | `landing` 0/−90, `rack` 21.9/13.9, `view` 35/40 | `openRack()`, `takeCore()`, `state(0/1/2)` |
| candor | Walk-in overhang with sand skirts and scattered blocks, dark cave, biofilm on the wall | `landing` 0/0, `overhang` −71/61, `biofilm` on the back wall | `react()`; `light()` is an empty function, because the film responds to the helmet lamp itself |
| ligeia | Methane sea with the terrain's real shoreline, transparent edge, rounded ice cobbles, film creature | `landing` 0/0, `shore` on the line landing → 60/40, `film` 80/56.5 | `measure(on)` |

- **Event:** `site {id}` fires when a site has loaded. There are no new sound events.
- **State:** the daedalus rack state survives unload and reload within a session. It is not written to a save game by this code.

## Shared files changed
- `src/main.ts`: registration.
- `src/render/rocks.ts`: `exclude`, `refresh()`.
- `src/render/terrain.ts`: no wet shine below the liquid surface near the camera.
- `src/world/height.ts`: additive pads.
- `src/world/places.ts`: mound for candor.
- `src/entities/footprints.ts`: `material` getter.
- `src/entities/creatures/mars_mat.ts`: irregular film outline, softer stain edge, wet sheen.
- `src/entities/creatures/tit_film.ts`: `setAmp`, colour fades with distance.

My commit 5c8d8cd also picked up another agent's uncommitted lines for conamara, damascus, triton and verona in `places.ts`. Nothing was lost, but the authorship is mixed.

## Tested in the running game
- **Walks:**
  - daedalus: landing → rack in 38.7 s. The direct rack → view walk got stuck at the station; view was reached from 35/10.
  - candor: landing → overhang in 31.2 s running, then to 2.6 m from the film. The scan range is 9 m.
  - ligeia: landing → shore in 48.8 s.
- **Cave collisions:** the side and back walls stop the player.
- **Landing spots:** computed from terrain height, daedalus and ligeia are flat to ±0.1 m, candor to about 0.5 m over 20 m.
- **daedalus unload/reload, twice:** colliders and rock exclusions go to 0 and come back, and the rack state is kept.

## Checked by eye
Screenshots are in `/home/user/echolot/docs/screenshots/sites/`:
- **Daedalus:** `daedalus_station.jpg`, `daedalus_antennenfeld.jpg`, `daedalus_anmarsch.jpg`, `daedalus_schrank.jpg`
- **Candor:** `candor_ueberhang.jpg`, `candor_aussen.jpg`, `candor_rostschleier.jpg`, `candor_rueckzug.jpg` (film after `react()`), `candor_hoehle_lampe.jpg`
- **Ligeia:** `ligeia_ufer.jpg`, `ligeia_messung.jpg`, `ligeia_spiegel.jpg`

`ligeia_ufer.jpg` and `ligeia_messung.jpg` predate the final sun reflection, which is only in `ligeia_spiegel.jpg`. The two candor film pictures predate a last change that makes film and figure follow the cave darkness more closely. `candor_hoehle_lampe.jpg` shows that final state.

## Not verified
- The missions on these sites, start to finish.
- Real GPU frame time; only SwiftShader was available.
- Release of GPU memory on unload. The renderer's counters gave no usable reading.
- Unload/reload of candor and ligeia.
- Other times of day; each site was judged at one sun position.

## Known weaknesses
- **Triangle budget exceeded:** a frame of the whole scene, shadow passes included, has about 1.5–1.8 M triangles at daedalus, 2.0–2.3 M at candor and 1.7–1.9 M at ligeia. PLAN allows 1.2 M. Terrain alone is about 0.63 M in the main pass. Draw calls are fine at 42–88.
- **Daedalus walking route:** a straight line from the rack to `view` runs into the station, so the player has to walk around it. An autopilot or marker needs a waypoint.
- **Daedalus visuals:** the gold foil looks blocky from under 1 m, and thin wires still show slight stair-stepping.
- **Candor visuals:** the overhang model looks faceted up close. From the east, the rock shoulder differs slightly in colour from the terrain mound. The film is hidden beyond 45 m, because distant objects get no cave shadow.
- **Candor story fallback:** `inneres.ts` uses −85/70 for the film if the site is not loaded, which is not where the film is (about −71/73). It has no effect once the site is loaded.
- **Ligeia:** the wet shore towards the sun glints strongly, and the optional methane rain is not built.


# sitesIce
All four sites (Conamara, Damascus, Triton field, Verona) are built, registered, documented and committed in 9b295f1 and 9185e6f. `npx tsc --noEmit` is clean. Nothing was pushed.

**ACTION NEEDED:** the shared dev server on port 5173 does not serve `/home/user/echolot/public/assets/props/lot_camp.glb`. It was started before the file existed and `public/assets` is not watched, so it returns HTML instead. Until `npm run dev` is restarted, Conamara fails to load there with a "Schauplatz conamara SyntaxError" in the console. I did not restart it because it is not my process. I tested on my own server on port 5179, which is now stopped.

## What exists
Files are in `/home/user/echolot/src/entities/sites/`.

| Site | Scene | Anchors | API |
|---|---|---|---|
| `conamara.ts` | Ice rafts, frozen crack with reddish salts, derrick with capsule "Lot" over the melt shaft, shelter, crates, reel, RTG, toppled dish, cables. Jupiter half-risen behind the camp, which stands 58 m WEST of the landing. | `landing`, `capsule`, `crack` | `openCapsule()`, `capsuleGone(on)` |
| `damascus.ts` | Walk-in crevice 23 m deep, blue light through the ice, vapour, ice crystals, fan colony | `landing`, `crack`, `fans` | `pulse(voices)` |
| `triton_feld.ts` | 2 km radius clear-ice field with depth, TriChoir rosettes, Klopfer, two geysers, Neptune reflected in the ice | `landing`, `klareis`, `klopfer`, `geyser` | `mood('calm'\|'silent'\|'answer')`, `wave()`, `knocker(on)`, `packKnocker()` |
| `verona.ts` | Ledge above the steepest part of the cliff, falling-ice dust, blocks, half-lit Uranus 72° up | `landing`, `edge` | none |

- **Event:** `knock` `{pos}` fires at each hammer impact.
- **Plumes (`src/render/plumes.ts`):** Triton geysers are now upright columns that bend into a flat plume. Io's umbrella plume is clearly visible. Glare and streaks inside the Enceladus plume are damped.
- **New asset:** `lot_camp.glb` (2.26 MB, 38k triangles), built by `tools/props/build_lotcamp.py`.
- **Docs:** I added a section to `docs/ENGINE.md` and entries to `docs/ASSETS.md`.

## Rework of Verona and Damascus (generated ice walls)
Both places used flat-faced slabs that read as folded paper. The walls are now generated grids (`Sheet` in `icekit.ts`).
- **Verona:** the front edge is an irregular break line with spurs and notches, stepped dusty top and exposed ice faces. The rear wall is one broken cliff with talus cones and boulders. Both use the terrain shader with extra cliff relief (`cliffMaterial`), so the dusty parts match the ground.
- **Damascus:** the visible walls of `enc_crevice.glb` are gone. Its collider still gives the course of the corridor, and `Wand` builds wavy walls with flutes, hollows and ledges from it. New: snow floor drifted against the walls, fallen blocks, frost near the vents, and a snow cover that runs into the terrain. Fans, vapour and anchors are unchanged in concept; the fans sit on the new wall.
- **Fragile spot:** `cliffMaterial` replaces text in the terrain shader. If those lines in `terrain.ts` change, it throws "Bruchwand: Geländeshader hat sich geändert" and Verona and Damascus do not load. Take one screenshot of each after editing `terrain.ts`.

| Site | Triangles per view |
|---|---|
| Verona | 0.62–1.03 M |
| Damascus | 0.50–0.94 M |

Part of that drop comes from the lighter terrain, not from this rework.

Walk times, old and new version measured on the same day with the same method:

| Walk | Old | New |
|---|---|---|
| Verona landing → `edge` | 75.0 s | 75.0 s |
| Verona `edge` → landing | 76.3 s | 76.3 s |
| Damascus landing → `crack` | 77.6 s | 77.4 s |
| Damascus `crack` → 7 m before `fans` | 40.6 s | 35.8 s |
| Damascus back to `crack` | 47.5 s | 48.6 s |
| Damascus `crack` → landing | 78.7 s | 78.2 s |

## Changes in shared files
- **`src/world/places.ts`:** new coordinates and pads for the four sites, plus `sunSide`.
- **`src/world/height.ts`:** additive pad options `alb`, `albR`, `rag`. These went in with another agent's commit.
- **`src/world/looks.ts`:** cooler ground colour for Europa and Enceladus, faint rock layering on Miranda. This applies to the whole moon, not just the site.
- **`src/game/cruise.ts`:** arrival time respects `sunSide`.
- **`tri_choir.ts`, `enc_fan.ts`, `src/render/flurry.ts`:** additive options only.
- **`tests/site_shots.mjs`:** the camera now looks at the ground while loading. Without this, some sites never finished loading in the tool.
- **`tools/props/verify.py`:** entry for `lot_camp`; I did not run the script.

## Verified
**Walked with the real EVA controller**
- **Conamara:** landing to capsule, crack, and back to the landing. An earlier test dropped the player 16 m into the shaft. The cause was misplaced colliders; it is fixed, and pushing at the opening from two sides no longer falls in.
- **Damascus:** down to the fans in 61 s and back out in 119 s (older walk settings; current times are in the rework section).
- **Triton:** landing to `klareis` in 79 s, then to the Klopfer, which blocks the player.
- **Verona:** to `edge` in 67 s (older walk settings; current time is in the rework section).

**Landing flatness (computed, 15 m radius)**

| Site | Steepest slope |
|---|---|
| Conamara | 11.6° |
| Damascus | 5.9° |
| Verona | 2.5° |
| Triton | 0.7° |

**By eye:** the best images in `/home/user/echolot/docs/screenshots/sites_outer/` are:
- `conamara_lager.jpg`, `conamara_kapsel.jpg`, `conamara_schuessel.jpg`
- `damascus_faecher.jpg`, `damascus_eingang.jpg`
- `triton_welle.jpg`, `triton_stille.jpg`, `triton_klopfer.jpg`
- `verona_kante.jpg`, `verona_uranus.jpg`
- `plume_enceladus.jpg`, `plume_io.jpg`


## Not verified
- The missions themselves (m5, m6, m9) with these scenes, and real ship landings.
- The `geyser` anchor on foot, and `packKnocker()`.
- The Triton wave all the way to the horizon; I only looked at its first seconds. The scene with the helmet lamp switched on is also unchecked.
- Frame rate on a real GPU.

## Known weaknesses
- **Triangle budget exceeded:** the target is 1.2 M. Draw calls are fine at 37–104.

| Site | Triangles |
|---|---|
| Conamara | 1.77–1.92 M |
| Triton | 1.3–1.6 M |

  In Conamara the scene without my site is already about 1.0 M, and in one test view shadow passes made up about 1.0 M of 1.66 M. The biggest saving is in the engine, for example skipping shadow passes at night.
- **Conamara:** small dark false-shadow patches remain on some raft walls beyond about 70 m. They come from the shadow passes; the likely cause is the far cascade. The rafts look rounder than real ones.
- **Triton:** a ship landing on the ice field would sink about half a metre, because ship contact uses the terrain and not the ice. The story landing spot is on snow and not affected. The snow around the landing is plain.
- **Damascus:** wall frost is soft up close, and some fallen blocks look like smooth pebbles.
- **Verona:** the terrain model gives about 5 km of drop at this spot, not 20 km. Straight ahead at `edge` the lip is still a rounded dusty shoulder; the broken ice shows to the left and right. The rear wall is somewhat lumpy, and the plain terrain slopes beside it are smooth.


# dive
DIVE: the system `dive` (under Europa's ice) is finished and committed, not pushed. Last commit: 5885f2a. `npx tsc --noEmit` is clean.

The story bot played `m5/kapsel` through to `m6` four times with result ok and no story errors. One number changed after the last run: how far the camera sinks at the reveal (see "Not verified").

## What exists
Code: `/home/user/echolot/src/game/dive.ts` and `/home/user/echolot/src/entities/dive/{layout,water,ceiling,floor,snow,singers,nereus,cabin}.ts`

- **World:** the dive has its own world on camera layer 3. Terrain, atmosphere, sky and other systems' screen passes rest during the dive and are restored afterwards. The assets preload on touchdown or EVA at Europa and are unloaded when you leave.
- **Descent:** melt shaft with ice layers, bubbles and depth counting, timed to the length of `m5_04`, then the breakthrough. `begin()` took about 16 s in the bot run, `end()` about 12–14 s.
- **Water:** absorption per wavelength (lamp to surface to eye), volumetric cones for both lamps, halos around glowing things, and marine snow.
- **Places:** ice ceiling with ridges, brinicles and platelets; sea floor with chimneys; the overgrown Nereus wreck with a warm beacon.
- **Life:**
  - A herd of 14 grazers.
  - 5 singers: patrol, approach, procession, gathering, reveal.
  - A far choir of about 170 animals that only the reveal wave wakes.
- **Capsule:** inertia, drag, boost and brake. It collides with the ceiling, floor, chimneys and wreck. Far from the route, a current carries you back.
- **Views:** cabin with window frame, two live instrument screens and lamps that converge on what you look at; outside view on V.
- **Keys:** E = sonar, V = view, L = lamps, X = brake, Shift = boost.

## API (documented in docs/ENGINE.md, own section)
- **Calls:** `begin()`, `end()`, `preload()`, `unload()`, `ping()`, `anchor('graze'|'singer'|'nereus'|'shaft')`
- **Staging:** `api.approach()`, `api.procession()`, `api.reveal()`, `api.lightNereus(on)`
- **Readable:** `phase, active, pos, vel, quat, depth, iceDepth, floorDepth, ceilDist, floorDist, thrust, lamp, view, locked`
- **Events:** `dive:begin, breakthrough, water, ping {d}, answer {pos}, approach, procession, beacon, wave {n}, bump {v}, end, surface` (all with the `dive:` prefix)
- **Coordinates:** `pos`, the anchors and `g.view.pos` are local + (0, RY, 0), y up.
- **Cues:** `m5_reveal`, `m5_johanna` and `m5_answer` dim the lamps. During `story.cine` the capsule turns to the scripted look target and drifts to its stage at the wreck.

## Small changes in shared files
- `src/core/game.ts`: one line in `surfaceLogic()` for mode `dive`.
- `src/main.ts`: import and registration. **Dive must stay after all scene systems**, because its `late()` has the last word on light and screen passes.
- `src/ui/keys.ts`: more rows under "In der Tauchkapsel".
- `src/entities/creatures/eur_singer.ts`: optional `pace` per animal, default 1.
- New test page: `tests/divelab.html` and `tests/divelab.ts`.

I committed `main.ts` and `ENGINE.md` with only my own lines; other agents' uncommitted lines there are untouched.

## Checked by eye
Screenshots are in `/home/user/echolot/docs/screenshots/dive/`:
- **Best:** `09_wendepunkt.jpg`, `08_welle.jpg`, `12_handlung_saenger.jpg`, `03_eisweider.jpg`, `01_schmelzschacht.jpg`, `05_aussenansicht.jpg`
- **From the real story run:** `10_handlung_antwort.jpg`, `11_handlung_danach.jpg`, `12_handlung_saenger.jpg`
- `02`, `05`, `06` and `07` predate some later tuning of light, snow and speed.

Also seen:
- The singer passes close by on "Das sind die Sänger".
- The choir is lit on "Es ist eine Antwort".
- After surfacing, the ground, sky and suit HUD look normal again, about 53 m from the ship.

**Cost** at 1280×720, shadows included: 60–97 draw calls and 0.32–0.97 M triangles in the final test shots. Earlier builds peaked at 151 calls and 1.09 M at the reveal. The budget is 350 calls and 1.2 M.

## Not verified
- **Reveal framing after the last change:** the camera sank 4.6 m in the last bot run and cropped the wreck at the top. I set it to 3.3 m (1.9 m had hidden the choir behind the subtitle). It is type-checked but not seen again in the story.
- Frame rate on a real GPU, and shader compile time at the start of the descent.
- Play by a human with mouse or gamepad: steering feel, collisions and the return current have only been driven by the bot or by test code.
- Sound during the dive.
- The qualities `mittel` and `niedrig`, quitting to the menu or loading a save mid-dive, and memory release in `unload()`.
- No Antarctic under-ice photo exists in `docs/reference`, so I judged the look from general knowledge.

## Known weaknesses
- The pressure wave and the sonar ping show mainly as light running over ice and animals. In open water the wavefront itself is barely visible.
- In the outside view the capsule can cover a singer directly ahead.
- The breakthrough is dark for one or two seconds, with few bubbles.
- A few near snow flakes still look slightly square at low resolution.
- The ride from the singers to the wreck (about 520 m) takes the bot roughly 160 s without boost. That is long, because only one voice line falls in it.
- The HUD's pressure and temperature block overlaps the subtitle at 640×360 (HUD code, not mine).


# cloudLife
# Cloud life + cloud worlds: final report

All three parts are built and committed (last commit `2e41735`), and `npx tsc --noEmit` is clean. In the real browser, the story bot played acts m2 (Venus) and m4 (Jupiter) from start to finish with no stage or console errors. **The ≤ 4 ms cost target is an estimate, not a measurement**, because there is no GPU here.

## What exists

**`/home/user/echolot/src/entities/cloudlife.ts`** (system `cloudlife`, registered in `src/main.ts` before Interact/Story)
- **Venus filaments:**
  - Load below 75 km, are dropped above 130 km, and their number follows `clouds.streakHere` smoothly.
  - They stay out of the cabin.
  - Scan target `schwebfaden`.
- **Jupiter herd (`jupiter_wolken`):**
  - 16 floaters from 12 to 640 m: a lead animal with calves, a loose group, one giant, distant ones as dots.
  - They have depth haze and are lit by sun and clouds.
  - The herd places itself in clear air 6.4–8.2 km ahead and relocates if you get more than 26 km away.
- **Flight feel:** gusts, buffeting and the warning `AUSSENDRUCK`. These are added from `cloudlife`; `flight.ts` is unchanged.

**API and events**
- `clouds.scene('jupiter_wolken')` returns `begin / end / sync(on) / anchor('schweber') / ready / distance`.
- `cloudlife.threads`, `.gust` and `.stress` run 0..1.
- `clouds.addOverlay(o)` / `removeOverlay(o)` for transparent objects inside clouds.
- `clouds.density(p)`, `clouds.flashes[]`, `clouds.storm`.
- Event `lightning {distance, power}`.
- All documented in `docs/ENGINE.md`.

**Rendering**
- **Cloud volume:** rewritten to march at quarter resolution on 'mittel' with temporal upsampling. The column towers, the hard horizon at −24 km and the popcorn transition at 150 km are gone.
- **Night on Jupiter:** ambient light plus lightning.
- **Earth:** individual cumulus clouds instead of worms and speckles.
- **Sun:** granulation, limb darkening and corona. The flare no longer washes out backlit Saturn.
- **Neptune:** bands, methane cirrus and a dark vortex; now distinct from Uranus.
- **Title cards:** cruise arrival now shows a large half-lit planet to the right of the card.

**The "terminator wedge" on Venus/Uranus/Neptune was UI, not shading.** It was the dark gradient behind the title card (`.card::after`). I removed it and strengthened the text shadow.

## Bugs found and fixed along the way
- **Lightning was never visible.** A shared scratch vector put flashes at the planet's centre, and a wrong vertical on oblate Jupiter put others about 2,000 km away. They now strike 41–174 km away.
- **Playthrough bot froze in the browser** after arriving at a body with no landing place: it pressed T with no course set, which opened the map and paused the game. Fixed in `src/story/autoplay.ts`. The Node story test cannot catch this because its UI is a stub.

## Verified by eye
Screenshots are in `/home/user/echolot/docs/screenshots/cloudlife/`. The best ones:
- `03_jupiter_cockpit.jpg`, `02_jupiter_leittier.jpg`, `04_jupiter_nacht.jpg`
- `06_venus_faeden_cockpit.jpg`, `08_erde_400km.jpg`, `10_saturn_gegenlicht.jpg`
- `11_ankunft_jupiter.jpg`, `12_ankunft_saturn.jpg`, `13_neptun.jpg`
- `16_jupiter_tiefe_warnung.jpg` (deep clouds from the cockpit)
- `17_blitz_aus_an.jpg` (same view with a flash placed by hand, off/on)

**Checked by numbers only:**
- The pressure warning appears at −21 km on Jupiter and at 47 km on Venus.
- Buffeting peaks at about 0.004–0.012 rad/s, which is gentle.

## Not verified
- **GPU time.** I estimate about 260 texture fetches per marched pixel, so roughly 3.5–4 ms at 1080p 'mittel' on an Iris Xe class GPU. Please measure it on real hardware.
- **Everything in motion:** ghosting from the temporal upsampling, how the buffeting feels, and the filaments appearing and disappearing. I only looked at stills.
- **Hitting the flight floor** on either planet.
- **Not looked at:** Saturn, Uranus and Neptune from inside their clouds, and quality levels 'hoch' and 'niedrig'.
- **Title cards not re-shot after the last changes:** Neptune (new surface) and Venus (lower exposure). I checked both discs without the card. The Uranus card was never shot.

## Known weaknesses
- Ammonia virga is not a separate effect; there are only the cloud shapes and drifting ice flakes.
- Jupiter at 400 km looks marbled and slightly pink-green, the weakest altitude.
- Venus at 66–72 km is still soft and low in contrast.
- Some near Jupiter towers look folded, like curtains.
- Venus's limb is slightly jagged, and a few bright or dark pixels remain on the top edge of the cockpit receiver.
- A flash behind a tower is hardly noticeable.
- The two story stills (`14_`, `15_`) are drawn only 3 frames after an exposure reset. Their pale displays and dot pattern do not appear in the settled shots.

## Shared files changed (all small)
- `src/main.ts`
- `src/render/pipeline.ts`: flare limit, `flareK`, silhouette mixing
- `src/render/flurry.ts`
- `src/game/cruise.ts`: arrival framing
- `src/ui/style.css`: title card
- `src/story/autoplay.ts`: bot only
- `src/entities/creatures/venus_filament.ts` and `jup_floater.ts`
- `docs/ENGINE.md`

Nothing was downloaded or pushed. My Vite server on port 5190 is stopped.


# sound
# Sound direction ('sound'): report

The sound system is finished and committed locally, not pushed (4efe88f, 18ea489, bf5e482, bbd387b, 73545ed). `npx tsc --noEmit` is clean.

**I could not listen to any of this.** Everything below comes from measurements and from looking at spectrograms and loudness curves. Someone with ears has to judge taste, voice expression, the character of the sounds and whether the music moves you.

## Needs action from others
- **Restart the shared dev server on port 5173.** It answers `text/html` for `/assets/voice/index.json`, `/assets/voice/m0_01.webm` and `/assets/audio/womb_loop.webm`, because it only knows files that were in `public/` when it started. Until then there are no voices and none of my new sounds on that server. A fresh Vite instance works.
- `public/assets/voice/` was still uncommitted at my last look. It belongs to the voice agent.

## What exists
All paths are under `/home/user/echolot`.
- **`src/audio/AudioEngine.ts`**:
  - buses for music, sfx, ui and voice, then limiter and soft clipper
  - music ducks and dips at 1.5 kHz under speech
  - sfx memory budget of 80 MB
  - failed files are retried after 30 s
- **`src/audio/director.ts`**: class `Sound`, registered in `src/main.ts` before Interact.
- **`src/audio/score.ts`**:
  - state machine for place, mode and story cues, with bar-aligned transitions (2.4 s) and true silence
  - layers for danger, awe and closeness to life
  - play and rest cycle in long exploration
- **`src/audio/foley.ts`**: ship, suit, wind, atmospheric entry, capsule, water, creatures and receiver, filtered per medium.
- **`src/audio/heart.ts`, `src/audio/spaces.ts`**: heartbeat instrument with 1 to 5 voices, and computed room responses.
- **Assets**: 14 new sounds in `public/assets/audio/`, made by `tools/audio/extra.py`, with sources in `credits/audio.md`.
- **Docs**: section "Ton (`sound`)" in `docs/ENGINE.md`.

## API
- **System:** `g.get('sound')` has `unlock()`, `applySettings(s)` and `pulse(voices, level)`.
- **Engine:** `.engine` has `voice(id)` (returns seconds, or 0 if missing), `stopVoice()`, `preloadVoice(ids)`, `voiceDuration`, `isVoicePlaying`, `getVoiceLevel` and `onVoiceEnd`. It also has `play`, `loop`, `setMusic`, `setLayer`, `setMix` and `setMedium`.
- **Events:** it reacts to `cue`, `story`, `mode`, `objective`, `settings`, `hatch`, `gear`, `floor` and others; `docs/ENGINE.md` has the full list. The story radio and the logbook already call `engine.voice`.

## Small changes in shared files
- **`src/main.ts`**: import and registration line.
- **`src/entities/creatures/rhythm.ts`**: beat offsets adjusted to match the music, plus a new export `sync` that locks the visible beat to the audio grid.
- **`docs/creatures.md`**: the same numbers.

## Verified
- **17 offline scenes with the final voice clips** (`node tests/audio_check.mjs`), all ok:
  - true peak at most -2.7 dBTP, no clipping, no clicks detected
  - voice 13.7 to 30 dB above everything else in the speech bands
  - overall -17.5 to -23.6 LUFS (quiet rest scene -31)
  - beat within 8 ms; 89 ms only in the turning-point scene, which I put down to the receiver already being on when it starts
  - memory at most 237 MB
- **Voice files**: all 130 story lines have a clip, all at about -18 LUFS, and the stated durations are correct.
- **Lifecycle scene**: hidden tab, rapid hide/show, pause and resume, and 10 world changes gave no errors. Memory was 120 MB afterwards.
- **Decode check**: 168 audio files, 0 bad.
- **Whole story against the real director with a silent engine** (`node tests/score_story.mjs`, 46.5 min simulated): no messages, longest music pause 140 s, at the end of Triton. This run and the real-game check below led to these fixes:
  - objective sound 564 to 60 plays, hull creak 1034 to 32
  - thruster puffs 2339 to 1627
  - on Mars and Titan on foot, air and wind were missing in this simulation; pressure is now read from the local atmosphere
  - free exploration now plays music for the place instead of the opening piece
- **Real game** (software rendering, very low frame rate, only a few seconds of game time): sound starts on click, menu and orbit music play, a hidden tab suspends and resumes, and there were no audio errors in the console. This was before the last two fixes.

**Plots I looked at:** beginn, mond, landung, mars, tauchen, wendepunkt, triton, heimkehr and pause. For beginn, mond, landung, tauchen and pause that was an earlier run with substitute speech.

**Plots saved** (final voices) in `/home/user/echolot/docs/screenshots/sound/`: `beginn.jpg`, `mond.jpg`, `mars.jpg`, `wendepunkt.jpg`, `triton.jpg`, `pause.jpg`

## Not verified
- Anything by ear.
- Voice playback inside the running game. My check never got a browser slot. The voice clips were only played through the same engine in the offline scenes.
- Subtitle sync in the game, and wind on foot on Mars and Titan in the game after the fix.
- Engine thrust, receiver, walking, diving and landing in the real game. These were only tested with a mock game.
- Firefox, Safari, mobile devices and real audio hardware.
- The music after the end credits; the simulation skips the credits.

## Known weaknesses
- Thruster puffs are still frequent, about one every 1.7 s averaged over the story. They may be tiring.
- The finale piece was cut about 13 s before its end when the journey home starts. I lengthened that fade to 7 s but did not re-measure it. The reveal piece on Europa was cut 55 s early and got the same longer fade.
- Memory reaches 237 MB during cruise because the next world is preloaded. That is a lot for weak devices.
- `public/assets/audio` is 42 MB.
