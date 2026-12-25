# Asset-Berichte der Zulieferer (Knoten, Clips, Maße, bekannte Schwächen)


---
# creatures

CREATURES: all 8 life forms are finished and committed (e9eac64, 0ecc5fe; own paths only, not pushed). Typecheck shows no errors in my files and test-page captures ran without console errors. `dispose()` was tested on all 8.
NOT tested: integration in the engine, and frame rate on a real GPU (only software WebGL was available here).

## Files
`/home/user/echolot/public/assets/creatures/` (1.88 MB total)
- flesh_detail.webp 323 KB, flesh_normal.webp 418 KB (shared by several creatures)
- eur_grazer_hi.glb 109 KB, eur_grazer_lo.glb 29 KB: nodes `body`, `gut`; attribute `_ARIG`
- enc_fan.glb 186 KB: nodes `fan0`, `net0`, `fan1`, `net1`; attribute `_AFAN`
- enc_fan_net.webp 469 KB (R coverage, G height, B travel time)
- mars_mat.webp 349 KB (R wrinkle, G veins, B growth threshold)
- GLBs are meshopt compressed, so the GLTFLoader needs MeshoptDecoder.
- There are NO animation clips. All motion is in shaders and `update()`.

Code: `/home/user/echolot/src/entities/creatures/` (index.ts exports everything, including option types)
Docs: `/home/user/echolot/docs/creatures.md`, `/home/user/echolot/credits/creatures.md` (everything is self-generated, no third-party assets)
Pipeline and test page: `/home/user/echolot/tools/creatures/`

## Usage
```ts
import { EurSinger, beatPhase, pulse } from '../entities/creatures';
const c = await EurSinger.load(baseUrl, gltfLoader, opts); // baseUrl = '/assets/creatures/' WITH trailing slash
parent.add(c.object);
c.update(dt, { time, pulse: pulse(time, voices), beatPhase: beatPhase(time), playerPos, lampPos, lampDir, lampOn, mood });
c.dispose(); // also removes it from its parent
```
- IMPORTANT: playerPos, lampPos and lampDir are in the LOCAL space of `creature.object`, not world space.
- Units are metres, Y up, linear HDR output. Lighting comes from the normal three.js lights. No fog, no transmission pass, no gl_FragDepth.
- Judge them only in a HalfFloat linear target with tone mapping last. Blending in sRGB makes the transparent creatures look wrong.
- `opts.medium = makeMedium()` {extinction: Vector3 per metre, inscatter: Color}. The default is zero (off). Set it only if the engine does not already apply haze or water.
- mood: 'calm' | 'silent' (almost no glow) | 'answer' (stronger). Has a glow effect on singer, fan and choir. On the floater only 'silent' has an effect. I found no mood handling in the grazer.

## Per creature (triangles / draw calls, without scenery)
1. **VenusFilament** 102k / 2. Follows the player. Options: count 900, box 18, tangles 10, droplets 900, wind.
2. **MarsMat** 126k / 2. Options: width 3.2, height 2.4, `surface(u,v,p,n)` to lay it onto rock, retreat 7 s, regrow 80 s. Retreats from the lamp. `exposure` 0..1 can serve as a story trigger; `reset()`.
3. **JupFloater** 205k / 6. 7 animals of 60-200 m; origin is the centre of the herd. Options: count, spread 520, height 220, `herd[{position,diameter}]`, sinkers. Materials: floater-skin, floater-siphon, floater-arms.
4. **EurGrazer** 95k / 5. 20 animals, 0.42-0.95 m. Object y=0 is the UNDERSIDE of the ice, animals hang at y<0, forward is +Z. Options: radius 9, `ceiling(x,z)`. `flock[]`. Nearly stops walking on each pulse.
5. **EurSinger** 88-158k / 9-10. 5 animals, 14 m. Options: home, radius 28, minY -40, maxY 20, autopilot.
   - `guide(i, points, onArrive)`, `passBy(i, point, clearance=3, onPassed)`, `individuals[]`, `glow`.
   - `passBy` was simulated once: closest body axis 3.98 m from the point, about 3 m to the skin. It is SLOW: from about 22 m away the closest approach came after about 51 s and the callback after about 68 s. Start it early or nearby.
6. **EncFan** 211k / 4. 22 fans. `placements[{position,normal,size,variant}]` for real wall points; the default wall is the XY plane facing +Z. flow = +Y.
7. **TitFilm** 127k / 1. 12 rafts, 1.8-8 m. y=0 is the liquid level. Pass the engine's own waves as `swell` (up to 3 {dir,length,amp,speed}), otherwise the rafts do not ride on your sea. Set `sky.zenith` and `sky.horizon` to match the sky.
8. **TriChoir** 163k / 6. 6500 rosettes, radius 110, glow to 1600 m. `surface` 0.012, waveSpeed 45 m/s, iceSheet, intensity.

Shared rhythm: `rhythm.ts`, period 2.4 s, voices 1-5. GLSL twin: `pulseGLSL(voices)`.

## Checked visually
- Stills of all 8 against real reference photos, over several rounds.
- Time sequences: floater breathing, singer pulse, grazer gait, Mars retreat, fan and singer in all three moods, Titan, Triton wave.
- Late fixes: thin tentacles were almost invisible; grazer feet were fused and its body had jagged cutouts; the fan pulse was invisible.

## Known weaknesses
- **Europa budget:** singers and grazers together can reach about 253k triangles and 15 calls, slightly over 250k. This is added up from separate measurements; the combined scene was never rendered. If needed, set grazer count to 14.
- **Fans:** 211k creature triangles are heavy for a weak laptop. Reduce `count` first.
- **Floater:** from below, small bright gaps remain between the siphon folds. All organs have a similar outline. It is an opaque-sorted film: another transparent object inside the balloon would sort wrongly.
- **Choir:** from a high camera, faint rings of the far glow are visible. It is designed for eye level.
- **Venus:** deliberately sparse, and in some view directions almost nothing is visible. Raise `count` if the scene needs more.
- **Titan:** rafts and choir are pulled 1.4-1.6 % towards the camera so terrain does not hide them. Objects standing very close behind them could be covered wrongly.
- **Grazer:** pale and low in contrast without a lamp.
- `tools/creatures/build_*.sh` expect Python at /opt/creatures/v/bin/python (override with PY=), and `capture.mjs` expects Playwright in /opt/node-tools.

Test page: `npx vite --config tools/creatures/vite.config.mjs`, then http://127.0.0.1:5371/tools/creatures/viewer.html?c=eur_singer (or any other creature name). I have stopped my own server.

---
# geo_sky

geo_sky: all parts are delivered and committed as 2c7f4fe (own paths only, not pushed). Shipped assets are 31 MB (budget 45), docs/reference 18 MB (budget 25).

CHECKS
- I looked at lit globes, 3x3 tiles and eye-height views with cast shadows, next to reference photos.
- The sky was checked by projecting catalogue stars onto the Milky Way map: Sirius, Canopus, Vega, Arcturus and others within 3 px.
- All three KTX2 files pass `ktx validate`. I decoded and viewed earth/day and jupiter/color, but not earth/clouds.
- File names and sizes in manifest_sky.json match the disk.
- NOT tested: anything in the running game or browser, or KTX2 loading in three.js.

