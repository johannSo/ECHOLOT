# ECHOLOT in Godot: working notes

The plan is `docs/PLAN_GODOT.md`; axes, units and system behaviour are fixed by `PLAN.md` §3 and `docs/ENGINE.md`.
`src/`, `public/` and `tests/` are the reference and are never changed.

## Layout
`core/` simulation without Godot · `tests/` xUnit · `game/` the Godot project · `goldens/` reference data from the browser version · `tools/` scripts

## Commands (from the repository root)
```bash
dotnet test godot/tests --filter <Name>             # logic
dotnet build godot/Echolot.sln                      # everything
node godot/tools/assets.mjs                         # fills godot/game/assets (needed once, and after asset changes)
godot/tools/import.sh                               # import after new assets or changed .glsl/.glslinc files
godot/tools/gpu-lock.sh godot/tools/offscreen.sh godot --display-driver wayland --path godot/game -- --shot <view> <out.png>
godot/tools/gpu-lock.sh godot/tools/offscreen.sh godot --display-driver wayland --path godot/game -- --check <Name>
```
- `gpu-lock.sh` lets only one Godot or browser window render at a time. Hold it only while rendering, never while building.
- `offscreen.sh` gives the window an invisible display on the real GPU. Frame times for the gates are measured in a visible window instead.
- `--check` runs one of the tests that need the engine and exits with 0 or 1.
- `--autoplay auto --watch` lists long frames and the pipelines compiled in them.

