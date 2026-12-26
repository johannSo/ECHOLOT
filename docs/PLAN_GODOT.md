# ECHOLOT → Godot 4.8 (C#): porting plan

> **For agentic workers:** REQUIRED SUB-SKILL: use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task by task. Tick the boxes (`- [ ]`) as you go.
> Read `PLAN.md` §3 and `docs/ENGINE.md` first. They remain the contract for axes, units and system behaviour. This file only says what changes.

**Goal:** the complete game (story m0–m10, both endings, free roam, German and English, co-op for 2–4) as a native desktop game that plays the same and looks at least as good as the browser version.

**Architecture:** all simulation, story, networking and audio mixing go into a plain .NET library without Godot, tested against data recorded from the TypeScript game. A thin Godot project draws it, plays it and takes input. One `CompositorEffect` replaces the whole screen pipeline.

**Tech stack:** Godot 4.8 (.NET build, Forward+), .NET 10 / C# 14, xUnit, NVorbis (MIT). Node and the existing `node_modules` for asset conversion and reference data.

**Status:** approved; phases A to E are built (C to E without a graphics card; reviewed on pc afterwards, see section 10; details in `godot/cloud/reports/solo.md`). Gate 1 is still open. Next: phase F. Facts marked *(spike)* are assumptions that Task A4 must prove first.

---

## 1. Decisions

| # | Decision | Why |
|---|---|---|
| 1 | **Desktop only**: Linux and Windows first, macOS if someone can test it | Godot's documentation says C# projects cannot be exported to the web |
| 2 | **The browser version stays** and is not changed | It is the reference for every comparison, and still the way to play by link |
| 3 | **New code lives in `godot/` in this repo**, on branch `godot-port` | Source, assets and reference data stay side by side |
| 4 | **Port, not redesign**: same system names, events, ids, numbers, texts and save fields | Otherwise the old game cannot serve as the test |
| 5 | **Own `DVec3`/`DQuat` in doubles; official Godot build** | Everything is already drawn relative to the camera, so a custom double-precision engine build gains nothing |
| 6 | **No Godot physics.** Own triangle BVH | The game only uses `closestPointToPoint`, `raycastFirst` and one `shapecast` |
| 7 | **Own audio mixer in C#**, output through `AudioStreamGenerator` | The graph is small (gain, filter, pan, convolution, compressor, clipper), needs exact timing on the 2.4 s bar, and stays testable without a sound card |
| 8 | **Post-processing stays ours** (atmosphere, exposure, bloom, AgX, FXAA); Godot's is off | The look depends on it, and the exposure drives gameplay visuals such as the cockpit displays |
| 9 | **Co-op comes last.** Over the internet through a **small relay on the user's VPS**, at home directly to the host's computer. Both speak the existing `/__crew` protocol | No router settings for players; the relay only forwards messages, every player still runs their own game. `hosted` (claude.ai) and `tab` make no sense on the desktop |

**Not in scope:** new content, VR, consoles, mobile, Steam integration, cross-play with the browser version, importing browser saves.

**What would make this a failure:** a port that runs but is slower or uglier than the browser version on the same computer. Gate 1 exists to find that out early.

## 2. What has to be ported

| Part | Source | Size | Target | Difficulty |
|---|---|---|---|---|
| World, maths, height function | `src/world`, `src/core` | 125 KB | Core | Low: pure maths |
| Flight, walking, diving, combat | `src/game` | 280 KB | Core | Medium |
| Story, missions, radio | `src/story` without `crew/` | ~175 KB code + 140 KB JSON | Core | Medium: async order matters |
| Rendering | `src/render` | 347 KB | Game | **High** |
| Ship, astronaut, sites, creatures | `src/entities` | 721 KB | Game | **High**: more than half of the shader code is here |
| Interface | `src/ui` | ~170 KB + CSS | Game | Medium: DOM becomes Control nodes |
| Audio | `src/audio` | 98 KB | Core + thin output | Medium |
| Co-op | `src/crew`, `src/story/crew` | ~490 KB + ~295 KB | Core + Game | High, but well tested |
| Assets | `public/assets` | 271 MB | converted | Low |

About 285 KB of this is GLSL: 63 `ShaderMaterial`s and 23 mentions of `onBeforeCompile` (patches to three.js materials).

**Assets, as measured:**
- All 32 GLBs require `EXT_meshopt_compression`, which a third-party test found Godot 4.7.2 cannot load. They must be unpacked.
- `enc_fan.glb` (`_AFAN`) and `eur_grazer_*.glb` (`_ARIG`) carry custom vertex attributes that would be lost on import. They must be renamed.
- 28 KTX2 maps (Basis) can probably stay as they are *(spike)*.
- 598 WebM/Opus files become Ogg Vorbis, cut to the exact `start`/`end` from `manifest.json`, so that loops have no gap.

## 3. Architecture

```
godot/
  Echolot.sln
  core/     Echolot.Core.csproj    no Godot reference. Namespaces: Maths World Game Story Crew Audio
  tests/    Echolot.Tests.csproj   xUnit, reads ../goldens
  relay/    Echolot.Relay.csproj   console program around Core's relay, Dockerfile
  game/     project.godot, Echolot.Game.csproj    Render Entities Ui Input AudioOut
            shaders/*.gdshader(inc), shaders/post/*.glsl
            assets/                generated, in .gitignore
  goldens/  reference data from the TypeScript game (committed, small)
  tools/    assets.mjs · goldens/*.ts · shots.mjs · compare.py · gpu-lock.sh
```

**The seam** is exactly what `tests/storysim.ts` already fakes to run the story without a browser: terrain, UI, sites, dive scene, pipeline state. Those fakes become C# interfaces:

```csharp
public interface IGameSystem { string Name { get; } Task Init(); void Update(double dt); void Late(double dt); void OnRef(string from, string to); }
public interface ITerrain  { double HeightAt(in DVec3 dir); double Altitude(in DVec3 p); DVec3 NormalAt(in DVec3 p, double eps); int Pending { get; } bool NearReady { get; } }
public interface IUi       { void Subtitle(string who, string text, double s); void Objective(string? text, string? hint); void Prompt(string id, string? text, PromptOpts? o);
                             void Marker(string id, MarkerDef? m); void Notify(string text, string kind); Task Title(string big, string? small, double s);
                             Task<string> Choice(string q, IReadOnlyList<ChoiceOption> o); Task Fade(double to, double s, Rgb? color); void Letterbox(bool on); void Hud(bool on);
                             Task Credits(); void OpenMap(); void OpenLog(string? id); bool MenuOpen { get; } }
public interface ISite     { DVec3 Origin { get; } DQuat Quat { get; } DVec3? Anchor(string name); object? Call(string api, params object[] args); }
public sealed class PipelineState { /* fade, hurt, exposureBias, sceneGain, contrast, refLum, expMin, expMax, resetExposure …: the public fields of pipeline.ts */ }
```

**Frame order** stays as in `Game.step`: input → world → all `Update` → camera fixed → lighting → all `Late` → terrain, sky → render. A single Godot node calls it from `_Process`; no other node has its own game logic.

**Async story code.** The missions are `async` functions, and the order of their continuations is part of the behaviour. Therefore:
- `GameTask` provides a single-threaded `SynchronizationContext`, drained in order after every tick, like browser microtasks.
- Every `TaskCompletionSource` uses `RunContinuationsAsynchronously`. No `Task.Delay`, no `Task.Run` in story code. Waiting runs on game time.
- `CANCEL` becomes `StageCancelled : OperationCanceledException`.

**Rendering rules** (binding for everyone who writes shaders):
1. `U.*` from `shared.ts` become `global uniform`s with the same names. The lamp arrays become `uLampPos0/1` and so on. The post effect gets the same values in one uniform buffer.
2. Direct sunlight goes into `light()` as `SPECULAR_LIGHT += radiance * ATTENUATION`, using `uSunColor` and not `LIGHT_COLOR`. Everything else goes into `EMISSION`. This keeps the original formulas and still receives Godot's shadows *(spike)*.
3. Godot's standard materials get the same light level through calibration: a white surface facing the sun at 1 AU must have luminance 10/π = 3.183.
4. Vulkan's screen Y runs the other way: `rayDir()` flips it, once, in `depth.glslinc`.
5. Depth stays `near/z`, 0 = infinity. No shader writes `DEPTH`.
6. Exactly one light in the scene, the sun. The two lamps are uniforms that every lit shader reads (`shaders/globals.gdshaderinc`), because Godot's spotlights fail without a far plane (S1). Models use our own `shaders/standard.gdshader`, never Godot's `StandardMaterial3D`. Everything else glows through emission.
7. The post effect has two parts (S4). Before Godot's transparent pass: atmosphere and the former `ScreenPass`es water 5, plumes 8, squall 9, clouds 10. After it: ship effects 14, visor 90, bloom, meter, final, FXAA. Transparent things are drawn between them and appear in front of clouds.
8. In C#, always `GetColorTexture(false)` and `GetDepthTexture(false)`. Without the argument the multisampled texture comes back.
9. Depth is resolved by us (sample 0). Godot's average is wrong at every outline.

**Terrain** keeps its design: a quadtree, 1536 tile layers in texture arrays, one draw call per mesh step. The five per-tile vectors move into a small data texture that the vertex shader reads by `INSTANCE_ID`. A second, shadow-only mesh carries the tiles outside the view. The workers become threads.

## 4. How we know it is right

| What | Reference | Passes when |
|---|---|---|
| Planet positions | 32 bodies at 5 dates | relative error ≤ 1e-9 |
| Terrain height | 11 bodies, 500 points, spacing 0.3 / 5 / 100 m | ≤ 1e-6 m |
| Terrain tiles | 2 tiles per body | ≤ 1e-3 m, normals ≤ 0.002 |
| Whole story | `godot/goldens/story-*.json.gz` (16 runs: both endings, four styles, two languages) | same events in the same order; each stage's duration within 0.5 s |
| Co-op | the suites of `tests/crewunit` and `tests/crewsim` | same assertions as today |
| Audio | offline render of the real score | loudness within 1 LU per scene, no clicks, no peaks over −1 dBTP |
| Picture | 40 fixed views from the browser version, 1280×720 | mean luminance within 10 %, then judged side by side by eye |
| Speed | frame times of the browser version on the same computer | see gates |

The checksums in `solo.json` cannot be compared directly, because `Math.sin` may differ in the last digit between JavaScript and .NET. A3 therefore records the values themselves. three.js also draws from `Math.random` for its object ids; in the reference data those calls have a generator of their own, so C# only has to repeat the calls of the game code.

## 5. Phases, time and gates

This computer has 8 threads, 15 GB of memory and an **Intel UHD 620**. So at most four agents work at once, and only one Godot or browser window renders at a time (`tools/gpu-lock.sh`). That, more than writing code, sets the pace.

| Phase | Result | Agents | My running time |
|---|---|---|---|
| A Groundwork | Tools, assets, reference data, six risks tested | 2 | ~1 h |
| B Moon slice | Wake up, fly, land, walk to the station | 3–4 | 2–3 h |
| **Gate 1** | **You play it. Go on or stop** | | *your time* |
| C Full simulation | Whole story runs without graphics | 2 | 1–1.5 h, mostly alongside D |
| D Worlds | All planets, sites, creatures, dive, ship | 4 | 2–3 h |
| E Interface and audio | All menus, map, log, music, sound | 2 | 1–1.5 h, partly alongside D |
| F Integration | Full playthroughs, visual matching, speed | 2–3 | 2–3 h |
| **Gate 2** | **Solo game complete. You play it through** | | *your time* |
| G Co-op | 2–4 players, online through the VPS or at home | 3 | 2–2.5 h |
| H Release | Linux and Windows builds | 1 | ~0.5 h |