## LEAD: PLEASE NOTE
1. **KTX2:** needs KTX2Loader and basis_transcoder.js/.wasm (three/examples/jsm/libs/basis) served by the game. Rows are stored top first and flipY is ignored, so sample with v = 0.5 - lat/180, i.e. 1 - uv.y. WebP keeps the usual flipY.
2. **Licence, git history:** two Juno references I had downloaded were CC BY-NC-SA (`jupiter_grs_juno.jpg`, `jupiter_juno_close.jpg`). I deleted one and replaced the other with a CC BY image. The old `jupiter_grs_juno.jpg` is still in history through ef154e4, another agent's commit. It was never part of the game. Clean the history if the repo is published.
3. **CC BY 4.0 credit needed in the game credits:** "Solar System Scope (INOVE)" for Earth clouds, Venus and the Saturn colour profile; IAU star names. Full table: /home/user/echolot/credits/geo_sky.md

## PLANETS: /home/user/echolot/public/assets/bodies/
Equirectangular, lon -180..180, centre 0 E, north up. Colour maps are sRGB with no baked shading or limb darkening.
All details are in manifest_sky.json: radii, obliquity, encodings, ring data, notes. Each body also has a flat `color.file`; Jupiter also has `color_lo.file` (your render code reads both).

| File | Size | Content |
|---|---|---|
| earth/day.ktx2 | 8192x4096, 3.1 MB | cloud-free, calm ocean |
| earth/clouds.ktx2 | 8192x4096, 4.5 MB | R = opacity, linear |
| earth/night.webp | 4096x2048, 0.3 MB | emission, sRGB; multiply by about 0.02-0.05 of sunlit white, night side only |
| earth/water.webp | 4096x2048, 0.3 MB | 1 = water, linear |
| earth/height_i16_2048x1024.bin.gz | 3.4 MB | gzip Int16LE metres, row 0 = north, column 0 = lon -180, range -9966..6233 |
| venus/color.webp | 1024x512, 0.2 MB | almost featureless cream (true visible look) |
| venus/clouds_uv.webp | 4096x2048, 1.0 MB | UV contrast around 0.5, linear; at most 0.05 strength for visible light |
| jupiter/color.ktx2, color_2k.webp | 8192 / 2048 px, 5.0 / 0.2 MB | Great Red Spot at lat -20, lon -48 E |
| saturn/color.webp | 4096x2048, 0.25 MB | golden, hexagon at 78 N |
| uranus/color.webp, neptune/color.webp | 1024 / 2048 px, 0.2 / 0.85 MB | Irwin 2024 colours, lossless against banding |
| sun/photosphere.webp | 4096x2048, 25 KB | linear, /1.06; spots derived from a real HMI magnetogram (rotation 2149) |
| sun/faculae.webp | 2048x1024, 41 KB | mask, brighten only near the limb |
| sun/granulation.webp | 1024 tile, 115 KB | = 30,000 km, linear, /1.12, seamless |

Sun limb darkening: I = 1 - u(1-mu), u = (0.47, 0.60, 0.75).

**Rings**, all linear in radius: u = (r - innerKm)/(outerKm - innerKm)
- saturn/rings.png, 4096x1, 66900-140600 km: RGB = particle reflectance (sRGB, not premultiplied), A = 1 - exp(-tau), linear. At ring opening angle B: alpha = 1 - pow(1-A, 1/sin|B|).
- saturn/rings_unlit.png: brightness of the side facing away from the Sun.
- saturn/rings_tau.f32.bin: 4096 Float32, real optical depth.
- uranus/rings.png, 41500-51500 km: rings under 5 km widened to 5 km with opacity conserved.
- neptune/rings.png, 40500-63500 km: alpha exaggerated 60x, divide for real opacity. Adams arcs are in the manifest.
- Jupiter: numbers in the manifest only, no texture (practically invisible in front light).

## SKY: /home/user/echolot/public/assets/sky/
Already in engine axes (ecliptic J2000, Y = ecliptic north); no further rotation needed.
- stars.bin, 787 KB: 28,109 stars to mag 7.6, Float32LE, stride 28 bytes: x,y,z, mag, r,g,b (linear, luminance 1). Sorted brightest first, epoch 2080. Brightness = 10^(-0.4*mag).
- stars.json: both rotation matrices and the 70 brightest names (dir, hip, mag, distLy).
- milkyway.webp, 4096x2048, 2.4 MB, sRGB, linear radiance = texel*0.1905. u = atan2(-z,x)/2pi + 0.5; v (top = 0) = 0.5 - asin(y)/pi. It excludes the bright stars, so nothing is drawn twice.

## SURFACES: /home/user/echolot/public/assets/surface/ (14 sets, 8.5 MB)
Names are `<set>_albedo|_normal|_orm.webp`, 1024 px. Normal is OpenGL +Y. ORM = R ambient occlusion, G roughness, B height. Tile and height values are in manifest.json.
Colour = tex / albedoMeanLinear * bodyColour.

Tile size in metres:
- regolith_fine 2, regolith_gravel 3, basalt_rock 2, layered_sandstone 2.5
- mars_sand_ripples 2.4 (crests along u), mars_gravel_pavement 2, titan_pebbles 3
- ice_clean 3, ice_fractured 4, ice_rough_granular 1, snow_nitrogen 5
- sulfur_plains 4, salt_hydrate 2 (both already coloured; tint near white)
- clear_deep_ice 6: absolute colours, do not normalise. Extra `clear_deep_ice_layers.webp`: R/G/B = cracks and bubbles at 0.05/0.35/1.1 m depth; the parallax formula is in the manifest.

## FONTS: /home/user/echolot/public/assets/fonts/fonts.css
- Barlow and Barlow Condensed (400/500/600), B612 Mono (400/700), OFL licences included. Umlauts and ß are present.
- Missing glyphs: → ← ≈ Δ in all fonts, plus ↑ ↓ in both Barlow families. Draw these as SVG in the UI.

## REFERENCES: /home/user/echolot/docs/reference/
78 photos and INDEX.md (source, credit, licence, what to learn).

## SCRIPTS: /home/user/echolot/tools/geo_sky/
Usage: `<script>.py <scratch> <project>` with PYTHONPATH set to that folder; 61_index.py takes the same arguments and 70_fonts.py only `<project>`. The source downloads and the KTX tool sit in the scratch folder and are not fetched by the scripts (except the reference photos).

## KNOWN WEAKNESSES
- Jupiter beyond about 65 degrees latitude is synthetic. Close up it shows fine wood-grain swirls and slight green/pink compression tint.
- Saturn's hexagon and southern bands are modelled, not measured. Uranus and Neptune are procedural; Neptune's dark spot and clouds are invented 2080 weather.
- Earth has a faint lavender fringe on the Libyan coast.
- Tiles show repetition from above beyond about 3 tiles. Blend two scales or rotations in the terrain shader, most importantly for ice_fractured, layered_sandstone and basalt_rock.
- layered_sandstone has horizontal beds: use it on cliffs with v = height, not on flat ground.
- ice_clean and snow_nitrogen are soft at arm's length and need a fine detail normal or sparkle in the shader.
- Surfaces are 1024 px only, no 2048 versions.
- Cockpit references: the best straight-on panel shot is cockpit_shuttle_d.jpg. The Apollo panel photo on Wikimedia was blocked by rate limiting. Akatsuki Venus and clear lake ice references are also missing.