## How the picture is built
- `Main` builds the `GameCore` and calls `Step`. `Render/RenderHost` is its `IFrameHost`: camera, sun, global uniforms, then every `IRenderPart` in the order it was added. New parts get their own class and are added in `Main`; they do not change `RenderHost`.
- The camera stands at (0, 0, 0). Nodes are moved only with `RenderHost.Place(node, truePos)`.
- Only in the engine's own space the camera stands up to a few metres beside the origin (`RenderHost.Shift`, `uScene`), so that Godot's shadow grid lies still on the ground (`core/World/ShadowGrid`, check `ShadowsStandStill`). In shaders: `vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene`, own positions in view space are `mat3(VIEW_MATRIX) * vRel`, and shadow passes need `VIEW_MATRIX * vec4(vRel + uScene, 1.)`.
- Shaders include `shaders/globals.gdshaderinc` (light, lamps) and work in scene axes with the camera at 0, see above. Own lighting: everything but the sun goes to `EMISSION`; the sun goes to `SPECULAR_LIGHT` in `light()`, times `ATTENUATION`. Values from `fragment()` reach `light()` through varyings. Avoid names Godot already uses (`E`, `PI`, `TAU`).
- Models: `await ModelMaterials.Load("props/x.glb")` gives a copy with our materials (variants of `shaders/standard.gdshader`, the look of three.js). A material with effects of its own names a shader for its material name; that shader includes `standard.gdshaderinc` and gets the same maps.
- three.js casts shadows with the back of things. Models with open walls need `CastShadow = DoubleSided`, or the sun shines through.
- Pictures drawn at run time (cockpit displays): `Render/Canvas2D` has the methods of the browser's canvas, `Render/MipPicture` keeps the result with mip levels.
- `dev/ship.tscn` repeats scenes recorded by `tools/shipweb.mjs` in linear light, `dev/compare_hdr.py` compares them number by number.
- Ground: `core/World/TileTree` and `RockField` decide (no Godot), `Render/Terrain` and `Render/Rocks` draw, `Render/Surface` loads and frees. Materials that lie on the ground include `shaders/surf.gdshaderinc` (reflection, light from the sky, far shadows) and take the look with `Terrain.ApplyLook`.
- No body has a ground shader of its own: `core/World/GroundLook` packs the entry of `looks.json` into uniforms (checked against `goldens/looks.json`). `Terrain.Materials` (`Render/GroundMaterials`) owns every material made of the ground. Places take theirs there: `Make(Patch/Cave, face)`, `MakeCliff(face, turn, look, edge)`, back with `Drop`; it keeps them in step with the quality level. Shaders of their own on the ground get `ApplyLook` (map, tint), `ApplyGrain` (`uDetA`, `uDetN`, `uSizes` …) and `Follow` (`uPix`). Light inside of caves: `core/World/Sites/OccVolume` with `GroundMaterials.SetVolume`, in other shaders `site_volume.gdshaderinc`. Draw the kinds a place uses once in its `Prepare` (`GroundMaterials.ShaderOf`, both quality levels).
- `--check AllGroundsLoad` (headless) loads pictures, materials and rocks of all eleven bodies and looks for uniforms that nobody sets.
- Casters: Godot draws all four shadow splits in every frame, so large things need tight boxes. `Render/SunShadows.Splits` tells what reaches a split, `Render/Chunks` divides large meshes.
- `godot --gpu-profile … --check GroundCost` prints triangles, draw calls and times of the ground. `dotnet test --filter "Category!=Slow"` leaves out the 45 s descent.
- **After the scene:** `Render/Post/EcholotPost` is the port of `pipeline.ts`. Order: stars (-10), atmosphere (0), stages below 14, Godot's transparent objects, stages from 14 on, bloom, meter, final, edge smoothing. A new full-screen stage implements `IPostStage` and is added with `host.Post.AddStage(order, stage)`. If it only dims the picture and adds light, it draws with `PassBlend.Veil` (colour = colour * T + L) and needs no copy of the scene; otherwise it asks for `PostFrame.Copy()`.
- Post shaders are `.glsl` files in `shaders/post`. They share the uniform buffer of `common.glslinc`; `Render/Post/PostUniforms` fills it in the same order. Rows run downwards there: `vUv` (0, 0) is the upper left corner. Read depth with `depth.glslinc`.
- **Always import with `tools/import.sh`.** The engine does not notice when an included file changed and goes on with the old shader: wrong numbers, no error.
- Transparent objects behind an atmosphere are drawn after it, so they apply the haze themselves: include `behind_air.gdshaderinc` and `Attach` the material to `Render/AirVeil`, which also knows the clouds in front.
- Distant bodies: `Render/FarBodies` draws every body as a ball. A body with a picture of its own gets an `IBodyView` through `SetView` (`EarthView`, `GasView`). Rings and aurora belong into its `Node`.
- Light from the surroundings for models comes from `Render/EnvSky`; the finest shadows from `View.FineShadows` (2.5 m in the cockpit, 12.5 outside, 9 on foot).
- The program ends only through `Main.Quit`: answers of the GPU and loading threads that are still in the engine while it shuts down would crash it. So work on threads goes through `Assets.Run`, never `Task.Run`. On Linux `LastResort` then ends the process without the engine's own shutdown, which hangs or crashes now and then. `tools/quit.sh` tests it.
- A C# class derived from an engine resource (such as `PostEffect`) must let go of whatever leads back to it when the session closes. No garbage collector sees such a circle, and the whole session stays in memory (check `SessionsComeAndGo`).
- What is first drawn during play is drawn once behind the loading screen, or the picture stops while the driver compiles: `WarmUp`, for the ground `GroundWarmUp`.
- Shaders and fonts of the project come from `Assets.Keep`, never from `GD.Load` (the reason is written there).
- What all sessions share is loaded with `Shared<T>` (`Render/Assets.cs`), not kept as a static `GameTask`: a task of a session that has ended never finishes.
- `--shot view out.png` also takes `--times` (GPU time per stage), `--quality niedrig` and `--exposure recorded`; `--shot all folder` takes all views.
- `Render/Assets` loads files on threads and returns `GameTask`s.
- **Sound:** `core/Audio` calculates everything itself, sample by sample like Chromium's WebAudio (`goldens/webaudio.json.gz`, `goldens/audioengine.json.gz`, recorded by `tools/audioweb.mjs`). `AudioEngine` (game thread, behind `IAudioEngine`) decides and sends commands, `Mixer.Render` (sound thread) carries them out and allocates nothing. `game/AudioOut/MixerOutput` owns both the engine and the thread. Audio time is `IAudioEngine.Now`; without a sound card it follows the game, and with `--headless` always. Long music is unpacked while it plays (`MusicStream`), everything else is loaded whole. `Loudness` measures finished sound in LUFS and dBTP.
- **Sound direction:** the system `sound` (`Sound`: events; `Score`: music; `Foley`: ship, suit, places; `ActionSounds`: fights, storm, building; `Heart`: beat) is the only one that plays anything. Whoever wants to be heard sends an event or has a property that `GameEar` reads. It draws from a generator of its own, and it moves the visible beat (`Rhythm.Shift`) into the bars of the music. A changed or new sound shows in `Sound_MatchesWeb` (tapes `goldens/sound-*.json.gz`: what the game showed, what was asked of the engine) and in `Loudness_MatchesWeb` (the same tapes through the real engine and the real recordings). Buttons are heard through `GameUi.SoundOf`.
- NVorbis finds places only in the middle of a file: seek through `VorbisPcm`, never through `VorbisReader.SeekTo`.
- A thread that lasts as long as a session starts with `Assets.Thread` and ends by itself when `Assets.Stopping` is set.
- **Interface:** `core/Ui` decides (texts, layout, map, markers, readings), `game/Ui` draws. `GameUi` owns three layers: hud, film, screens. A screen is a `MenuScreen` and gets key codes of the browser; a page of a menu is a `Pane` of `Block`s. Sizes are in rem of `src/ui/style.css` (`Metrics`). Pictures in `assets/ui` are not imported: read them with `Assets.ReadImage`.
- `dev/hud.tscn` shows every state of the interface without the rest of the game (`dev/HudLab`): `-- --out dir --lang de,en menu map …` writes pictures. A new screen or display gets a state there; `--check Ui_AllTextsFit` and `--check Ui_KeyboardOnly` (both headless) then look at it.
- Texts are never kept in static fields: the language can change while the program runs, and only the interface is built anew.
- Places of the story: `Entities/Sites`. What is calculated from the ground (`core/World/Sites`, on a thread) is separate from what is drawn; how to add one is described at `SiteBase`.
- Systems that belong to the picture are added in `Main.AddPictureSystems`. `dev/site.tscn` rebuilds the scenes of `tools/site_scenes.json` that `tools/siteweb.mjs` has taken in the browser version.
- `godot/cloud/check.sh` runs everything that needs no graphics card, among it the checks that work with `godot --headless` (shaders, models, ship geometry, sound). How cloud sessions work: `godot/cloud/README.md`.
- `godot/cloud/crew.sh` runs the long tests of the co-op part (whole games with two to four players), suite by suite; `crew.sh kampf eis` runs only these.
- Measured patterns and traps: `game/spikes/RESULTS.md`.

## Rules for code
- Ordinary readable C#: one statement per line, English names and comments. The TypeScript is dense; do not copy its layout, only its behaviour, numbers and order of evaluation.
- Keep names of systems, events, ids, settings and save fields. Name the source file at the top of each class (`// Port of src/world/height.ts`).
- True positions are `DVec3` in the axes of the reference body. Only `Place` turns them into Godot vectors.
- No allocations per frame. No packages beyond NVorbis and xUnit. Warnings are errors.
- `Echolot.Core` is always compiled with optimisation, so speed tests are meaningful in Debug.
