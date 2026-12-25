# Reference data from the browser version

Written by `node godot/tools/goldens/run.mjs [name…]` (all exporters without a name, `story:normal-answer-de` for one part, `--twice` to check that two runs are identical). Never edit by hand. The code behind each file is `godot/tools/goldens/<name>.ts`.

- Numbers are JavaScript doubles in the shortest form that reads back exactly; −0 is written as 0. Files ending in `.gz` are gzipped JSON.
- Vectors are `[x, y, z]`, quaternions `[x, y, z, w]`, matrices 16 numbers column by column (three.js). Positions are in metres in the axes of the reference body.
- **Random numbers:** the game code draws from mulberry32 (`rng.json`). In the browser version three.js also calls `Math.random`, four times per object, for its uuids. Those calls get their own generator here, so C# only has to make the calls that stand in the game code.
- Because of that, `story-*` cannot match `tests/baseline/solo.json` everywhere. The run normal/answer/de has the same events, ticks and payloads up to the ice field in m6/fontaene (event 682 of 976), where random numbers first matter. After it the stages and the spoken lines are the same, but ticks shift.

## Files

| File | Content |
|---|---|
| `ephemeris.json` | `bodies` (all 32 definitions), `dates[5]`: `inertial` per body, `refs[]` (reference body → `bodyPos`/`bodyQuat` of all bodies, `inertToRef`, `sunDir`, `sunDist`, `sunE`, `sunEAt` and `lightDelayToEarth` for the point `at`), `convert[]` (in → out). `stepping`: 600 × `update(1/60)`. For the reference body `sun`, `sunDir` comes from the camera, which stands at `cameraForSunRef`. |
| `rng.json` | first 1000 values for seeds 1 and 12345 |
| `math.json` | `core`: helpers of `src/core/math.ts`; rows are the arguments followed by the result. `three`: three.js operations, inputs and results by name. `format`: `fmtDist`, `fmtSpeed` in German and English |
| `height.json.gz` | per body `init` (what `HeightField` needs, without the raw heights; `sum` = sum of all raw values, to check the loading), `groups` (how many rows belong to which place) and 500 `rows`, columns as in `columns`: direction, then height, alb, rock, pad for each spacing. `helpers`: `hash3`, `noise3`, `cubeDir`, `dirToCube` |
| `tiles.json.gz` | per body three tiles (`coarse`, `middle` ≈ 12 m, `site` ≈ 0.5 m between height samples): `pos` complete (35 × 35 × xyz + height, relative to `center`, 32-bit floats), `nrmHalf` every second normal in both directions (33 × 33 × 4 half floats as integers), `box`, `err` (deviation of the coarser meshes), `hmin`, `hmax`, `br`. `rocks`: one cell per size class with `count`, the `sums` of the 12 columns and the first 40 rocks. `shade` (Moon and Mars): two far shadow maps of 48 × 48, the finer one uses the coarser one |
| `atmosphere.json.gz` | per body with air: `rows` of height, cosine of the sun's zenith angle, `sunTransmittance` rgb, `skyIrradiance` rgb; `air`: density and pressure |
| `bodies.json.gz` | the processor side of gas worlds, rings, aurora and the dust ring of a prospector: `looks` and `deck` of the five worlds of clouds, `field` = 60 places in the tiles of structure, `views` = what `GasView.update` hands to its shader at six heights, `rings` = four profiles (every seventh point as half floats, `depth` = `tauAt`), `ringMesh`, `globeMesh`, `aurora.mesh`, `dust.wall` = counts, sums, samples and a hash of the indices, `dust.rows` = 190 frames of blows and ring on uneven ground |
| `agx.json` | end of the picture pipeline in doubles: `order` lists the steps, `samples` has 33 greys (black included) and 32 colours, `out` one result per entry of `looks`. Exposure 1; bloom, flare, vignette, grain, hurt and fade are off. The values are written to the screen without further encoding |
| `flight.json` | Moon with real terrain, 60 frames per second, one sample every 0.5 s. `scripted`: `script` (from second `t` on these actions are held; `press` only in the first frame; `aim` is `input.virtual.pitch/yaw`), `events`, `samples`. `autoland`: 2 km above Daedalus to touchdown. `cruise`: Earth → Moon, free and to Daedalus |
| `eva.json.gz` | `scripts`, then `walks` (eight bodies flat, four uneven) with a sample every 0.5 s and every footstep, and `boxes` (obstacles of five heights). `look` is in radians per second. `terrain` describes the ground |
| `shipview.json.gz` | the ship as drawn, from `tools/shipweb.mjs`: `ports` (points of ship.glb), `anchors`, `feet`, `poses` (bones of both models: position and quaternion), `collider` (sums over the corners, 300 points with nearest point and distance), `lamps` (12 situations with the whole state), `chase` (120 frames of the camera from behind with all inputs), `suspension` (90 frames after touching down) |
| `evaship.json.gz` | what `eva.json` leaves out, a landed ship 13 m ahead, six samples per second: `walks` against and past the hull (first and third person, with and without the figure), `sequence` = getting out and in. Samples hold camera, lamps, contact shadow and the `numbers` dip, visOff, tilt, turn, exertion, headLag x and y, o2, breathPhase, fog, gold visor, fade, hatch, lamp. `prints`: number and sums of all columns of prints and dust. `shipBody`: simplified hull with the triangles in the order of three-mesh-bvh |
| `astronaut.json.gz` | ankle, toe and `plant` of both feet in the axes of the figure, walking and running, ten times per second |
| `story-m0-m1.json.gz` | the first two missions: normal and auto, de and en, with and without the machine on the Moon (`brave`) |
| `story-<style>-<ending>-<lang>.json.gz` | the whole story, `brave` on. `about` explains every list and gives the formula of the terrain. Lists: `events`, `ui`, `saves`, `track` |
| `wire-records.json.gz` | encoder and decoder of every binary format, texts that must be refused, tables, marks and names |
| `wire-<scene>.json.gz` | packets three simulated players sent (`data`) and what the check of the receiver makes of them (`decoded`). One packet in `wire-dive` is refused (`null`): the stand-in for the dive reports a wrong place for one frame |
| `score.json.gz` | what the sound director asks of the audio engine during the story; `about` explains the entries |
| `ui.json.gz` | from the classes of `src/ui`: `de`/`en` hold formatted numbers, subtitles split into pages at four lengths and keys in hints; `stack` = labels that make room for each other; `markers` = 72 scenes in three window sizes with camera, ship and markers, then place, opacity, edge and texts of every marker after 1 and 8 frames (px, rounded to 0.1 as in the browser) |
| `site-daedalus.json.gz` | the Daedalus station from the real game (`tools/siteweb.mjs`, needs the browser): place, `anchors`, `meshes` (points, triangles, sum of all positions, box; `matrices` of the dipoles), `colliders`, `rocks` = circles without rocks, old `prints`. `walks`: twelve times twelve seconds with fixed keys against and around the station, four samples per second, `goTo` = from the landing place to the rack. Everything in the axes of the place except `anchors` and `rocks` |

## For the comparison

- Heights do not depend on the order of the calls here: `height()` keeps the roughness of crater walls (`WALL`) in the module between calls, and the exporter clears it. None of the exported heights or tiles changed when it was not cleared.
- Ticks in `story-*` count from 0; an event with tick `n` happened during the call `n` of `tick(1/30)` or in the continuations after it. `track` is taken after the tick.
- The bench has no autopilot for the dive, so the exporter adds one (`about.diveAutopilot`). It only acts in the styles `auto` and `eilig`.
- Saves contain no wall-clock time.