---
# astronaut

ASTRONAUT "MIKA": delivered and committed (52d3b39 and 02e6e60, own paths only, not pushed)

Tested in the Three.js viewer under tools/astronaut/viewer (headless Chromium). NOT yet tested in the real game, with its HDR pipeline, reversed-Z or floating origin.

## Files
Folder: /home/user/echolot/public/assets/astronaut/ (12.0 MB in total)

| File | Size | Tris | Content |
|---|---|---|---|
| astronaut.glb | 5.62 MB | 69,970 | 7 meshes, 55 bones, 18 clips, 3 morphs, 2048 textures |
| astronaut_lod1.glb | 2.12 MB | 10,454 | same skeleton, nodes and clips, 1024 textures |
| astronaut_fp.glb | 4.05 MB | 36,438 | first person: gloves, arms, torso, legs, neck ring, helmet rim; same skeleton and clips |
| scanner.glb | 0.24 MB | 4,214 | handheld instrument "Horcher 3" |
| clips.json | 3.7 kB | | `{fps, facing, units, clips:{name:{duration, loop, speed, stride, contacts, ...}}}` |

- The GLBs need `GLTFLoader.setMeshoptDecoder(MeshoptDecoder)`. Textures are WebP.
- Credits: /home/user/echolot/credits/astronaut.md. The ICT FaceKit MIT licence text in it must stay in the shipped credits.
- Pipeline: /home/user/echolot/tools/astronaut/. `deliver.sh` packs, `deliver.sh all` rebuilds. It needs `ASTRO_SCRATCH` and the downloads listed in the credits.

## Scale and orientation
- Metres, Y up, facing -Z, character's right = +X, root on the ground between the feet.
- Helmet top 1.90 m, antenna tip 2.04 m, sole at y = 0. Pack rear at z = +0.39.

## Nodes
- **Skinned meshes:** `suit_soft`, `suit_hard`, `face`, `eyes`. Set `frustumCulled=false` or use generous bounds.
- **`visor_gold`:** pivot node. `rotation.x = 0` is closed, `+2.27` is open. The file loads closed, so set 2.27 to see the face. `visible` also works.
- **`visor_clear`:** glass bubble.
- **`suit_display`:** screen mesh with its own emissive map; swap in a CanvasTexture if you want live values.
- **`lamp_L`, `lamp_R`:** empties, light direction = local -Z.
- **Other empties:** `helmet_cam`, `helmet_center`, `view_eyes` (eye point, under the head bone).
- **`tool_L`, `tool_R`:** hand sockets, -Z = pointing direction, +Y up. Use `tool_R.add(scannerScene)` with no offset.
- **scanner.glb:** `scanner`, `scanner_body`, `scanner_screen`, `scanner_emitter`. Origin is in the grip.
- **Bones:** root, hips, spine, chest, neck, head, eye_L/R, clavicle/upperarm/forearm/hand_L/R, thigh/shin/foot/toe_L/R, fingers (`index1_L` etc.), tether_R.
- **Morphs** (set on BOTH `face` and `eyes`): `blink`, `brow`, `mouth_open`.
- **Quantisation trap:** mesh nodes carry a dequantisation offset and scale. Never overwrite the transform of a mesh node; move only bones, empties and pivot nodes.

## Clips
| Clip | Loop | Duration | Notes |
|---|---|---|---|
| idle | yes | 6 s | |
| walk_1g | yes | 1.33 s | 0.833 m/s, stride 1.11 m |
| walk_mars | yes | 1.40 s | 1.30 m/s, stride 1.82 m |
| lope_moon | yes | 1.47 s | 1.55 m/s, stride 2.27 m, flight 0.85 s |
| hop_micro | yes | 3.2 s | 0.22 m/s, flight 2.05 s |
| jump_start | no | 0.70 s | apply the impulse at 0.67 s, then `air` |
| air | yes | 4 s | |
| land | no | 1.1 s | frame 0 = contact |
| turn_left, turn_right | yes | 1.2 s | code rotates the root by ±60 deg/s |
| interact | no | 3.2 s | panel 1.23 m high, 0.6 m ahead; presses at 1.02, 1.42, 1.85 s |
| kneel_scan_in / kneel_scan / kneel_scan_out | no / yes / no | 1.7 / 4 / 1.6 s | |
| look_down, look_up | no | 4 / 6 s | can be paused in the `hold` window |
| climb_ladder | yes | 1.4 s | 0.214 m/s, rungs 0.30 m, ladder 0.42 m ahead; timeScale up to 2 should be usable (untested) |
| sit | yes | 6 s | seat 0.46 m |

- Set `timeScale = actual speed / clips[name].speed`.
- For dust and footstep sounds use `contacts.left/right.down`. A value `up < down` wraps over the loop end.
- The two walks and the lope measured 0.0 mm of ball-of-foot slide at natural speed (sampled mid-stance).

## Use in code
1. **Materials:** copy /home/user/echolot/tools/astronaut/viewer/materials.js into the game and call `patchAstronaut(gltf.scene)`. It adds skin scattering, fabric fuzz and glass. Without it the bubble looks plain. It uses `onBeforeCompile`, so check it against any chunk patches of your own.
2. **Lamps and position lights:** `suit_hard` emissive is black by default. To switch on: `material.emissive.set(0xffffff); material.emissiveIntensity = 3` (tune for HDR), plus SpotLights on `lamp_L/R`.
3. **Shadows:** no castShadow on `visor_clear`, `eyes`, `suit_display`.
4. **First person:** put the camera at the world position of `view_eyes`, but take the orientation from your own look control. Do `camera.add(fp_helmet_rim)`, then `fitRim(rim, camera)` from materials.js (`fitRim` itself is untested). Hide `visor_clear`, or render it for reflections. Camera near plane 0.02-0.03.
5. **Memory:** astronaut_fp.glb uses the same UV atlases as astronaut.glb, so you can assign the main model's `suit_soft` and `suit_hard` maps to its materials and dispose the duplicates.

## Checked
Several render rounds, with fixes after each: full body, face close-up, hands, boots, chest unit, first person, scanner in hand, blink/brow/mouth, visor open and closed, LOD1. All 18 clips except `idle`, `turn_right` and `kneel_scan_out` were viewed as contact sheets. No console errors in the last runs. Frame rate was not measured because the machine was overloaded.

## Known weaknesses
- Clips are hand-keyed in code (IK plus gravity-based vertical motion), not mocap. Arm swing is restrained. `turn_*` steps are small.
- `land` ends about 2 cm off the idle foot position; crossfade over 0.15 s.
- Very close up: small normal-map steps on the sleeves, one slightly frayed corner on the mission patch, thin lower lashes, and pale lower nostril rims in hard sunlight.
- The head turns inside the rigid helmet; keep extra procedural head rotation within about ±25 deg.
- In first person the torso blocks the view of the feet, as in a real suit. In `interact` and `kneel_scan` the hands sit low in the picture, so pitch the camera down by 0.25-0.55 rad.
- Dust is baked in a neutral grey-beige; there is no per-planet dust tint.
- `deliver.sh all` was not run end to end in one go; each step was run individually. AO baking and face painting take several minutes and up to about 1.8 GB RAM.