**Total: about 9.5–13.5 hours of running time**, not counting your play sessions, usage limits or downloads. The largest uncertainty is the GPU work in B and F.

**Gate 1, measured on this computer** at the quality level "mittel", 1280×720, in the four views that exist by then (cockpit in orbit, landing, Moon on foot, station):
- Frame time up to 1.15× the browser version: go on.
- 1.15× to 1.5×: go on only if a profile shows where the time will come from.
- Over 1.5× with no clear fix: stop. Ship the browser version in Electron instead. Loss: about 4 hours of running time.

---

## 6. Global constraints

- Godot 4.8-stable .NET build; `net10.0`; `Nullable` and `TreatWarningsAsErrors` on. No packages beyond NVorbis and xUnit.
- `Echolot.Core` never references Godot. A test checks this.
- True positions are always `DVec3`. Conversion to `Godot.Vector3` happens only in `Place(node, truePos)`, after subtracting the camera.
- `Math.random` becomes `g.Rng` (mulberry32, as in `tests/baseline/env.mjs`), called in the same order.
- No allocations per frame in `Update`, `Late` or the audio thread.
- Every visible text goes through `L(de, en)`. Event names, ids and JSON fields stay unchanged.
- Quality levels stay `niedrig`, `mittel`, `hoch` with the values from `quality.ts`.
- Nothing in `src/`, `public/` or `tests/` is changed. New exporters go into `godot/tools/`.
- One commit per task on `godot-port`, plain messages, no AI attribution. No push without being asked.

## 7. Review focus

Things the browser hid from us, most likely first. Each has a test in the named task.

1. **Quitting mid-stage and continuing** resumes at that stage, with nothing lost (C2).
2. **No sound device, or headphones unplugged**: the story keeps running, since voices and beat must not wait for a dead audio clock (E2).
3. **Losing focus, resizing, changing monitor**: mouse is released, no jump in view, render targets are rebuilt (F1).
4. **First sight of a new shader** must not freeze the game: materials are warmed up behind the loading screen (F3).
5. **Very low frame rate** (10 fps): `dt` is capped at 0.1 s, and ship and walker don't fall through the ground (B5, B6).

---

## 8. Tasks

Every task follows the same cycle: write the named tests, see them fail, port the listed files, see them pass, commit. Steps are only spelled out where something else is needed.

Commands used throughout:
```bash
dotnet test godot/tests --filter <Name>                                   # logic
godot/tools/gpu-lock.sh godot --path godot/game -- --shot <view> <out>    # one picture
python3 godot/tools/compare.py <web.png> <godot.png>                      # prints luminance ratio, writes side-by-side
```

### Phase A: groundwork

#### A1: Toolchain and empty solution
**Files:** create `godot/Echolot.sln`, the three `.csproj`, `game/project.godot`, `tools/gpu-lock.sh`; extend `.gitignore` by `godot/game/assets/`, `godot/game/.godot/`, `bin/`, `obj/`.