---
# ship

SHIP "KORMORAN": exterior delivered. Commit 23dde35 on main, own paths only, not pushed.

## Files
- /home/user/echolot/public/assets/ship/ship.glb: 7,376,492 B, 94,500 tris, 10 primitives. The viewer reported 19 draw calls including the shadow pass.
- /home/user/echolot/public/assets/ship/ship_lod1.glb: 612,372 B, 11,369 tris, 8 primitives.
- /home/user/echolot/tools/ship/canopy.json: 6 panes (side_L, quarter_L, centre, quarter_R, side_R, overhead). Corners are relative to cockpit_eye. Also has frame and glass depth and the interior envelope.
- /home/user/echolot/tools/ship/kormoran.blend: 4.1 MB, with textures packed at 2048.
- /home/user/echolot/tools/ship/: pipeline, entry point `make.sh <workdir>`. `check.mjs <glb>` prints meshes, clips, empties and extents. `shot.cjs <outdir> <views> /public/assets/ship/ship.glb [w h]` takes screenshots; the GLB path must be server-relative, not absolute.
- /home/user/echolot/credits/ship.md

Both GLBs use meshopt + WebP, so GLTFLoader needs `setMeshoptDecoder(MeshoptDecoder)`.
Textures:
- hull and mech: base and normal 4096, ORM 2048
- LOD: 1024, ORM 512

## Scale and orientation
- Metres, Y up, nose -Z, starboard +X, origin at hull centre. Root node is "kormoran" (LOD: "kormoran_lod1").
- Hull and engines run z -9.5 to +9.5 (19 m). Width over the fins is about 9.1 m. Top is y +2.71, belly y -1.42.
- **Foot contact plane is y = -3.000.** On flat ground, place the origin 3.0 m above it. The skinned extents measure -3.001 with gear down. Stowed gear stays inside the belly line (-1.416).

## Clips
The rest pose without any clip is gear DOWN, hatch closed, capsule doors closed.
| clip | duration | content |
|---|---|---|
| gear | 4.0 s | 0 = retracted, end = extended and locked; doors, legs, actuators |
| hatch | 5.0 s | door opens 0.3 to 2.4 s, ladder swings out and unfolds 2.1 to 5 s |
| capsule | 2.5 s | extra: belly doors for the probe/capsule bay |

- Use LoopOnce + clampWhenFinished, or scrub with `action.paused=true; action.time=t`. Play backwards to retract or close.
- For flight, hold gear at t=0.
- The LOD has gear and hatch only. Its ladder and capsule doors are not modelled.

## Nodes
Meshes: hull_static, mech_static, hull_moving and mech_moving (skinned), interior_dummy, interior_glow, canopy_glass, engine_glow, light_land, light_nav. Joints sit under "rig".
The skinned meshes animate far from their bind bounds. If they get culled wrongly, set `frustumCulled=false`.

Empties, local -Z = direction the exhaust or light leaves. **ship.glb only; the LOD has none, so read them from ship.glb.**
- eng_main_0..2: (-1.75, .12, 9.5), (0, .24, 9.5), (1.75, .12, 9.5), pointing +Z
- eng_lift_0..3: (±1.45, -1.33, -2.2), (±1.5, -1.33, 1.65), pointing -Y
- rcs_nose_{L,R}_{side,up,down}
- rcs_nosetop_{L,R}_{fwd,up0,up1}
- rcs_mid_{L,R}_{up,down}
- rcs_aft_{L,R}_{side,up,down,aft}
- light_land_0/1: (±.62, -1.21, -8.42), pointing down and forward
- light_nav_red (port), light_nav_green (starboard), light_nav_white
- light_hatch: floodlight aimed at the hatch
- eva_spawn: (-3.94, -3, -3.26), on the ground at the ladder, facing away from the ship
- cockpit_eye: (0, .95, -5.6)
- cam_target: (0, .15, -.6)
- foot_0..3: (∓2.72, -3, -5.45), (∓3.72, -3, 5.7), i.e. 0/2 port, 1/3 starboard
- capsule_bay: (0, -.55, 3.9), pointing down
- dock_port: (0, 2.23, -2.25), pointing up

## Materials
There are no custom shaders or uniforms; everything is standard glTF PBR.
- hull and mech: need an env map, because metals and gold foil look black without one.
- canopy_glass: transparent.
- engine_glow: emissive strength is 0. Raise `emissiveIntensity` with thrust. One material covers all main and lift engines, so clone it to drive them separately.
- light_land: emissive 0, switch on in code. The actual SpotLights must be added at the empties.
- light_nav: 3. interior_glow: 0.7.
- Hide interior_dummy, interior_glow and canopy_glass in first person if the cockpit model replaces them.

## Checked
- Clips, empties, extents and budgets were read from the finished GLBs with check.mjs.
- The finished ship.glb and LOD were rendered in Chromium/Three.js, and those runs reported no console or page errors.
- **From the final ship.glb file:** 3/4 front, planetshine, rear, belly, gear stowed, hatch closed.
- **From the same build before it was copied:** gear close-up, foot, hatch open, canopy.
- **Only on earlier builds:** intermediate gear and hatch poses, capsule doors, dock, top, side and front views, engine close-up, rear glow. Textures and hatch-door skin changed afterwards; the kinematics did not.
- Side-by-side with NASA photos (Atlantis nose, Discovery belly, Apollo 11 footpad) was done once, and I darkened the black tiles afterwards. Hatch fit, AO noise in the bays and the LOD dish mast were also fixed in this round.

## Known weaknesses
- `make.sh` has never been run end to end in one go. Every step was run separately. For the late hatch fix I copied the baked UV layout onto the rebuilt geometry with a scratch script instead of re-baking. A clean run will pack the mech atlas differently but should be self-consistent. It took well over an hour under today's load.
- engine_glow at the throat is a flat bright disc. It needs your plume and bloom to look right.
- Texel density is about 5 mm. The black/white tile border shows a fine stair-step within roughly 2 m, and small stencils are soft there.
- The chrome shock struts have cloudy dirt patches at close range.
- Footpads are bare dusty metal, not foil-wrapped like Apollo's.
- The cockpit interior seen from outside is a simple dummy. The airlock is only modelled as far as you can see through the hatch.
- The LOD is visibly faceted up close (bells, dock ring). I suggest switching beyond about 120 m; that distance is an estimate, not tested in the game.
- Frame rate was not measured on a real GPU, and the model has not been tested inside the game itself.


---
# props

PROPS: all requested assets are delivered and committed as `ec0e6cd` (not pushed). Total size is 39.2 MB.

`python3 tools/props/verify.py` reports 0 problems. It checks required nodes and clips, triangle budgets, texture size (max 2048) and node scale. It does not check looks, collision or frame rate.

## NOT TESTED
- No character has walked on the colliders of the cave or the crevice.
- No frame rate was measured. I only rendered stills in headless Chromium with software WebGL.
- Clips were only seen as single stills (`cabinet_open` open, `knock` mid-stroke). `switch_on` was never viewed.
- The final looks were judged in Three.js only. Cycles was used for baking, not for final comparison renders.
- I made direct photo comparisons mainly for Mars. The station, capsule and probe were judged without a photo beside them.

## FILES in /home/user/echolot/public/assets/props/
Triangle counts are visible / collider.

| File | MB | Tris |
|---|---|---|
| daedalus_station.glb | 2.87 | 55.0k / 140 |
| dipole_antenna.glb | 0.24 | 862 |
| nereus.glb | 2.83 | 53.1k |
| nereus_reef.glb | 2.68 | 59.7k / 686 |
| capsule.glb | 1.79 | 30.2k / 100 |
| capsule_interior.glb | 1.87 | 30.9k |
| knocker.glb | 0.77 | 9.1k / 80 |
| mars_overhang.glb | 4.72 | 61.9k / 7.4k |
| enc_crevice.glb | 3.59 | 51.8k / 8.9k |
| ice_ceiling_a.glb | 1.89 | 54.2k / 1.4k |
| ice_ceiling_b.glb | 1.91 | 49.0k / 1.4k |
| rocks_lunar.glb (8 rocks) | 2.32 | 12.9k |
| rocks_mars.glb (8) | 2.46 | 13.0k |
| rocks_basalt.glb (7) | 2.49 | 11.3k |
| rocks_ice.glb (7) | 2.58 | 11.4k |
| titan_cobbles.glb (8) | 1.49 | 13.0k |
| ice_blocks_chaos.glb (7) | 2.51 | 11.4k |
| lot_camp.glb | 2.26 | 38.3k |
| rover_tracks_c.webp / rover_tracks_n.webp | 0.18 | – |

`mars_overhang` is slightly over the 60k guideline.

Credits are in `/home/user/echolot/credits/props.md`. The pipeline is in `/home/user/echolot/tools/props/`: `fetch.py`, then `build_*.py`, then `verify.py`. `repack.mjs` recompresses without rebaking. Set `PROPS_WORK` to choose the work folder.

## GENERAL USE
- GLTFLoader needs MeshoptDecoder. Textures are WebP.
- Units are metres, Y up. Positions are plain float metres and mesh nodes have no scale, so `mesh.geometry` can go straight into an InstancedMesh.
- Hide every `collider*` mesh and use it for collision only.
- A mesh with several materials loads as a Group with children `name_1`, `name_2` and so on. Look nodes up by name and traverse. `rock`, `ice`, `blocks`, `core` and `cabinet_door` are examples.
- There are no custom shaders or uniforms. For the LEDs, animate `emissiveIntensity`.
- For the cave and crevice set `material.shadowSide = THREE.DoubleSide`. Without it I saw thin light slivers on the cave ceiling.

## PER ASSET
**daedalus_station**
- Front and cabinet face +Z.
- Nodes: `station`, `cables`, `cabinet`, `cabinet_stand`, `cabinet_door` (child `door_led`), `core` (child `core_glow`), `core_anchor`, `status_led`, `mast_top`, `collider_station`.
- Clip `cabinet_open` lasts 2.13 s; clamp it at the end.
- The core sits at (0.245, 1.42, 1.82). To remove it, reparent or hide `core`.
- The mast top is at (4.7, 6.4, -2.1). `cables` is a separate node reaching about 14 m out; drape it on the terrain or sink it.

**dipole_antenna**
- One mesh `dipole`, one material, about 2.6 m across and 1.29 m high.

**rover_tracks**
- RGBA colour plus normal map, 2.6 x 2.6 m. Travel runs along V, and it repeats in V only.

**nereus + nereus_reef**
- Place both at the same origin, the contact point with the ice ceiling. They hang towards -Y; the probe reaches y = -2.73. The readable side faces +Z.
- Nodes: `ping_led`, `sonar`, `probe_axis`; `nereus_reef`, `reef_colony`, `collider_reef`.
- The reef's outer rim is ragged and must sit inside the ice.

**capsule**
- Origin is the sphere centre, forward is -Z, skids end at y = -1.31.
- Nodes: `acrylic` and `acrylic_in` (transparent), `lamp_0..5`, `lamp_lenses`, `cabin_screens`, `eye`, `tether`, `collider_capsule`.

**capsule_interior**
- Origin is the pilot's eye, forward is -Z.
- `screen_0` (left) and `screen_1` (right) use material `screen`, 0.27 x 0.18 m (3:2), UV (0,0) at top left. Use a CanvasTexture with `flipY = false`.
- `window` and `condensation` are transparent. `lamp_0/1` are light positions; also `indicators`, `cabin_lamps`.

**knocker**
- Clip `knock` is a 1.6 s loop with the impact at 0.90 s; trigger sound and dust there. Clip `switch_on` is 0.2 s.
- Nodes: `hammer`, `switch`, `indicator`, `strike_point`. The panel faces +Z, and it stands 1.62 m high with its antenna.

**mars_overhang**
- The mouth faces +Z and the interior is at negative z. Origin is the ground at the dripline centre.
- Nodes: `rock`, `floor`, `talus`, `mat_anchor_0..5` (local -Z points out of the wall), `floor_center`, `collider`.
- Reduce ambient light inside. The floor edge dips below ground so it blends into terrain.

**enc_crevice**
- The surface is at y ≈ 0. The ramp starts at (-1.6, 0, 31) and descends towards -Z to about (1.8, -23.2, -25).
- It needs a hole in the terrain of about |x| < 10, |z| < 34. The model covers ±17 x ±41 m.
- Nodes: `path_0..6`, `fan_anchor_00..21`, `vent_0..3`, `ice`, `blocks`, `collider`.
- The ramp averages about 23°, so the walk controller must allow at least 30–35°.

**lot_camp** (`tools/props/build_lotcamp.py`)
- One atlas (2048), parts as separate nodes, each with its origin on the ground: `derrick` (deck top y=0.32, shaft opening 3.44 m square around the origin, front with step and sign faces +Z, winch at -Z, rope at x=z=0), `gate_l`, `gate_r` (beams under the capsule, x = ±0.72), `shelter` (4.9 m, airlock at +X), `crate_a`, `crate_b` (open), `reel`, `rtg`, `dish` (loose antenna), `collider_derrick`, `collider_shelter`.
- With `capsule.glb` inside: capsule origin at y = 1.66, turned by 180° so that the dome faces the step.

**ice_ceiling_a/b**
- 60 x 60 m seen from below; place at 60 m spacing without rotation.
- For the edge pairs I measured (a and b mixed), edge heights differ by about 4 cm on average and 16 cm at most. Overlap tiles by about 0.1 m.
- Nodes: `ceiling`, `brinicles`, `platelets` (transparent), `brinicle_tip_0..3`, `graze_0..7`, `collider`.

**Rock sets**
- Nodes `rock_i` and `rock_i_lod1`, about 1 m in size, all at the origin, ground contact at y = 0. Counts per set are in the table.
- At most 1500 / 150 triangles per rock, one material per set.
- `rocks_lunar` and `rocks_basalt` include real Apollo sample scans.

## KNOWN WEAKNESSES
- **Mars cave:** real Murray Buttes rock has finer laminae and more rubble.
- **Enceladus walls:** large facets show up close. Translucency is only painted in; there is no subsurface scattering.
- **Reef:** some dark self-shadow spots under grazing light, and the tubes are static.
- **Station foil:** slightly blocky within about 1 m. The small print on the Nereus plate is barely legible because it is aged.
- **ice_blocks_chaos:** texture is soft at large scale, so add a detail normal above about 4 m.