- [x] Install .NET 10 through mise, and the official Godot 4.8 .NET build with export templates into `~/.local/share/godot`. Neither needs root. (Arch currently packages 4.7.2 without C#.)
- [x] Project settings: Forward+, tonemap Linear, Godot's glow, fog, SSAO and TAA off, physics tick unused, V-sync on.
- [x] Test `CoreHasNoGodotReference`: no assembly referenced by `Echolot.Core` starts with `Godot`.
- [x] `dotnet test godot/tests` passes; `godot --headless --path godot/game --quit` exits with 0.

#### A2: Asset conversion
**Files:** create `godot/tools/assets.mjs`. **Produces:** `game/assets/**` with the old relative paths.

- [x] GLB: read with `@gltf-transform/core` and `MeshoptDecoder`, remove meshopt, `dequantize()`, rename `_AFAN`/`_ARIG` to `TEXCOORD_2` (plus `TEXCOORD_3` for components 3–4), write.
- [x] Audio: `ffmpeg` to Ogg Vorbis q6, 48 kHz, cut to `start`/`end`; voices likewise. Rewrite `manifest.json` with `start: 0`.
- [x] Copy KTX2, WebP, `.bin` and JSON unchanged; unpack `.gz`; fonts from `node_modules/@fontsource`. Leave out the old web bundles (`*-<hash>.js` and similar) in `public/assets`.
- [x] Check: the script counts inputs and outputs per type and fails on any difference. A second run changes nothing.

#### A3: Reference data
**Files:** create `godot/tools/goldens/{ephemeris,height,tiles,atmosphere,flight,eva,story,wire,score}.ts`, `godot/tools/shots.mjs`; output in `godot/goldens/`.

- [x] One JSON per area as in §4. `story` reuses `tests/storysim.ts` with seed 12345 and writes readable values: both endings; styles `normal`, `auto`, `ruhig`, `eilig`; de and en; ship and figure position every 10 s.
- [x] 40 views from the browser version at 1280×720, "mittel", film grain off, dynamic resolution off: 4 orbit, 11 surfaces × 2, 7 sites, 3 cloud, 2 dive, 2 cockpit. Each with its settings in `views.json`, so Godot can recreate it.
- [x] Frame times (median and 95th percentile over 20 s) for eight of them: cockpit in orbit, Moon landing, Moon on foot, Daedalus station, Mars cave, Jupiter clouds, Europa dive, Triton ice. Real GPU, visible window. Into `web-perf.json`.
- [x] Check: two runs of the logic exporters give identical files.

#### A4: Six risks, tested before anything is built on them
**Files:** `godot/game/spikes/` (deleted after Gate 1); results into section 10 of this file. Each spike ends in *works* or *fallback*.

| # | Question | Works when | Fallback |
|---|---|---|---|
| S1 | One camera with near 0.05 and far 1e13? | No flicker at 1 m, 10 km and 1e9 m in one picture, spotlights still work | Draw bodies beyond 1000 km scaled down and moved closer |
| S2 | Shadows inside our own lighting (`light()` rule)? | White surface reads 3.183 ± 1 %, black shadow, same with a standard material | Own shadow map from the terrain height patches, plus Godot's for models |
| S3 | Post effect with resolved depth, 2×/4× MSAA and coverage in alpha? | Atmosphere stage runs, no dark seams at the horizon | Edge detection from depth only |
| S4 | Transparent creatures *after* the clouds? | Floater visible in the Jupiter cloud, correctly hidden behind nearer things | Second viewport using last frame's depth |
| S5 | Do KTX2, unpacked GLB, morphs, skins and `TEXCOORD_2` import correctly? | Vertex counts and attribute ranges match the source | Load GLB data in C# ourselves |
| S6 | What does an empty Forward+ frame plus our post effect cost on the UHD 620? | ≤ 6 ms at 1280×720 | Fewer stages at "niedrig"; try the Mobile renderer, which also supports post effects |

- [x] Run all six, write down numbers and pictures. **If S2 and S6 both fail, stop and report before Phase B.**

### Phase B: Moon slice

#### B1: Maths and world
**Port:** `core/math.ts`, `core/events.ts`, `core/i18n.ts`, `core/settings.ts`, `world/{bodies,places,looks,world}.ts` → `core/Maths/`, `core/World/`.
**Produces:** `struct DVec3`, `struct DQuat` (three.js conventions), `Rng(uint seed).Next()`, `Events.On/Emit`, `World.Update/SetRef/Convert/BodyPos/BodyQuat/SunE`.

- [x] Tests: `Ephemeris_MatchesWeb`; `Convert_RoundTrip` (Earth → Moon → Earth, ≤ 1e-3 m); `Rng_MatchesMulberry32` (first 1000 values exact); `Settings_BrokenFile_GivesDefaults`.
- [x] Settings and saves are JSON in `user://`, written to a temporary file and then renamed.

#### B2: Height function and tiles
**Port:** `world/height.ts`, `world/terrain.worker.ts` → `core/World/{HeightField,TileBuilder,TileWorkers}.cs`.
**Produces:** `HeightField.Height(x,y,z,spacing)` with `Alb`, `Rock`, `Pad`; `TileBuilder.Build(TileJob) → TileData`; `ScatterCell`.

- [x] Tests: `Height_MatchesWeb` (11 bodies), `Tile_MatchesWeb`, `Height_ThreadSafe` (four threads, one instance each, same result), `Tile_Under8ms`.
- [x] Mind `Math.imul`, `|0` and `>>>`: use `unchecked` `int`/`uint`. This is where a port usually drifts.

#### B3: Render core
**Port:** `render/{shared,pipeline,atmosphere,env,sky,quality,csm}.ts`, `Game.lighting` → `game/Render/{Globals,EcholotPost,Atmosphere,EnvSky,StarSky,SunLight,Quality}.cs`, `shaders/post/*.glsl`.
**Produces:** `EcholotPost : CompositorEffect` with `AddStage(int order, IPostStage s)`; `PipelineState` in both directions, including last frame's measured exposure.

- [x] Stages: atmosphere → compose → added stages → bloom → meter → final (AgX) → FXAA. The final stage writes inverse-sRGB values, because Godot encodes sRGB afterwards.
- [x] Sun: `DirectionalLight3D`, four splits. The environment is a sky shader with radiance size 64, refreshed only on change, as in `env.ts`.
- [x] Tests: `Atmosphere_CpuMatchesWeb`; `WhitePlane_Is3183`; `Agx_MatchesWeb` (32 grey and colour steps, ≤ 1/255).
- [x] Views `orbit_earth_day`, `orbit_earth_limb`: luminance within 10 %.

#### B4: Terrain and rocks on the Moon
**Port:** `render/{terrain,rocks,chunk}.ts` → `game/Render/{Terrain,Rocks}.cs`, `shaders/{terrain,rocks}.gdshader`, `shaders/surf.gdshaderinc`.
**Produces:** `Terrain : ITerrain`, `SunLit(p)`, `FarShadow` uniforms, `Rocks.Nearest/Exclude/Push`.

- [x] Tests: `Terrain_CollisionEqualsMesh` (200 points, ≤ 2 cm at the finest level); `Quadtree_NeighboursBalanced`; `Terrain_NoHolesDuringDescent` (100 km to 2 m in 40 s, no missing tile under the camera).
- [x] Views: Daedalus from 50 km, 1.2 km straight down, and 2 m at low sun.

#### B5: Flight and ship
**Port:** `core/input.ts`, `render/assets.ts` (loading and releasing models and maps), `game/{shipState,flight,shipSystems,cruise,guide}.ts`, basic parts of `entities/{shipView,ship/exterior,ship/cockpit,ship/chase}.ts`.
**Produces:** `ShipState`, `Flight`, `Cruise`, `Guide`, `GameInput.Held/Pressed/Look/Axis/Virtual`.

- [x] Tests: `Flight_MatchesWeb` (60 s scripted input on the Moon, position ≤ 0.5 m); `Autoland_TouchesDownBelow2ms`; `Flight_At10Fps_DoesNotPassGround`; `Cruise_EarthToMoon_SameDuration`.
- [x] Cockpit displays are static here; the real ones come in D8.

#### B6: Walking
**Port:** `game/eva.ts`, `entities/{astronaut,footprints,antenna}.ts` → `core/Game/{Eva,TriBvh}.cs`, `game/Entities/{Astronaut,Footprints}.cs`.
**Produces:** `TriBvh.RaycastFirst/ClosestPoint/ShapeCast`, `Eva` as described in `ENGINE.md`.

- [x] Tests: `Bvh_MatchesBruteForce` (1000 rays, 1000 points); `Eva_MatchesWeb` (from `eva_sim.ts`); `Eva_At10Fps_StaysOnGround`; `Feet_SlideUnder2cm` (from `astro_sim.ts`).

#### B7: Story runtime, m0 and m1
**Port:** `story/{story,ctx,radio,lines,log,logbook,prop,barks,carry}.ts`, `missions/mond.ts`, `game/{interact,scan,receiver}.ts`, `entities/sites/{index,common,daedalus}.ts`; a small HUD (subtitle, objective, prompt, marker, fade, title). Voices through a plain `AudioStreamPlayer` for now.
**Produces:** `GameTask`, `Ctx`, `Story`, `Radio`, `SiteBase`.

- [x] Tests: `GameTask_OrderIsFifo`; `Stage_Cancel_StopsAllWaits`; `Story_M0M1_MatchesWeb` (event list identical through the end of m1).
- [x] The bot (`autoplay.ts`, only what m0–m1 need) plays the slice in the real game without errors.
- [x] **Gate 1:** measure the four views, fill in section 10, hand over a playable build. *(On pc; the laptop's numbers and the decision are the user's.)*

### Phase C: full simulation (no graphics)

#### C1: Remaining systems
**Port:** `game/{machines,posts,ice,jolts,storm,dive}.ts`. Split each into logic (Core) and picture (Phase D).
- [x] Tests: port the assertions of `tests/action_{ice,kit_check,machines,posts,storm}.ts` one to one, with the same names.

#### C2: All missions
**Port:** `missions/{inneres,jupiter,saturn,aussen}.ts`, `story/{free,poi,schuerfer,autoplay}.ts`.
- [x] Tests: `Story_Full_MatchesWeb` for both endings, four styles, two languages; `Save_EveryStage_Resumes` (save, new process, continue: same next event); port `action_story*.ts`.
- [x] A full run must take under 60 s, so that it can run after every merge.

### Phase D: worlds (after Gate 1, four at a time)

Each task ends with its views within 10 % luminance and a side-by-side sheet for judging by eye. The sections of `ENGINE.md` on each system are the specification.

| Task | Port | Extra check |
|---|---|---|
| D1 Bodies | `render/{bodies,globe,gas,earth,rings,ring,sun,aurora}.ts` | No colour jump between distant globe and terrain while descending |
| D2 Clouds | `render/clouds.ts`, `entities/cloudlife.ts`, `creatures/{index,types,gltfgeo,venus_filament,jup_floater,rhythm,hair,flesh}.ts` | `Density_MatchesWeb` (CPU, 500 points); S4 confirmed with real animals |
| D3 Weather and particles | `render/{plumes,squall,flurry,bolt,sparks,icechunks,tracks}.ts` | `PlumeDensity_MatchesWeb` |
| D4 All surfaces | `looks.ts` and `terrain` styles for the other ten bodies, `rocks` sets | One view from orbit and one from the ground for each |
| D5 Rock sites | `sites/{candor,ligeia}.ts`, `creatures/{mars_mat,tit_film}.ts` | Cave light from `candor_occ.bin`; walking in the cave without getting stuck |
| D6 Ice sites | `sites/{icekit,conamara,damascus,verona,triton_feld}.ts`, `creatures/{enc_fan,tri_choir}.ts` | All anchors within 5 cm of the browser version |
| D7 Dive | `entities/dive/*`, `creatures/{eur_singer,eur_grazer}.ts`, the picture part of `game/dive.ts` | Turning point `m5_reveal` runs in full; ≤ 1 M triangles |
| D8 Ship and gear | `entities/{cockpitScreens,schuerfer,visor}.ts`, `render/labelsEn.ts`, `ship/{fx,ground,exterior,cockpit}.ts`, pictures of `posts`, `machines` | Displays readable at 1280×720 in both languages |

**D8, displays:** they are drawn with Canvas 2D today. A class `Canvas2D` with the same methods (`FillRect`, `Arc`, `Stroke`, `FillText` …) on top of Godot's `_Draw` in a `SubViewport` keeps the 53 KB of drawing code almost line by line. The same class serves `dive/cabin.ts`, `exterior.ts` and `rings.ts`.

### Phase E: interface and audio

#### E1: Interface
**Port:** `ui/*` → `game/Ui/`: `Shell`, `Hud`, `Markers`, `Menus`, `MapView`, `LogbookView`, `PhotoMode`, `CreditsView`, `KeysView`; colours and fonts from `style.css` into one `Theme`.
- [x] Tests: `Ui_AllTextsFit` (every screen, de and en, at 1280×720, 1920×1080 and 2560×1080, no clipped label); `Ui_KeyboardOnly` (every menu reachable without a mouse); flow as in `tests/ui-flow.mjs`.
- [x] Changing the language no longer restarts the page: rebuild the UI and return to the main menu.

#### E2: Mixer
**Port:** `audio/{AudioEngine,spaces}.ts` → `core/Audio/{Mixer,Biquad,Convolver,Limiter,Clip,Spaces}.cs`; `game/AudioOut/MixerOutput.cs`.
**Produces:** `Mixer.Render(Span<float> stereo)`; `Play/Loop/Voice/StopVoice/NextBar/Epoch` as in the old engine.
- [x] 48 kHz, own thread, about 60 ms of buffer. Music streams through NVorbis, short sounds are decoded on load. Convolution in FFT partitions (the longest room is about 3.4 s).
- [x] Tests: `Loop_NoClickAtSeam`; `Biquad_MatchesWebAudio` (five frequencies, ≤ 0.1 dB); `Mixer_NoAllocations`; `Mixer_10msBlock_Under2ms`; `NoDevice_ClockKeepsRunning` (without output the time follows the game clock and the story goes on).

#### E3: Sound direction
**Port:** `audio/{score,director,foley,action,heart}.ts`.
- [x] Tests: `Score_MatchesWeb` (sequence of music states over the whole story, from `score_story.mjs`); loudness per scene as in §4.

### Phase F: integration

#### F1: Playthroughs
- [ ] The bot plays m0–m10 in the real game: both endings, German and English, styles `normal` and `auto`. No exception, no missing text, no leg without a marker (`legs.mjs` rules).
- [ ] Tests: `FocusLoss_ReleasesMouse`; `Resize_WhileFlying`; window to full screen and back in every mode.
- [ ] Memory stays below 3 GB, and returns to within 200 MB of its starting value after visiting all 11 surfaces.

#### F2: Visual matching
- [ ] All 40 views side by side. Order: exposure, then sun and shadow, then colour, then detail. At most three rounds per view; whatever still differs goes on a list for you.

#### F3: Speed
- [ ] Profile the eight reference views. Target: at most the browser version's frame time at every quality level, 95th percentile included.
- [ ] Warm up all materials behind the loading screen (as in `warm.ts`). Test: no frame over 100 ms on the first visit to any site.
- [ ] Port dynamic resolution (`Game.adapt`) unchanged.
- [ ] **Gate 2:** you play the solo game through.

### Phase G: co-op

#### G1: Shared state without a network
**Port:** `crew/{types,session,wire,check,clock,keys,card,track,body,scale,hash,index,seats,brawl,icecrew,ropes,repair,finds,help,pings,mark,capsules}.ts`, `net/loop.ts`, `story/crew/*`.
- [ ] Tests: `Wire_MatchesWeb` (recorded packets, byte for byte); 100,000 broken packets without an exception; the suites `story`, `tor`, `trouble`, `faelle` and `kampf` with 2, 3 and 4 players.
- [ ] `Solo_Unchanged`: `Story_Full_MatchesWeb` still passes.

#### G2: Network
**Port:** the relay from `start.mjs` and `net/lan.ts` → `core/Crew/Net/{Relay,RelayLink}.cs`. One relay class, used twice: inside the host's game (home network) and as `godot/relay/` on the VPS.
**Produces:** `Relay(RelayOptions)`, `RelayLink : ILink`, `openNet(Online | Home)`.

- [ ] **Online (default):** the player types only the five-letter code. The relay address is built in as `wss://<name>/__crew` and can be changed in the settings, so a new address needs no new build.
- [ ] **At home:** join by address and code. The host's game listens on the network only once a ship has been opened to others.
- [ ] Limits from `CREW.md` 3.7 remain: 6 KiB per message, 8 per room, 60 messages/s, checked `Host` and `Origin`. On the VPS additionally: at most 128 connections, and 10 failed joins per minute and address, so that codes cannot be guessed.
- [ ] The version check exists already (`PROTO` and `contentHash` in `check.ts`): port it, with a message saying who has to update.
- [ ] Relay unreachable: say so within 10 s and offer "at home". Solo play never contacts the relay.
- [ ] The relay stores nothing and logs neither names nor messages.
- [ ] Tests: port `tests/relay.mjs`; `Relay_RejectsCodeGuessing`; `Relay_Restart_PlayersReturn` (same seats within 15 s); the C# client also works against the old `start.mjs`.

#### G2b: Relay on the VPS
**Files:** `godot/relay/{Program.cs,Dockerfile}`, a short guide in `godot/relay/README.md`.
- [ ] Container listens on one local port; the existing reverse proxy ends https and forwards WebSockets. Memory limit 128 MB, since the server has little to spare; `restart: unless-stopped`; health check at `/healthz`.
- [ ] Load test before deployment: 16 crews of four at full rate stay under 128 MB and a quarter of one core.
- [ ] **Deploying needs the user's go-ahead and a subdomain.** Until then everything is tested against a local container.
- [ ] After deployment: two computers on different internet connections (for example one on a phone hotspot) play m0–m1 together.

#### G3: Pictures and interface
**Port:** `crew/{figure,figures,suit,lamps,heads,cabincrew,tags,sound}.ts`, `crew/ui/*`.
- [ ] Three game windows on one computer play m0–m1, then a machine fight and the ending together.
- [ ] Not testable here, and to be said openly: a real second computer, and Windows firewalls.

### Phase H: release
- [ ] Export presets for Linux x86-64 and Windows x86-64, including `*.bin`, `*.json`, `*.ktx2` and the German and English voices. Target ≤ 600 MB.
- [ ] Start the exported Linux build in an empty home directory and let the bot play m0–m1. The Windows build needs a Windows computer: yours or a friend's.
- [ ] README (de and en), `CREDITS.md` extended by Godot, .NET and NVorbis, third-party licences in the package.

---

## 9. Risks, worst first

1. **Too slow on the UHD 620.** Forward+ costs more at rest than WebGL. S6 and Gate 1 catch this after about 4 hours at most.
2. **Shaders look almost right.** 285 KB of GLSL, much of it tuned by eye against reference photos. Protection: fixed views, luminance check, then your eye.
3. **`CompositorEffect` is marked experimental.** Stay on 4.8 until release; no engine update midway.
4. **Story order drifts** through C#'s async behaviour. Protection: `GameTask` and the full event comparison after every merge.
5. **Shadows.** The browser version has its own three cascades, refreshed at different rates. Godot decides for itself, so distant shadows may cost more or look different.
6. **Memory while working.** Several agents, Godot and a browser in 15 GB: hence at most four agents, and the GPU lock.

## 10. Results of the spikes and gates

*Filled in by A4, B7 and F3.*

### Decisions made while building

Built on "pc" (GTX 1080, i7 X 980, 12 threads, no AVX, 24 GB). "This computer" and "UHD 620" elsewhere in this file mean the laptop, which stays the minimum spec.

- **A1:** The game assembly is called `Echolot` (`game/Echolot.csproj`), because Godot looks for a solution with the same name as the assembly.
- **A1:** .NET comes from dnf, Godot and its export templates from the official 4.8 release.
- **A1:** All code is compiled with optimisation in every configuration, so that speed tests mean something.
- **A1:** `tools/offscreen.sh` runs Godot and the browser on an invisible display with the real GPU.
- **A3, A4, Gate 1:** Frame times measured on "pc" only show regressions. S6 and the 1.15× / 1.5× limits need the laptop, so they are measured there at Gate 1, for both versions.
- **B1:** Bodies, places and looks are exported from the TypeScript as JSON (`tools/worlddata.mjs`) and embedded in Core, so no number is retyped. The class is `WorldModel`, because the namespace is already `World`.
- **B1:** JavaScript's `toFixed` rounds exact ties up, .NET to the even digit. `Loc.Dec` follows JavaScript.
- **A2:** Ten KTX2 maps lacked their smallest mip levels, which Godot refuses; the converter repeats the smallest one. Loops carry a `seam` value that the mixer (E2) must apply. Only models and fonts are imported, everything else is read raw.
- **A2, S5:** `game/import/pack_pictures.gd` compresses the pictures inside models (BC1/BC3/BC5 with mip levels) while importing. The import shrinks from 527 to 232 MB and the export from 789 to about 480 MB (calculated). KTX2 maps are marked as linear, otherwise Godot unpacks them; shaders read colour maps with `source_color`.
- **A3:** 41 views, because the Moon needs three. Every fourth cockpit frame of the browser version is about three times as long as the others, so Gate 1 compares the 95th percentile as well as the median.
- **A3:** The ground of Callisto has a step of about 5.5 m near 14.0° N, 56.0° W in the browser version. The port has it too.
- **A3:** The old test bench gets stuck in the Europa dive with the styles `auto` and `eilig`. The exporter adds a small autopilot, described in each story file; C2 needs the same one.
- **B2:** The browser version keeps crater-wall roughness between calls of the height function, so a height there can depend on the call before. The port starts every call clean. That makes it thread-safe and keeps collision and picture equal. Heights still agree within 1e-9 m.
- **B2:** Far shadows have a thread of their own with low priority.
- **B5–B7:** The shared frame loop, input and interfaces are in `core/Game/`. `GameTask` is an awaitable type of its own instead of .NET's `Task`, because every `await` must take exactly one turn, as in JavaScript.
- **B2:** A tile takes 1.9 ms (seen from orbit) to 8 ms (finest level) on one thread of pc's processor from 2010. The speed test warms up first and judges the lower quartile.
- **B6:** Feet may slide up to 2.3 cm in two of twelve test walks (Mars uneven, Titan running), exactly as in the browser version. Two small faults of the browser version are not copied: the lost downhill vector near obstacles, and the golden visor that stays invisible in third person.
- **B5:** After a crash the ship stands on the ground at once; the browser version leaves it 2.5 m deep for one frame.
- **B5:** Free look is on the right mouse button, as the in-game help says. The browser version tests for the middle button by mistake.
- **A4:** The measured results and code patterns are in `godot/game/spikes/RESULTS.md`. S1 to S4 work. Rules 6 to 9 in section 3 follow from them.
- **S6:** Open until Gate 1. Rough estimate from raw computing power: about 11 ms on the UHD 620 at "niedrig", over the limit of 6 ms. So every full-screen pass is kept lean from the start, and the exposure meter becomes a compute pass (it alone takes 1.0 of 1.7 ms on pc). S2 works, so the rule "stop if S2 and S6 both fail" does not apply.
- **A4:** Godot rarely hung while quitting in early spike runs. Cause unknown; watch for it in the real game.
- **A4:** The Mobile renderer is no way out for the UHD 620: its depth has only 24 bits, which is zero at planetary distances.
- **B3:** The light at the camera (sun, sky, ground, planetshine) agrees with the browser version within 1e-9 in all 35 comparable views.
- **B3:** Checks that need the engine run with `--check <Name>`. Any engine error during a check counts as a failure.
- **B3:** After changes to shaders import with `godot/tools/import.sh`. `godot --import` does not notice changed `.glslinc` files and keeps the old shader without an error.
- **B3:** The whole picture chain takes 0.34 to 0.63 ms at "mittel" and 0.17 to 0.19 ms at "niedrig" on pc. The resolution is changed with Godot's `Scaling3DScale`.
- **B4:** Shadow casters are up to three times coarser than in the browser version, because Godot redraws every split in every frame. At most 0.11 % of the pixels change visibly.
- **B4:** Uploads and running jobs follow the frame time instead of a fixed number per frame, so the ground keeps up at 10 fps too.
- **B4:** The brightening near the Earth from `clouds.ts` (+35 %) came early, because the story starts there.
- **B5:** All six cockpit displays are ported already (planned for D8), with at most one redrawn per frame. The browser version's slow cockpit frames are gone.
- **B5:** The browser version computes flood light and lit lettering for the cabin walls, but a naming mistake (`cpFlood`/`cpFlood0`) keeps them from showing. The port matches the visible look; `WallLights = 1` in `CockpitRig.cs` would switch them on.
- **B6:** Old boot prints at the station lie flat; in the browser version they stand upright by mistake.
- **B7:** Prompts no longer cover the subtitle while landing in the outside view (they do in the browser version).
- **Quitting:** Godot 4.8 sometimes hangs in its own shutdown on Wayland, and quitting while loading could corrupt memory (cause open). On Linux the game therefore saves, frees its own resources and ends the process directly. Windows uses the normal shutdown with a watchdog, untested. `tools/quit.sh` repeats the test.
- **Export:** `tools/build.sh Linux|Windows` makes the package. Models that our own code reads get a second file `.geometry`, because an export only holds what Godot made of them.
- **B7:** A game is a `GameSession`. "To the main menu" and a change of language drop it and build a new one, like the page reload of the browser version.
- **B7:** Setting up the antenna (`posts`) and the machine on the Moon belong to phase C, so the slice goes straight from the landing to the station.
- **Gate 1:** `--perf` measures the four scenes from the same start states as `tools/webperf.mjs`. Most frames are drawn without being shown, because Wayland does not always allow switching V-sync off.
- **B3, review:** The shadow grid is fixed to the ground, so shadow edges no longer flicker while the camera moves. Shaders that take positions from `MODEL_MATRIX` must subtract `uScene`.
- **B4, review:** The ground is warmed up while loading (`GroundWarmUp`). Before, the picture froze for almost a second at the first touchdown.
- **B7, review:** Returning to the main menu left 150 MB behind each time; the check `SessionsComeAndGo` now guards against that.
- **B3:** Godot rounds the shadow map at "mittel" up from 3072 to 4096. Kept, because it only makes shadows finer; a candidate if the laptop is too slow.
- **B3:** White surfaces are 3 % darker than the 3.183 of S2, because three.js r188 calculates that way. The check `WhitePlaneIs3183` expects the browser version's value.
- **Export:** The very first start compiles shaders and pauses once for 1.6 s on pc when the picture first appears. The second start has no frame over 100 ms up to the first task. F3 deals with the rest.
- Agents work in checkouts of their own; every branch is merged after a review.

- **From phase C on:** The code is written in cloud sessions, one branch `cloud/<task>` per task, at most four at once. Order, rules and environment are in `godot/cloud/README.md`. Cloud machines have no graphics card, so engine checks, pictures, speed (F1 to F3), both gates and the release are done on pc and the laptop, with `godot/tools/review.sh` before every merge.
- Shaders are checked without a display by `ShadersCompile` and `PostShadersCompile`; the import itself is silent about mistakes in `.glsl` files.

- **Threads:** Shaders and fonts of the project are loaded with `Assets.Keep` and never let go. Loaded again just while .NET released them, they made every seventh run of `SessionsComeAndGo` fail ("Handle is not initialized").
- **Threads, open:** When sessions end while loading, Godot now and then reports "Attempting to use an uninitialized RID" on the main thread. The cause lies in the engine's handling of things created on several threads. About 2,900 such sessions ended without a crash. Ruled out: Godot's own materials inside the models. Its own background loader makes it worse, and loading models on the main thread only makes it rarer but costs 129 ms at the station. The check reports the error as known.

### Phases C to E: review on pc

All 41 views taken with the graphics card, compared with the browser version and looked at one by one.

- 40 views lie within 2.7 % of the browser version's brightness. `site_damascus` is a fifth brighter with an exposure of its own, because the recorded one lags behind the pulsing fans; with the recorded one it is 0.999. `review.sh` takes it that way now.
- **Shadows on open ground differ in Miranda, Ganymede and Europa, and the port is right.** The true shadows, calculated from the heights by following a ray from each pixel to the ground and on to the sun, agree with Godot. The browser version shows dark streaks on Ganymede and Europa that nothing casts, and patches of sun on Miranda inside the shadow of a ridge. So do not "correct" the port there.
- Ligeia: the drawn-out glitter and the dark lower edge came from the software renderer. With a graphics card the view is at 0.998.
- Open: a faint patch of fine stripes on the ground at the lower right of `enceladus_ground`. Cause not examined.
- Nobody has listened to the sound yet.

Frame times of the exported package on pc, measured as at Gate 1 (median / 95th percentile in ms; browser version from `web-perf.json`):

| Scene | Godot "mittel" | Browser "mittel" | Godot "niedrig" |
|---|---|---|---|
| Cockpit in orbit | 2.0 / 2.1 | 4.2 / 10.5 | 0.9 / 1.0 |
| Moon landing | 2.2 / 2.5 | 3.9 / 10.1 | 1.1 / 1.3 |
| Moon on foot | 2.8 / 2.9 | 3.5 / 4.3 | 1.2 / 1.3 |
| Daedalus station | 2.7 / 2.8 | 3.4 / 4.1 | 1.1 / 1.3 |
| Mars cave | 3.3 / 3.6 | 3.9 / 4.9 | 1.4 / 1.6 |
| Jupiter clouds | 2.2 / 2.3 | 2.5 / 3.5 | 1.0 / 1.1 |
| Europa dive | 2.5 / 2.7 | 3.0 / 3.9 | 1.5 / 1.6 |
| Triton ice | 3.8 / 4.0 | 4.5 / 5.6 | 1.6 / 1.7 |

The four scenes of Gate 1 take 0.1 to 0.3 ms longer than then at "mittel". The laptop decides, as before.

### Gate 1: frame times on pc

1280×720, 20 s per scene, quiet machine, exported build against the browser version. Median / 95th percentile in ms.

| Scene | Godot "mittel" | Browser "mittel" | Godot "niedrig" | Browser "niedrig" |
|---|---|---|---|---|
| Cockpit in orbit | 1.7 / 1.8 | 4.2 / 10.5 | 0.8 / 0.9 | 2.7 / 7.0 |
| Moon landing | 2.1 / 2.3 | 3.9 / 10.1 | 1.0 / 1.2 | 3.1 / 7.7 |
| Moon on foot | 2.5 / 2.7 | 3.5 / 4.3 | 1.1 / 1.2 | 2.8 / 3.6 |
| Daedalus station | 2.5 / 2.7 | 3.4 / 4.1 | 1.1 / 1.2 | 2.8 / 3.5 |

That is 0.40 to 0.74 times the browser version's median at "mittel". These numbers do not decide the gate: that takes the same measurement on the laptop, where a slow graphics chip shares its memory with the processor.

## 11. Open points for you

My assumption applies unless you say otherwise.

1. **Desktop only is fine**, because the browser version stays available.
2. **Weakest computer to support:** this one (UHD 620), at "niedrig" to "mittel".
3. **Co-op stays in**, but last. Dropping it saves about 1.5–2 hours.
4. **Windows testing:** you or a friend have a Windows computer.
5. **Subdomain for the relay:** needed only in phase G.

Decided: internet co-op runs through a relay on your VPS.