## MACHINE NOTE
The box ran out of memory several times. My crevice build was one of the processes killed (I re-ran it). At about 23:53 UTC a 3.4 GB Python process that I could not attribute was also killed, along with Chrome instances. If another agent's job vanished around then, that is the likely cause.

None of my processes are still running.


---
# music_sfx

MUSIC_SFX: delivered and committed (own paths only, not pushed). Checked by measurement and spectrogram only. Nobody has listened to it, and it is not wired into the game.

## Files
- `/home/user/echolot/public/assets/audio/music/`: 25 files, 36.7 MB
- `/home/user/echolot/public/assets/audio/sfx/`: 129 files, 5.3 MB
- Total is 41.98 MB against the 42 MB limit, so there is no headroom left.
- `/home/user/echolot/src/audio/AudioEngine.ts` and `/home/user/echolot/src/audio/manifest.json`. `manifest.json` is generated, do not edit it by hand.
- `/home/user/echolot/credits/audio.md`: source URL, author, licence and changes per file
- `/home/user/echolot/tools/audio/`: pipeline (`fetch_samples.sh`, then `build_all.sh`; set the working directory with env `MSFX`)
- Test: `node tools/audio/test.cjs [-v]`. It has its own static server and needs a Node version with `module.stripTypeScriptTypes` (ran on 22.24).
- Listening page: `node tools/audio/test.cjs --serve`, then open the printed address.

## Music IDs
Loops (seconds, KB):

| ID | s | KB |
|---|---|---|
| menu | 115.2 | 1508 |
| orbit_earth | 144 | 1872 |
| cruise, stem `base` | 144 | 1906 |
| cruise, stem `tension` | 144 | 1279 |
| moon | 115.2 | 1726 |
| venus | 115.2 | 1454 |
| mars | 144 | 1765 |
| jupiter | 144 | 1642 |
| europa_surface | 115.2 | 1567 |
| europa_dive, stem `base` | 144 | 1779 |
| europa_dive, stem `singer` | 144 | 1620 |
| saturn_enceladus | 144 | 1936 |
| titan | 144 | 1708 |
| uranus_silence | 96 | 1343 |
| triton_base | 115.2 | 1766 |
| homecoming | 115.2 | 1493 |
| optional_worlds | 115.2 | 1530 |

- **Scenes** (one-shot, mute the loop completely): nereus_reveal 86.4 s, triton_finale_answer 110.4 s, triton_finale_listen 110.4 s, credits 216 s.
- **Stingers** (duck the loop to the given factor): discovery 12 s (0.35), objective 7.2 s (0.6), life_found 14.4 s (0.3), crash 9.6 s (0.15).

All music runs at 75 BPM in 3/4. One bar is 2.4 s, which is one heartbeat period. Beat offsets within the bar: lub 0.0, dub 0.4, third (Enceladus) 1.6, deep (Titan) 2.0 s. The code exports them as `HEARTBEAT`.

Leitmotif: A4 G4 E4 A3 plus an answer note. The answer finale and homecoming are written to resolve it to D.

## SFX IDs, by preload group
Base names with variants pick a random one and never repeat the last. Use `name_1` and so on for a specific variant.
- **ship**
  - Loops: engine_main_loop, engine_lift_loop, engine_atmo_loop, cruise_loop, cabin_loop, avionics_loop, entry_loop
  - One-shots: rcs(4), creak(4), dust_hit(5), gear_extend, gear_retract, touchdown, dock_clunk, hatch
- **foot**
  - step_regolith, step_ice, step_rock, step_sand, step_mars, step_titan (5 each)
  - jump, land, suit_cloth(4), airlock_out 8.6 s, airlock_in 8 s, core_pull
- **suit**: breath_calm_loop, breath_exert_loop, suit_fan_loop
- **env**: wind_mars_loop, wind_titan_loop, wind_venus_loop, wind_jupiter_loop, geyser_loop, ice_crack(6; 1-3 are cracks, 4-6 are groans)
- **dive**: underwater_loop, capsule_motor_loop, melt_loop, bubbles(3), nereus_ping
- **creature**
  - singer_call(5), grazer_scrape(4), floater_breath(3), film_resonance_loop, fan_shimmer_loop
  - choir_1 to choir_5 = A3 D4 E4 G4 A4. No random variant, address them by number.
- **signal**
  - pulse_lub, pulse_dub, pulse_third, pulse_deep
  - signal_1_loop to signal_5_loop are the receiver versions, 9.6 s each: 1 lub+dub, 2 +third, 3 +deep, 4 +fourth voice, 5 +choir. No random variant.
- **ui**
  - ui_move, ui_select, ui_back, ui_map, ui_objective, ui_warn, ui_caution, scan_loop, scan_confirm, switch(4)
  - radio_static_loop, radio_on, radio_off

## Usage
```ts
const audio = new AudioEngine('assets/audio/');   // voices are read from ../voice/<id>.webm
await audio.unlock();                             // inside a user gesture
await audio.preload('ship');                      // group, 'stinger', or a music id
audio.setMedium('cabin');                         // suit_vacuum | suit_air | water | menu
audio.setMusic('cruise', { fade: 4, stems: { tension: 0 } });
audio.setStem('tension', 0.8);
const eng = audio.loop('engine_main_loop', 'eng'); // starts silent, so set gain
eng.set({ gain: throttle, rate: 0.9 + 0.2 * throttle, lowpass: 6000 }); eng.stop(0.5);
audio.play('step_regolith', { gain: 0.9, pan: -0.1 });
audio.setMusic('homecoming'); await audio.playOneShotMusic('triton_finale_answer');
const sec = await audio.voice('line_id', { radio: true }); // 0 if the file is missing
```
- **Extras beyond the spec:**
  - `pulse()` returns bar, phase and lub/dub/third/deep envelopes 0..1, for syncing light and creature motion to the music.
  - Also: `onVoiceEnd`, `isVoicePlaying`, `preloadVoice`, `unload(group)`, `stopOneShots`, `stopAllLoops`, `getVolumes`, `getMedium`.
- **Scenes:** call `setMusic(next)` before or during a one-shot scene, because the current loop fades back in when the scene ends.
- **Timing:** loops and scenes start on the shared bar grid, so up to 2.4 s late. Stingers start at once.
- **Radio:** `voice(..., { radio: true })` adds band-limiting, static and squelch in the engine. If the voice files already contain a radio effect, leave it off.
- **Loops:** always play them through the engine. The files contain 0.5 s of pre- and post-roll, and the engine smooths the seam after decoding.
- **Memory:** the engine keeps about 3 large music tracks decoded.

## Checked
- All 154 files decode in Chromium through the engine, 0 bad. Loop seams passed the click test after decoding.
- The API run logged only the expected warnings for deliberately missing IDs. `tsc` reports no errors in `src/audio`.
- Medium switching: wind is silent in `suit_vacuum` and audible in `suit_air`. The engine drops about 13 dB from cabin to vacuum.
- Masters before Opus: loops -20 to -23 LUFS (uranus_silence -29, stem layers down to -23.5), scenes and stingers -19 to -21. True peak is -2.4 dBTP or lower. I did not re-measure true peak after encoding.
- Tuning is centred within about 1 cent.
- I did several review-and-fix rounds. Fixes included minor-second clashes, sub-only heartbeats that small speakers would lose, hum, UI clicks, a periodic artefact in the cabin air, and one truncated file.

## Known weaknesses
1. **No listening test.** Musical feel, breathing realism, creature character and the balance between SFX and music need a human ear. The `--serve` page is made for that.
2. **Not tested in the game or under Vite.** Another agent's dev server held the project lock, so I used my own server and did not bypass the lock. Voice playback, ducking and `getVoiceLevel` were not tested with a real voice file, only the missing-file case.
3. **Bitrates below the requested 96 kbps** to meet the size limit: europa_dive_singer and cruise_tension 72, jupiter and uranus_silence 80, moon and triton_base 88. SFX run at 40-80.
4. **A rebuild will not match exactly.** I improved the harmony code late and re-rendered only some tracks. The others (e.g. mars, saturn_enceladus, homecoming, credits, both finales) would come out slightly different. `fetch_samples.sh` and `build_all.sh` were only syntax-checked, never run end to end.
5. **Remaining musical compromises:** a few short passing semitone overlaps (mars, saturn_enceladus, cruise, homecoming, finale), and a semitone cluster of about 5 s in the credits climax. Solo strings are sampled, so exposed cello lines may sound sampled.
6. **Licence note:** everything is CC0 or my own synthesis, except the University of Iowa samples (cello, tamtam, cymbals). They have no formal licence; their site says they may be used "for any projects, without restrictions". I dropped one footstep collection because its licence was not documented.

---
# geo_rocky

geo_rocky: all 25 solid bodies are delivered and committed as 6cdffed (own paths only, not pushed).

CHECKED
- All 25 color.ktx2 pass `ktx validate` and decode back to the source albedo.
- All height and site files have the right length. All 8 site borders meet the global grid with a 0.0 m step (checked before the final height rounding, which adds at most half a height step).
- I compared lit globes with spacecraft photos for most bodies. Some late rebuilds were judged without a photo beside them.
- NOT tested: the final files in the game engine or a browser.

SIZE
- My body folders are 92.2 MB including the color_lo.webp files; the 95 MB budget is met.
- `public/assets` is 228 MB in total, above the 160 MB target in PLAN.md. That needs a decision from you.
- If you need more from me: the moon and mars height.bin files are 11.3 and 8.0 MB. Halving them to 2048x1024 saves about 14 MB.

FILES (/home/user/echolot/public/assets/bodies/)
- manifest.json: 25 entries plus `_format`
- <id>/color.ktx2, <id>/height.bin, <id>/site_<name>.bin, titan/sea.webp
- /home/user/echolot/tools/geo_rocky/: pipeline. fetch.sh lists all downloads, and the build order is at its end. Set GEO_WORK to the work folder. I tested that the URLs respond; I have not run a full rebuild from an empty folder.
- /home/user/echolot/credits/geo_rocky.md

id | radius m | colour width, MB | albedoScale | height width, MB, scale, offset
moon | 1737400 | 8192, 5.99 | .36 | 4096, 11.31, 5, 805
mars | 3396190 | 8192, 3.22 | .8 | 4096, 8.03, 8, 6505
mercury | 2439400 | 4096, 1.65 | .42 | 2048, 2.68, 5, -467
io | 1821460 | 4096, 1.19 | 1 | 2048, 1.97, 5, 5901
europa | 1560800 | 4096, 1.59 | 1 | 2048, 2.26, 2, 6
ganymede | 2632345 | 4096, 1.53 | 1 | 2048, 2.37, 5, 240
callisto | 2410300 | 4096, 1.55 | .75 | 2048, 2.50, 5, 52
titan | 2575000 | 4096, 1.02 | .5 | 2048, 1.40, 2, -337
enceladus | 252100 | 4096, 1.08 | 1 | 2048, 2.52, 2, -226
miranda | 235800 | 4096, 1.17 | 1 | 2048, 2.92, 2, 1771
triton | 1353400 | 4096, 1.18 | 1 | 2048, 2.52, 2, 86
The 14 minor bodies have 2048 colour (0.08-0.43 MB) and 1024 heights (0.72-0.84 MB): phobos, deimos, mimas, tethys, dione, rhea, iapetus, ariel, umbriel, titania, oberon, charon, pluto, ceres. Their values are in the manifest. Always read scale and offset from there.

HOW TO USE
- Global maps are equirectangular: u=(lon+180)/360, v=(90-lat)/180, first row = north, pixel-centred.
- Colour is sRGB ETC1S with mipmaps. True linear albedo = texture_linear * color.albedoScale.
- Some mip chains stop 1-2 levels before 1x1 (io, titan, miranda, phobos, tethys, dione, rhea, iapetus). Use the number of levels in the file.
- Heights are gzip little-endian Int16: metres = value*scale+offset, relative to `radius`.
- Sites are a gnomonic tangent plane, row 0 = north, east right: dir = normalize(R*up + x*east + y*north). Height is also relative to `radius`.
- Titan: `seaLevel` is -950 m. The global sea floor is at -970 m. In sea.webp, 255 = liquid.
- ceres, phobos and deimos heights contain the full non-spherical shape. Do not add flattening on top.

SITES: name | centre lat, lon | size km / res | landing lat, lon, height m | mean / max slope around landing
moon daedalus | -5.9, 179.4 | 30.72/1024 | -5.8124, 179.1797, -77.9 | 1.4/3.9 deg
mars candor | -5.78, -69.45 | 46.08/1536 | -5.9741, -69.4416, -4018.4 | 5.8/12.9
mercury raditladi | 27.05, 118.3 | 40.96/1024 | 26.7534, 118.0396, -130.8 | 1.1/2.3
europa conamara | 9.22, 86.6 | 30/1024 | 9.5161, 86.22, 117.9 | 7.8/20.3
enceladus damascus | -80.6, 74.1 | 20.48/1024 | -79.531, 77.3907, -507.0 | 5.3/13.9
titan ligeia | 76.5, 112.6 | 30.72/1024 | 76.6153, 112.0824, -941.1 | 1.7/3.7
triton southcap | -50.0, 1.5 | 30.72/1024 | -49.777, 1.3299, -184.0 | 0.7/1.9
miranda verona | -18.3, -12.2 | 49.152/1024 | -14.55, -13.8289, -1197.7 | 2.1/4.8
- damascus also has `fissureAxis` (3 lat/lon points along the fissure).
- Landing spots for candor and verona CHANGED in this last pass. Read `landing` from the manifest. A search in src/ for the old numbers found nothing hard-coded.
- The conamara landing spot is on rough ice, right at the edge of the outer 15 % blend zone. Check how the ship settles there.

REAL OR MODELLED
- Measured terrain: moon, mercury, mars, enceladus, titan (coarse, 2 px/deg), pluto, charon, ceres, phobos.
- Heights estimated from photo shading: io, europa, ganymede, callisto, triton, mimas, tethys, dione, rhea, iapetus, miranda, ariel, umbriel, titania, oberon. Feature positions are real, heights are estimates. Io's 15 tallest mountains and the large Saturn-moon basins are modelled from published values.
- Filled synthetically: the north of the Uranian moons and Triton, the south of Pluto and Charon, and polar gaps on the Galilean moons. Deimos is fully procedural.
- Site detail: verona's scarp, triton southcap and ligeia's hills are modelled. So is the finest detail of most sites.

LICENCES
- I replaced two inputs late. The HRSC Mars blend is CC BY-SA, so candor now uses MOLA plus CTX. The Corlies Titan topography states no licence, so Titan now uses the Cassini GTDR data.
- Still open: the CTX mosaic (Murray Lab, Caltech) is freely published with a citation request but names no formal licence. Only derived heights ship, no image.
- For callisto, ceres, the Titan ISS and GTDR data, Viking/TES Mars and the Europa detail mosaic I could not view the licence field. They are NASA mission data distributed by USGS, and the credits file says so.

KNOWN WEAKNESSES
- Titania and Oberon are soft from close up, because the Voyager source is no better. I added the named craters of Umbriel, Titania and Oberon at their IAU positions and sizes; their brightness is my approximation.
- Titan has a faint wedge-shaped dark patch around Kraken Mare. Haze should mostly hide it.
- The edge of Mars' north polar cap is slightly speckled.
- Natural colours are approximations, not calibrated measurements.

ALSO CHANGED
- I regenerated color_lo.webp for titan, umbriel, titania and oberon with tools/terrain/color_lo.py (another agent's script), because they were older than my final maps. That script's default work path still points to this session's scratch folder.

---
# cockpit

COCKPIT: finished and committed (2 commits, last b5dd3e8, only my own paths, not pushed). Not yet wired into the game.

URGENT, machine-wide: the disk hit 0 bytes free at about 02:36 UTC and one of my commands failed. It now has about 305 MB free. I deleted only my own scratch files. Files other agents wrote around then may be truncated.

## Files
- /home/user/echolot/public/assets/ship/cockpit.glb: 7.03 MB (budget 12), 123,618 triangles (budget 130k), 22 primitives = 22 draw calls (budget 25). Needs MeshoptDecoder; textures are WebP.
- /home/user/echolot/src/entities/cockpitScreens.ts: 47 kB; tsc reports no errors for this file.
- /home/user/echolot/credits/ship_cockpit.md
- /home/user/echolot/tools/cockpit/: make.sh (pipeline), shot.sh (views), pages.cjs (display dump), leaks.py (hole test), view.html/view.ts (test bench), preview.py (Cycles preview)

## Model facts
- Metres, origin = pilot's eye, forward -Z, Y up. No animation clips; moving parts are rotated in code.
- Nodes: cockpit (root), screen_0..screen_5, btn_gear, btn_lights, btn_cruise, btn_caution, btn_master, throttle, stick, plumb, glass, flood_lamps, cabin_panel, cabin_detail, cabin_paint, cabin_quilt, cabin_blanket, cabin_canvas.
- Pivots: throttle (-.405,-.470,-.262), stick (.405,-.490,-.262), plumb (-.345,.372,-.632).
- Screens: 0 flight attitude, 1 navigation, 2 systems (right wing), 3 surface/landing, 4 mission/radio (left wing), 5 Horcher. Left to right: 4, 0, 1, 3, 2.
- Light map 1280 px on TEXCOORD_1 in the occlusion slot, sqrt-encoded: R = daylight through the windows, G = flood lamps, B = displays. Alpha of the panel base texture = legend mask, NOT transparency. Both only look right with the CockpitRig shader patch.

## Usage
```ts
const screens = new CockpitScreens();            // optional scale, default 1.2 = 768 px wide
const rig = new CockpitRig(gltf.scene, screens); // attaches screens, patches materials
screens.setObjective(text, hint); screens.setRadio(who, text);
screens.power = 0..1;                            // below ~0.8 shows the boot self-test
screens.update(dt, telemetry);                   // paints at most one canvas per frame
Object.assign(rig.lamps, { gear, lights, cruise, caution, master }); // 0..1
// in late(), after placing the root:
rig.update(dt, { refLum: g.pipeline.refLum, sunDir, sunColor, accel, stick: {x,y,z}, throttle });
```
- accel = felt acceleration in ship axes (on the ground: g upwards); it drives the plumb bob.
- Tuning: screens.brightness .6, rig.flood, rig.legends, rig.lampLevel .55, rig.nightDim .85. Displays and lamps follow the measured exposure (see `EYE` in cockpitScreens.ts), so they look equally bright by day and night.
- Optional telemetry: slope, hSpeed, targetDir, hullTemp.
- Exports: ShipTelemetry, RigInput, LampName, fmtDist, fmtSpeed, fmtTime.

## What you must do when integrating
1. Hide the whole ship.glb in cockpit view. With only interior_dummy, interior_glow and canopy_glass hidden, the hull pokes into the cabin (seen in my combined test). I saw no ship part through the windows that would be missed.
2. flight.ts has eye (0,1.1,-6.2), but cockpit_eye in ship.glb is (0,.95,-5.6). Place the cockpit root at the eye point without shake/sway, so the head moves inside the cabin.
3. At pitch 0 and FOV 62 the bottom rows of the displays are cut off. Suggest a default head.pitch of about -0.06 to -0.1 (not tested).
4. Load B612 Mono 400 and 700, otherwise the displays use a fallback font.

## Checked
- Several rounds in Three.js (software renderer, 960x540): Earth orbit in sun, lunar surface, dark cabin; forward, down, up, left, right, behind, plus close-ups. Exposure copies the game's metering formula. No page errors, WebGL error 0.
- Compared by eye with NASA photo jsc2011e067676 (Shuttle glass cockpit). The Orion photos and s135e007350 were collected as references, but I did no side-by-side with them in the final rounds.
- Hole test: 0 leaks from the eye point at 0.2 deg steps. With the head moved 4-5 cm, 2 tiny slivers remain (yaw 25, yaw 105).
- Displays dumped for cruise, atmospheric entry with warning, landed, and boot. The overlaps this showed are fixed and re-checked.

## Not checked
- Frame rate on a real GPU, and behaviour inside the actual game.
- make.sh was never run end to end in its final form. I ran its steps one by one; only its syntax is checked. It needs network access for the ambientCG and xatlas downloads.

## Known weaknesses
- Invented display values with no telemetry behind them: cabin pressure, cabin temperature, CO2, bus voltages, electrical load, chamber pressure, and nozzle temperature (derived from throttle). Extend ShipTelemetry if they should be real.
- The hatch is modelled, but from the seat the pilot's own headrest largely covers it.
- Panel micro-labels are readable zoomed in, not at 960 px in the normal view.
- Switches, warning matrix and the small panel meters are static; only the 6 screens, 5 lamps, stick, throttle and plumb bob are live.
- cabin_detail (switches, guards) casts no sun shadow, to save cost; contact shadows are painted.
- Night cabin lighting is fairly even, with less contrast than the Shuttle photo.
- Sunlight is limited by an analytic window test that assumes the canopy.json panes. If the canopy changes, PANES and PANE_SUM in cockpitScreens.ts must follow.

## Licences
- Textures: ambientCG (CC0) and own work.
- Labels rendered from Barlow Condensed and B612 Mono (SIL OFL 1.1, only as bitmaps). OFL is not on your PD/CC0/CC-BY/MIT/Apache list; the font files are not in my deliverables.
- Reference photos are not shipped. No real logos.