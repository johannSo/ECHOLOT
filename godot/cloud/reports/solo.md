# Report: tasks C1 to E3 (branch `cloud/solo`)

Phases C, D and E are built, each task was reviewed by somebody who had not written it, and the faults found are fixed. Phase F and co-op (phase G) were not begun.

Everything was built in a cloud session **without a graphics card**. Every number below comes from a run in that container. "Software rendering" means that the processor drew the picture; that says something about shapes and brightness, nothing about speed or about how a real graphics driver behaves. Nobody has heard the sound.

**Where it stands**
- `godot/cloud/check.sh`: "All passed." on 1c6b3ff, the last state of the code: 863 unit tests and 22 engine checks, 7 minutes on a quiet machine. Only this report changed afterwards.
- The bot plays the whole story in the real session, 42 stages, both endings, no error of the engine (section "The whole game in one piece").
- `Story_Full_MatchesWeb`: all 16 runs of the story equal the browser version event by event.
- All 41 recorded views drawn again on the final state in software rendering: 40 lie within 2.4 % of the brightness of the browser version. The exception is `site_damascus` (1.21), whose recorded exposure lags behind the pulsing light of the fans; with `--exposure recorded` it is 0.999. Table at the end.

**On the computer with the graphics card**

```bash
REVIEW_BRANCH=origin/cloud/solo godot/tools/review.sh solo
```

That merges the branch into the newest `godot-port` in a checkout of its own and runs everything, with all engine checks, the speed test and all 41 views. Before working in an existing checkout, run `node godot/tools/assets.mjs` and `godot/tools/import.sh` once: the import script has changed.

**What needs eyes, ears or a real graphics card, most important first**
1. Frame times, above all on the slowest computer (Intel UHD 620) at "niedrig": clouds, dive, clear ice of Triton, sea of Ligeia, `ShipAir`, 8 samples along the view for the ground. Nothing has been measured.
2. `SessionsComeAndGo`, `StationLoads`, `PictureSizesDoNotLeak`: they have time limits that software rendering cannot meet. The first passed here with a longer limit, the other two have not passed on this branch.
3. Listen to the whole game once (list in E3), also with Bluetooth headphones.
4. A gamepad and keyboards of other layouts (E1).
5. Things without a recording of the browser version: fights, entry glow, landing dust, lamp cones, the open dome of Conamara, the change of distant rosettes to threads on Triton.
6. `godot --path godot/game -- --autoplay auto --until free --pictures <folder>` gives a picture every 6 s of play through the whole story.

**Known differences that are left**
- Ligeia: the glitter of the wet shore is drawn out and the lowest part of the picture is up to 9 % too dark in software rendering. Most of that probably comes from the software renderer; 3 to 6 % too dark stayed in a trial without that effect, cause not found (D4, review). A bright strip two pixels high at the horizon in the storm, and no disc of the sun in Titan's haze (D5).
- Dive at "hoch": 1.05 to 1.06 million triangles, above the 1 million of the plan; the browser version draws 1.09 to 1.16 million there. Decision: accepted, `DiveShows` guards 1.1 million at "hoch" and 1 million otherwise (at "mittel" it is at most 780,000) (D7, review).
- Shadows begin a little farther from their objects than in the browser version (D6): offsets of the engine's shadow maps, chosen in phase B.
- The panes of the dome at Conamara receive shadows (D6).
- After "Continue" at some stages music plays where silence was meant; the browser version does the same (E3, review).

**General decisions**
- Several tasks ran side by side, each in a worktree of its own, and were put on `cloud/solo` one after the other (rebase, build, push). So the commits of different tasks alternate.
- The commits carry the author of the existing commits of `godot-port`.
- `src/`, `public/`, `tests/` and `tools/` are unchanged.
- After the last review all 41 views and `check.sh` were run again on the final state (last section).
- `checks.sh` left out every check that derives from a base class other than `Check` (`KeysPlayTheMenus`, `Ui_Flow`, `RockSitesShow`, `IceSitesShow`); it finds them now.

## C1: Remaining systems

Logic only; the pictures belong to D3, D7, D8 and E1.

**Built** (all in `core/Game`, no Godot)
- **Ice, jolts, storm:** `IceFight`, `IceRules`, `Jolts`, `Storm`, `Storm.Mast`, `StormGround`. `Storm.WindFrom` is static.
- **Prospectors:** `Machines` (3 files), `Prospector`, `MachineRules`.
- **Posts:** `Posts`, `Posts.Placing`, `PostSession`, `PostGround`, `PostSearch`, `PostRules`, `PostView` (with `PostShape`: how a post is folded).
- **Dive:** `Dive` (3 files), `DiveLayout`, `IceUnderside` (heights of the ice ceiling from the two models), `SingerSwim`, `Singers`, `DiveWater`, `DiveBubbles`. The simulation needs no picture. D7 implements `IDiveScene` and sets `Dive.Scene` before `Init`.
- **HUD:** `core/Ui/IceReadout` (sample, ring to aim with, ring around the piece), gauge values in `MarkerView`, `PromptView.Hot`, word of a post in the display of the Listener, lower prompts during a fight.
- `GameSession` registers dive, machines, posts, ice, jolts and storm in the order of `main.ts`. `Things.cs` draws the posts from `Posts.Views`.
- Exporters: `dive.ts` → `goldens/dive.json.gz` (new); `ui.ts` also records 72 gauges and 48 ice displays, everything recorded before is unchanged.
- **After pulling, run `node godot/tools/assets.mjs` and `godot/tools/import.sh`:** the two ice ceilings are now also needed as `.geometry` files (`tools/assets/plan.mjs`).
- Shared files changed: `Interfaces.cs`, `GameEvents.cs`, `GameSession.cs`, `StoryBench.cs`, `StoryFullTests.cs`, `StorySystem.cs` (`LookAt`), `Carry.cs`, `SaveFile.cs`, `Scan.cs`, `Collider.cs`, `TriBvh.cs`, `Saturn.cs`, `GameUi.cs`, `Readouts.cs`, `Markers.cs`, `UiState.cs`, `HudLayout.cs`, `HudSources.cs`, `run.mjs`, `goldens/README.md`.

**Tests**
- The assertions of `tests/action_{ice,kit_check,machines,posts,storm}.ts` are ported with their names: `IceTests`, `JoltTests`, `ActionKitTests`, `MachineTests` (26), `PostTests` (15), `StormTests` (18). "Marken weichen einander aus" is covered by `UiTests.TagStack_MatchesWeb`.
- Same numbers as the browser version: 12 fights of the average player (middle 41 s); places of posts at 62 points; 173 places for the mast, steepest 4.9°, lowest 0.27 m.
- `Story_Full_MatchesWeb` runs with the real ice, jolts, machines, posts and storm: all 16 runs are equal in the same tick. The dive in it is C2's stand-in.
- `DiveTests` (7): two scripted dives (6575 and 7145 ticks) against the real `dive.ts`; events and ticks equal, largest deviation about 1e-13. Also leaving, loading again after a failure, and no allocations per frame.
- `UiTests`: gauges and ice display against the classes of `src/ui`.
- Exporters `ui` and `dive` with `--twice`: identical.
- **`check.sh` never said "All passed." at the end of this task.** Three runs, all on a busy machine (load 16 to 28 on 4 cores); everything else passed:
  - Run 1 (before the last small change to `GameSession`): `FewLayers_LeaveNoHoles(256)` failed, see open points.
  - Runs 2 and 3: `Story_Full_MatchesWeb` was over its limit of 30 s (43 and 36 s, then 33 s) with all contents equal. Alone it passed in 17.5 and 18.8 s.
- No test was loosened.

**Decisions and deviations**
- No separate recording of ice, machines and posts: the 16 story runs already compare their events tick by tick.
- Things put down and posts are obstacles in core; before, only the picture made them so.
- Faults found on the way: a loading error of the dive was kept forever; triangle order of single cylinders differed from three-mesh-bvh; whole numbers in saves were not read.
- `SpireR` returns 0 just above the tip of a spire, where the browser version gets NaN; both mean no collision.
- The grazers of the dive are not part of the recording.

**Open points**
- D7: picture of the dive (ceiling, shaft, choir, floor, snow, grazers, cabin) and the display of depth and heading in the HUD. Until then a dive runs without a picture.
- D8: models of prospectors, preview and folding of posts, cables (`Carry.Standing.WireTo`).
- E1: draw the gauge, the ice display and hot prompts. The values are there, nothing is drawn yet.
- Phase G: parts behind `g.crew` are left out and marked.

**Fault found and fixed: ground that stays coarse for good.** `FewLayers_LeaveNoHoles(256)` failed now and then. With very few layers half loaded families of tiles held all of them and waited for each other: 13 of 24 runs with different numbers of workers and frame rates were still stuck after 20 s. Now a tile that only waits makes room for a more urgent one, the ground below the camera comes first, and at the lowest setting nobody waits for neighbours (`TileTree.Displace`). Afterwards 48 of 48 runs were done within 2 s; test `FewLayers_NeverGetStuck`. The browser version can get stuck in the same way. With the usual 1536 layers nothing changes; my first version did change something there, which the review below found and corrected.

**To look at with a graphics card**
- `SessionsComeAndGo`: with software rendering the session ran with all systems and without an engine error, but the ground did not load within the 30 s of the check, so it did not pass; it was stopped after session 2.
- Posts on the Moon and Mars: place, orientation, beating lamp. Nothing of C1 has been looked at as a picture.

**Review**

Compared statement by statement with `src/`: dive (logic, singers, bubbles, wreck, ice from below), ice fight, lightning and clicks, prospectors, posts, gust front with mast and ropes, `Carry`, the new displays, the order of the systems, and the tests against `tests/action_*.ts`. In addition the TypeScript ran in node and the C# beside it with the same inputs and random numbers (temporary scripts, not in the repository): ice fight in both views (80 s each), a prospector switched off by three hits, two strokes of lightning, three kinds of post placed, a mast that falls, is raised and is fixed. Places, states and events were the same (largest difference 5e-10 m, ropes 9e-7 m because the browser stores them as 32-bit numbers), and where random numbers are used the next one was the same, too.

Three faults found and fixed:
- `World/TileTree.cs`: the remedy for cards with few layers also acted with the full 1536. Standing still (11 worlds, 4 heights) and in steady flight nothing changed, but after a jump of the camera on the same world with all layers full up to 299 waiting tiles were thrown out, and the wait for the neighbours could be skipped. Proven with a counter; both now apply only below 1536 layers. New test `OnlyFewLayers_DisplaceWaitingTiles` (844 thrown out before, 0 now; with 256 layers it still works).
- `Game/Machines.cs`: `Update` allocated 32 bytes in every frame of the whole game, even without a machine (a lambda in `Gauge`). Measured, fixed, new test.
- `Game/Posts.Placing.cs`: the same with 24 bytes per frame while a post is being placed (`Tell`). Fixed, new test.

No fault found in the logic of the dive; its files were not changed. No test was found loosened: the lines taken out of `PostTests` moved to `ActionKit`.

Open or not checked:
- For D7: in the dive lamp 0 always casts a shadow, at "hoch" both do (`dive.ts`, `enter`). The core has no property for that.
- Nothing was looked at in the picture (no graphics card), and frame times were not measured. The dive was compared by reading and with its reference data, not with a run of its own.
- Co-op parts are left out as planned (phase G).

`godot/cloud/check.sh`: "All passed." (846 tests and all engine checks); after that only a comment was changed.

## C2: All missions

**Built**
- `core/Story/Missions/{InnerSystem,Jupiter,Saturn,Outer}.cs`: missions 2 to 10; `Bot.cs`: fight with the ice, choice at the end (also while paused); interfaces for ice, jolts, storm, dive, clouds and plumes in `Interfaces.cs`.
- `tests/{StoryFullTests,StoryActionTests,StoryAction2Tests,ActionRun,StoryCompare}.cs`; the bench of the story runs with the real systems and the stand-in for the dive that the reference runs used.

**Tests**
- `Story_Full_MatchesWeb`: all 16 runs (both endings, styles normal, auto, ruhig, eilig, German and English) equal the browser version: every event, every call to the display and every save game, in the same tick (for example normal/answer/German: 79,470 ticks, 2986 events, 739 calls, 121 saves). All sixteen took 20 s + 12 s beside other work, 6 s + 5 s of computing on every processor.
- `Save_EveryStage_Resumes`: every stage of M0 to M10 loaded from its save game goes on with the same stage and the same lines, and reaches the next stage.
- `tests/action_story.ts` and `action_story2.ts` ported completely (29 and 30 cases, styles and worlds counted singly): all pass. `check.sh`: all passed (slow 12, others 516, story 124, 10 engine checks).

**Decisions and deviations**
- The time limit of the whole story counts the computing time per processor when the clock says more: beside other work the clock says nothing about the port.
- `ActiveGoal_StaysTheSameObject` now starts from the stage `m2/probe`: the real stage `m2/wolken` sets a course itself, so the way back is never the goal there, as in the browser version.
- "Plume ends without doing anything": the test takes the beam key away between the bot and the systems; the browser test replaced the method.
- The bot's note "marke" (is there a marker for the goal?) needs the real display and is left to E1.

**Open points**
- The dive in the story runs is a stand-in, as in the reference data. The real dive is tested in C1.

**Review** (missions 2 to 10, bot, story tests): no fault found in the port, nothing changed, so no new test.

- **Read against the browser version, statement by statement:** missions 2 to 10, `Ctx`, `StorySystem`, `SiteRef`, `Bot`. The story tests were compared with `tests/action_story.ts` and `action_story2.ts`: every case is there; no loosened limit was noticed.
- **Texts:** a script compared all string literals of the missions and the story classes, German and English. No text of the missions is missing or differs. (Spoken lines and the logbook were not part of it.)
- **What the bot does not do:** 1154 runs of up to 6 minutes, 103 hours of game time, played by the browser code in Node and by the port with the same disturbances at the same frame. They start from the save game of every stage and are disturbed at random: loading, climbing in and out, rescue, empty tank, crash, lift-off, being moved away, flying to another world, standing still for up to 150 s, open menu, resistance, Listener, other choice at the end, pause, 7 to 100 ms per frame, fades and titles that take their time. All four styles, both languages, skipped speech in "eilig".
- **Compared in every frame:** events, calls to the display, subtitles, save games, goal, markers, prompts, course, mode and locks; position, fuel, oxygen and time every 90 frames. In 647 of the runs also the calls to the places and to the clouds, with stand-ins that load and unload.
- 179 of these runs load a save game made at a random moment in the middle of a stage (36 of 39 stages): all equal.
- **1141 runs are equal, 13 differ. All 13 were looked into; no fault of the missions came to light, with one part not proven (see the mast):**
  - 3: the collider of the mast on Titan. In the port it follows the falling and rising mast (`Posts.Tilt`); the browser keeps it as it was when first used. With that line taken out, two of the three are equal; the third then differs at another, earlier moment, after a save game with the lying mast was loaded. Probably the browser keeps the old collider there too; this was not proven.
  - 3: after a crash the browser leaves the ship in the ground for one frame, the port does not (noted in `Flight.cs`). With the old order all three are equal.
  - 7: rounding at an exact limit (contact with the ground, turning left or right when the target is exactly above, below or behind, an angle of exactly 0.5). Four were followed to the frame; for the three others (two contacts with the ground, one level of a pulse) the growing rounding error was seen, not the limit itself.
- **Places:** every hook, anchor and scan target that the missions use exists under the same name in Daedalus, Candor, Ligeia, Conamara, Damascus, the field on Triton, the clouds of Jupiter and the dive. `posten_feld` and `schuerfer` exist in neither version; both use the spare points.
- **One difference without effect:** `Sites.WhenReady` answers at once for a place that was loaded before and is unloaded now; the browser waits. Mood, open capsule and missing capsule survive unloading, so nothing is lost.
- **Memory:** in 218 save games (four moments each, 40 frames per system) `Update` and `Late` of no system allocate anything; the dive, the display and the lamps were left out.
- **State:** the runs were made on 4dedda6. `godot/cloud/check.sh` ended with "All passed." (854 tests and all engine checks) on 0b94942, where the story files are the same. A first run on 4dedda6 failed because converted models and places (`godot/game/assets`) were missing in the checkout; it passed after updating the branch and running `assets.mjs`.
- **Not checked:** starting a new game in the middle of a run; the missions with the real terrain, places, dive and display together; anything with a graphics card. The runs are not in the repository, because they need the browser code and about 10 minutes.

## D1: Bodies

**Built**
- Worlds of clouds (Jupiter, Saturn, Uranus, Neptune, Venus): `Render/{GasView,GasSystem}.cs`, `gas*.gdshader`; core `GasLooks`, `GasField`. With ring shadow and ring light on Saturn, shadows of moons, Neptune's cirrus, Venus' ultraviolet pattern.
- Rings (`RingsView`, core `RingProfile`), polar light (`AuroraView`, core `AuroraOval`, `BodyMeshes`), dust ring under a prospector's hammer (`DustRing`, `DustRingView`), haze and clouds in front of transparent things (`AirVeil`, `behind_air.gdshaderinc`).
- Exporter `tools/goldens/bodies.ts`. Shared files changed: `Main.cs`, `Interfaces.cs`, `check.sh`, `FarBodies`, `EarthView`, `SunView`, `Globe`, `FarMesh`, `GpuPass`, `EcholotPost`, `AirStage`, `PostUniforms`, `common.glslinc`, `compose.glsl`, `surf.gdshaderinc`, `airglow.gdshader`.
- **Faults found in existing code and fixed:** the airglow used the height above its own shell instead of above the globe; maps of the Earth were never asked for again after a failure; `compose.glsl` computed the soft rim for the radius of the ground (Venus is drawn 66 km higher).

**Tests**
- `BodyTests`, `DustRingTests`: 16 passed, against data of the browser version. Engine checks without a picture: `BodyViewsLoad`, `GlobeMeetsTerrain`. With a picture: `BodiesShow`.
- Jump between ball and terrain (11 bodies, from the maps, without light): mean brightness at most 0.7 %, share of a colour at most 0.038 (Triton), worst single place 7 % (Miranda).
- Software rendering (llvmpipe), `compare.py`: luminance against the browser orbit_jupiter 0.998, orbit_saturn 0.999, orbit_earth_day 1.005, orbit_earth_limb 0.996, structure 0.998 to 1.000. Ten more views, drawn in software by both versions: luminance 0.985 (Uranus) to 1.006.
- `SessionsComeAndGo` in software rendering fails with its limit of 30 s, because the ground is not loaded by then; with 150 s it passed (438 MB after session 1, 439 MB after session 3).

**Decisions and deviations**
- **Europa differs from the browser version on purpose:** its small map gets a factor (0.906, 1.002, 1.098), so that the hue no longer jumps by 0.106 between ball and terrain.
- Saturn's ring colours come from the raw PNG; the browser rounds them through a canvas.
- Dense rings are drawn in the transparent pass and write depth.
- `--shot` waits for sharp maps and ring profiles.

**Open points**
- Where the dark Earth meets the twilight, the port draws a line about one pixel wide that is brighter than in the browser: `compose.glsl` takes the rim from the shape, the browser from the colour.
- The edge of Venus has small teeth in both versions.

**To look at with a graphics card**
- The four `orbit_*` views, then `BodiesShow` (`ECHOLOT_OUT=folder` keeps its pictures).
- Speed: Jupiter filling the picture, flight just above Saturn's rings. Flight through the ring plane: no flicker, no hard edge.
- Descent to Europa, Triton, Enceladus: no jump in colour at nine radii. Polar light in motion.

**Review**

Compared statement by statement with the browser version: gas giants, Earth, polar light, airglow, rings, dust ring, distant balls, globe, warm-up, disc and corona of the sun, the stage that puts the air over the scene, the loading of the pictures, and what is freed when a session ends (read only). Five faults, all fixed:

- **Corona of the sun in front of haze and clouds** (`sun_halo.gdshader`, `SunView.cs`, `Main.cs`): it was drawn after both without being weakened by them. In the photo mode with a long lens (from about 52 mm by calculation, drawn at 200 mm) it stood as a bright ring around nothing in the closed clouds of Venus, where the browser version shows only cloud. It now reads what stands in front of it like rings and polar light do. Software rendering at 30 km on Venus: exposure 6.2 % below the browser version before, 0.6 % above it after.
- **Dark flower around the South Pole of the Earth** (`earth`, `gas`, `body`, `sun` shaders): maps of worlds repeated from pole to pole, so their blurred levels mixed Antarctica with the Arctic Ocean. The browser version repeats them only around the equator. New `world_map.gdshaderinc`; seen and gone in software rendering of the Earth's pole. Jupiter and Mars seen from the south showed no visible fault before either; sun and moons were not drawn.
- **Garbage on the heap in every frame** (`Globe`, `GasView`, `RingsView`, `AuroraView`): 336 to 448 bytes near Jupiter, Saturn and Io, because a matrix is handed to a shader in a box. Now quaternions and single vectors: 0 bytes, also near the Earth and Mercury.
- **Surface of the sun never asked for again** after a failed load (`SunView.cs`), and the picture then counted as unfinished for good. Now again after 8 s as in the browser version. Found by reading; no test makes the load fail.
- **Corona and distant balls missing in the warm-up** (`BodyWarmUp.cs`). Found by reading; the hitch itself was not measured.

`BodyViewsLoad` now also checks that everything transparent in the distance knows air and clouds, that maps are read through the new functions, 0 bytes per frame, and what the views of the gas giants hand to their shaders against the recorded values. Its parts for the first three faults failed before the fixes.
Software rendering against the browser version: polar light, rings from nearby and Saturn's night side (drawn after the change of the matrices, before the one of the maps) have a brightness ratio of 0.999 to 1.006 and a structure of 0.991 to 1.000; after all changes Jupiter from orbit has 0.998 and 1.000, the Earth by day 1.005 and 0.998.

Open: `terrain.gdshaderinc` reads its map of the world (`uMap`, twice) with the same repeating sampler, so the ground close to a pole may have the same fault; not proven, not changed, `worldMap` and `worldMapLod` would fit. Not checked: speed of the new map reads (one more query per pixel, a branch per read) on a weak graphics card, and how its anisotropic filter behaves at the poles.

## D2: Clouds and creatures

**Built**
- Core: `Game/Clouds.cs`, `Clouds.Lightning.cs`, `CloudNumbers.cs`, `CloudLife.cs`, `FloaterHerd.cs`, `RetryPause.cs`; `World/CloudField.cs`, `CloudLooks.cs`, `CloudTiles.cs`, `VenusStreaks.cs`; `Creatures/CreatureContext.cs`, `CreatureModel.cs`, `Filaments.cs`, `Floaters.cs`, `MeshData.cs`. `Game/CloudTone.cs` is gone. `CloudLife` offers streaks, `Along`, `Strength`, anchors and scan targets to story and machines.
- Picture: `Render/Post/CloudStage.cs` (order 10), `Render/Creatures/{CreatureArt,CloudLifeView,FilamentsView,FloatersView}.cs`; shaders `post/clouds*`, `post/cloud_field.glslinc`, `flesh*`, `hair`, `pulse`, `cloud_haze`, `floater_*`, `venus_*`.
- Divisors (3, 4, 5), step counts and reprojection are those of the browser version at every quality level.
- Shared files changed: `Main.cs` (clouds, their particles, creatures, warm-up), `RenderHost.cs` (see the bug below), `GameCore.cs` (setter of `Time` internal), `Interfaces.cs`, `Scan.cs`, `Markers.cs`, `EcholotPost.cs` (`CloudDistance`), `AirVeil.cs`, `GasView.cs` (`HasMap`), `Tiles.cs`, `Shot.cs` (clouds, herd, prints the light in clouds), `standard.gdshaderinc` (`STD_LIGHT_ONLY`), `cloud/check.sh` (`CloudsLoad`), `goldens/run.mjs`.
- **Bug found in shared code:** `RenderHost` gave the engine's sun its colour before `Late`, so everything lit through `light()` in clouds got the full sun (0.38 instead of 0). The colour is now set in `FrameDone`. This also makes `SunLit` one picture more up to date.
- **Bug of my own, found late:** with MSAA the clouds were not drawn at all, because Godot refuses pipelines that write `gl_SampleMask`. The headless shader checks cannot see that. Now one draw takes the pixels without an outline and a second one the outlines, sample by sample. `CloudsShow` always draws once at `hoch`.

**Tests**
- Unit tests against `goldens/clouds.json.gz` and `creatures.json.gz`: `Density_MatchesWeb`, `Looks_`, `Streaks_`, `Late_`, `Lightning_`, `Herd_`, `Threads_`, `Filaments_`, `Floaters_MatchWeb`, loading and retry, no allocation per frame, `PulseShader_HasTheVoicesOfRhythm`, `CreatureModels_KeepPlaceAndRig`.
- `CloudsLoad` (headless, in check.sh): density with the real pictures at 200 points, largest difference 0.0000. Sun 30 km below the clouds: engine and game agree (fails with the old `RenderHost`). Objects of the engine: 1557 after the second round, 1557 after the fourth.
- `CloudsShow` (needs a picture): passes in software rendering at quality `hoch` (4 samples per pixel) in one run, at `niedrig` in two (clouds; herd, lightning, threads).
- Reference views, software rendering, 1280 x 720:

| view | exposure | luminance | mean difference | structure |
|---|---|---|---|---|
| clouds_venus | +0.0 % | 0.999 | 0.62 of 255 | 0.999 |
| clouds_jupiter | +1.0 % | 1.012 | 4.53 of 255 | 0.971 |
| clouds_saturn | +2.1 % | 0.996 | 3.01 of 255 | 0.963 |

- `WeatherShows` with lightning only: ok, the bolt changes 12.4 % of the picture.
- **`PictureSizesDoNotLeak` not passed in software rendering:** textures 514.3 MB before and after 20 changes, but a change takes 851 ms, over its limit. Repeat with a graphics card.
- **`SessionsComeAndGo` fails here with its limit of 30 s:** the ground is not loaded in time, and once "sessions leave 43 MB behind" because of that. With 150 s (tried, not committed) it passes: 483, 396, 484 MB.
- `cloud/check.sh`: All passed.

**Decisions and deviations**
- S4 confirmed with the real animals: they are drawn after the clouds and dim themselves with `cloud_haze.gdshaderinc`. `CloudsShow` finds them in clear air (18.1 % of the picture) and in the middle of a cloud (14.6 %).
- The globe has to be hidden inside the clouds: shown by force, it cuts through the towers of Neptune (47 % of the picture differs). My check first expected no difference. That was wrong, so it now expects one.
- The repair of outlines in COMPOSITE is replaced by a second draw per sample. Its cost has to be measured.
- Floaters are drawn in a fixed order: coarse skin, coarse siphon, fine skin, fine siphon, arms, sinkers.
- The haze in front of cloud particles, Venus threads and lightning bolts is left out (estimated at 4 % at most).
- `windOff`, which is always 0 in the browser version, is left out.
- For D5 to D7: write `vertex()` and `crPaint()` between `flesh.gdshaderinc` and `flesh_body.gdshaderinc`; defines `CR_F0`, `CR_ROUGHNESS`, `CR_SOLID`, `CR_CLOUDS`, `CR_VOICES`. `CreatureArt` loads pictures, models and materials; attributes with four numbers arrive in `CUSTOM0` onwards. `FloatersView` is the example.

**Open points**
- Outlines of small clouds on Saturn and Jupiter are shifted by a few pixels. The cause is not found. It is not noise (0.35 of 255 between 53 and 104 summed pictures). Mip levels rounded differently change the shapes, but rounding them down made Jupiter worse, so nothing was changed.
- Floaters in `clouds_jupiter` stand at another angle than in the web picture: `--shot` starts the clock of the game at 0, the web picture was taken at 118 s.
- An animal inside a dense cloud can show a chequered pattern, because the distance of the clouds is read unsmoothed. The browser version reads it the same way. In the game the herd always has 11 km of clear air.
- At low quality the edge of Jupiter is stepped from about 415 km up (`WeatherShows`, lightning). The clouds are off there; it goes away without the stage of the atmosphere (order 0) and at `hoch`. Not part of this task, not changed.
- Views were compared at `mittel` only.
- Speed was not measured: there was no graphics card.

**To look at with a graphics card**
- `clouds_venus`, `clouds_jupiter`, `clouds_saturn`; `CloudsShow` with `ECHOLOT_OUT`.
- Dive into Jupiter and Neptune: no jump where the globe disappears (at the top of the clouds), no smearing when turning fast.
- Floaters from close by: veins, fine skin fading in, arms and siphon. Threads of Venus from cockpit and outside.
- Lightning on the night side of Jupiter: glow inside the cloud, bolt in front of it.
- Time of the three cloud passes at 1080p on the slowest card (`--times`).

**Review** (D2, clouds and creatures)

Compared statement by statement with the browser version: `clouds.ts`, `cloudlife.ts`, everything of `entities/creatures` that D2 ported, Venus streaks and life, with all their shaders; by reading also resources on a change of size, quality and body, and the two draws with several samples per pixel. All pictures below are software rendering.

Faults found, both fixed:
- `FloatersView.cs`: the far (coarse) floaters were drawn before the near (fine) ones, in the browser version it is the other way round. The skin writes depth, and a calf counts as far from seven diameters on, so a calf in front of the lead animal would have cut the lead animal out behind its translucent skin. Shown by the sorting order of three.js, not by a picture. `CloudsLoad` now tests the order (failed before, passes now).
- `CloudStage.cs`: the two sums change places in every picture, and each change made new uniform sets: 12 in 6 steady pictures, 18 at "hoch". Now each sum has its own passes. `CloudsShow` counts them (failed before, 0 now).

Shifted outlines on Jupiter and Saturn: not a fault of the port. The browser version itself, drawn in software, differs from its own recording as much as the port does (Saturn: structure 0.957, port 0.963). Port and browser version, both in software, are much closer: Saturn 0.993, mean difference 1.3 of 255. Jupiter 0.979 against 0.971 and 0.972, less certain: the browser version was drawn at 640 x 360 and the port scaled down to it. So the shift comes from what drew the recording. That the cause is rounding in the small mip levels is a guess.

Stepped edge of Jupiter at "niedrig": the browser version has the same steps from the same place at 480 x 270 (roughness of the edge 0.38 pixels, port 0.39). At 1280 x 720 both are smooth. Nothing changed.

Left as it is: `AirVeil` hands the engine another picture of the clouds in every frame. That makes no objects of ours; what it costs inside the engine was not measured.

Not checked: a real graphics card, speed, and a picture of a calf in front of the lead animal.

check.sh after the fixes: all passed.

## D3: Weather and particles

**Built**
- Core: `PlumeSources`, `Plumes` (system "plumes" with orbit tone, polar night and Triton's winds), `Flurry`, `Sparks`, `Tracks`, `IceMeshes`, `SquallDrops`, `MachineSparks` (feeds sparks and tracks from the state of the prospectors).
- Pictures: `Render/Post/{PlumeStage,SquallStage}.cs` (orders 8 and 9, size divisors and step counts as in the browser version), `Render/{FlurryView,BoltView,IceView,RowInstances,WeatherWarmUp}.cs`, `Entities/MachineSparksView.cs`, shaders `flurry`, `bolt`, `sparks`, `tracks`, `ice_*`, `post/{plumes,plumes_over,squall,squall_drops}`; `squall.gdshaderinc` and global uniforms also for Titan's sea.
- Shared files changed: `Main.cs`, `RenderHost.cs`, `SceneGlobals.cs` (light changed in `Late` is sent again), `EcholotPost.cs`, `RingTexture.cs`, `DustRingView.cs`, `Astronaut.cs`, `project.godot`, `check.sh`, `tools/import.sh`, `goldens/run.mjs`.

**Tests**
- `PlumeTests` (6, with `PlumeDensity_MatchesWeb`, tolerance 1e-7) and `WeatherTests` (8), against data of the browser version (`goldens/plumes.ts`, `weather.ts`): all pass. They were written together with the port, not before it; constants changed on purpose made 5 of them fail as they should (not tried for the test of the squall).
- `WeatherLoads` (headless): 1544 engine objects after round 2 and after round 4.
- `WeatherShows` (needs a picture), software rendering: every effect shows up. Triton only counts at "niedrig" after a corrected view of the check; there was no complete run in one go after that.
- `--shot`, software rendering: `enceladus_orbit` luminance 0.996, structure 0.998; `triton_orbit` 0.999 and 1.000; `io_orbit` and `site_triton_feld` were not ready in time.

**Decisions and deviations**
- Plumes are computed only inside the rectangle of a ball around them.
- At "niedrig" the gust front only dims and adds light, which saves a copy of the picture; glints brighter than 5 times the haze are dimmed instead of cut off.
- Models get darker with the front too, because they read `uSunColor`. Tracks respect the shadow of the sun, like the boot prints.

**To look at with a graphics card**
- `--check WeatherShows`, `--check SessionsComeAndGo`; `--shot enceladus_orbit,io_orbit,triton_orbit,site_triton_feld`: plumes upright, sharp at the horizon, no comb pattern.
- Flight through Enceladus' plumes; Titan with the mast: wall, rain veils, cloud collar, spray, level drops, and GPU time of the stages "squall" and "rain" on the weakest computer.
- Saturn's ring: facets and glow of the ice, beam from the bow. Jupiter: two bolts beside the middle. Prospector: beam, sparks, tracks; no stutter when they first appear.

**Review** (D3, weather and particles)

Compared statement by statement with the browser version: `plumes.ts`, `icechunks.ts`, `bolt.ts`, `sparks.ts`, `tracks.ts`, `flurry.ts`, `squall.ts` with all their shaders, the use of sparks and tracks in `schuerfer.ts`, the part of `storm.ts` that drives the front, and the places where the sea of Ligeia reads the front (`uSqW` …). By reading also: order and blending of transparent things, picture rows, reversed depth, precision of time, freeing of resources.

Faults found, all fixed:
- `MachineSparks.cs`: after the scanner was switched off or broke down, the beam that still glows (or flickers red) began at a fixed place before the camera and no longer at the scanner's mouth. In the browser version it stays at the mouth. A new test failed before and passes now; no picture was made of it.
- `Footprints.cs` (`InstanceRing`, used by tracks, prints and dust): if the ring began anew while rows still waited for the graphics card, the new first rows were not copied. A new test (two machines more than 300 m apart in one frame) failed before and passes now. Whether this ever happened in the game was not examined.
- `MachineSparksView.cs`, `sparks.gdshader`: handing over three arrays allocated 336 bytes in every frame with sparks. Now they are single values. `WeatherLoads` failed before, 0 bytes now.

New measurements: `WeatherLoads` measures the memory per frame of plumes, ice, sparks and gust front (0 bytes), a unit test that of the machines' effects (0 bytes). `WeatherShows` counts uniform sets: none made in 4 steady pictures of each scene, at "niedrig" and at "hoch" (with several samples per pixel). This count never failed, so it guards against a later fault and did not find one.

`WeatherShows` passes at "niedrig" and "hoch", and I looked at the pictures: software rendering, not compared with recordings of the browser version.

Not D3, not changed: the ropes of the mast on Titan (`MastRigView.cs`) are handed over as two arrays of 75 points in the same way while they move; what that allocates was not measured.

Not checked: a real graphics card, speed (also on an Intel UHD 620), and hours of running time, which was judged by reading only.

check.sh: the first run after the rebase failed because generated files of other tasks were missing; after `node godot/tools/assets.mjs` all passed.

## D4: All surfaces

**What was missing** (`terrain.ts`, `rocks.ts`, `looks.ts` compared line by line with the port): very little. The browser version has no branches per body, everything comes from the uniforms of the look, and that shader was ported completely already. It has no code for glowing lava, frost or tiger stripes in the ground shader; they come from heights and maps.
- **Fault found and fixed:** the import did not fill the picture gaps of Titan's scattered cobbles (`props/titan_cobbles.glb`), and they used a mean brightness of .15 instead of .1007.
- `sunLit` was missing on the terrain.

**Built**
- `core/World/GroundLook.cs`: every uniform of ground and rocks and the look from a height, computed in Core. `game/Render/GroundMaterials.cs`: owns all materials made of the ground; `Terrain`, `Rocks` and `Daedalus` use it.
- Variants of `terrain.gdshaderinc` for the sites (D5, D6), each also as `_low`: `site_cave`, `site_cliff`, `site_cliff_edge`; `cliff.gdshaderinc`, `site_volume.gdshaderinc`; `core/World/Sites/OccVolume.cs`: light inside of caves.
- `Terrain.SunLit`; the dust ring asks the terrain for it when nothing else is set.
- Exporter `looks.ts` → `goldens/looks.json`. Import: `pack_pictures.gd`, `rock_pictures.gd`. **After pulling, run `godot/tools/import.sh`**, or the cobbles stay as they were.
- Shared files changed: `Interfaces.cs` (`ITerrain.SunLit`), `check.sh` (one more check), `run.mjs`, `DustRing.cs`, both README files.

**Tests**
- `GroundLookTests`: 58 passed without the slow one: all uniforms, the look at 14 heights per body, tone and cave light against the browser version; every map a look names exists in the right format; all orbit and ground views can be set up in Core.
- `RocksInTheView_AreAsManyAsInWeb` (slow): the number of rocks was exactly equal in all 11 ground views (1 % allowed).
- Engine check `AllGroundsLoad` (headless, in `check.sh`): maps, grain, materials of all kinds at both quality levels and rock models of all eleven bodies; uniforms nobody sets; black gaps in the rock colours; 1547 engine objects after the first and after the second round.
- `check.sh` on that state: all passed (slow 12, others 457, story 60, 8 engine checks).

**Decisions and deviations**
- Site variants are `#define` variants; the browser version replaces lines of the shader text.
- The shadow offset of cliffs depends on the depth of the pixel (ends of the splits), because Godot does not tell the shader which split it uses.
- At the thin edge of snow the tint is also applied to the sunlight, which Godot adds separately.
- The mean brightness of the cobbles was measured in Chrome with software rendering; the same method gave the four known means within 0.8 %.
- The number of tiles is the same in 6 of 11 ground views. The port draws more in the others: mercury 279 (recorded 215), io 304 (174), ganymede 317 (187), callisto 265 (150), titan 239 (235). The browser version's own `Terrain` class, run in node, gave 239 for Titan and 265 for Callisto, like the port, and 275 for Io. So those views were probably recorded with reduced detail; Mercury and Ganymede were not run that way.

**Open points**
- The dust ring's fallback to the terrain has no test of its own.

**To look at with a graphics card**
- `--shot all`: all 22 orbit and ground views, first Titan's cobbles (no black seams, brightness like the ground).
- `GroundCost` on Io, Ganymede, Callisto and Mercury, where more tiles are drawn than recorded.

**Review**

Compared statement by statement with the browser version: the shader of the ground with all its variants (both quality levels, caves, cliffs), scattered rocks, rocks and cave light of the sites, the broken ice of `icekit.ts`, far shadows, tiles, tone and looks of the worlds, loading of the pictures. No formula or number differs; the four faults lay in how pictures are read. All are fixed:

- **Samples along the view** (`project.godot`): the browser version reads its pictures with up to 8 (`assets.ts`), the port with Godot's default of 4. `AllGroundsLoad` now asks the running viewport; it said 4 before. No visible effect in software rendering, see Ligeia; the effect on a graphics card was not seen.
- **Scattered rocks too dark from afar** (`rock_pictures.gd`, `pack_pictures.gd`): the smaller levels of their colour averaged the stored values, the browser version averages light. Level 5 had 0.948 to 0.977 of the brightness of level 0 in the five sets, now 0.987 to 1.010. `AllGroundsLoad` measures it and failed for all five before.
- **Ground near a pole mixed with the other pole** (`terrain`, `rocks`, `site_rock` shaders; pointed out by the review of D1): the map repeats from pole to pole, the browser version ends it there. 80 km above the north pole of Mars, against a picture of the browser version, both in software rendering: mean difference 4.88 of 255 before, structure 0.904, exposure -8.6 %.
- **Edge like a flower around the pole** (`worldMapLod` in `world_map.gdshaderinc`, from D1's fix): one margin for both mixed levels jumps where the level changes. Now each level has its own, only near the pole. Same view with both fixes: 0.58 of 255, structure 0.996, exposure -0.3 %. The globes use this function too; their pole views were not drawn again.

`AllGroundsLoad` checks that these shaders read the map only through the new functions; that is a check of the text, the pictures above were made by hand.

**Glitter at Ligeia** (found by D5): mostly not a fault of the port's formulas. The software renderer gives the same picture with 4 and with 8 samples (mean difference 2.80 of 255, structure 0.994). With the samples along the view taken by hand in the shader, as a trial, the drawn-out glitter goes away (1.50, 0.998; exposure +0.1 % instead of -3.5 %). So it probably does not show on a graphics card; that needs a look on one. Even in the trial the lowest part of the picture stays 3 to 6 % too dark. That cause was not found; `titan_ground` does not have it.

Open: the colour pictures of all other packed models (ship, suit, props) still get their smaller levels from stored values, so they are probably slightly dark from afar too; not measured. The dust ring's fallback to the terrain has no test. Not compared: the shaders of the crevice, the clear ice and the methane sea. Not checked: the cost of 8 samples and of the pole reads on a weak graphics card.

## D5: Sites in rock

**Built**
- Core, `World/Sites`: `CandorPlan`, `WallFilm`, `CandorLife`, `LigeiaPlan`, `LigeiaLife`, `SkyMap` (sky for reflections), `SitePlan.Rocks` (rocks of a place, `OnRock`), `SiteRockLook`; `World/GlbFile`. `Creatures/MarsMat`, `Creatures/TitanFilm`.
- Picture: `Entities/Sites/{Candor,Ligeia,SkyPicture}.cs`, `Render/RockPictures.cs`, `Render/Creatures/{MarsMatView,TitanFilmView}.cs`. Shaders: `site_rock.gdshaderinc` (variants `site_rock`, `_cave`, `_wall`, `_scree`), `sky_map.gdshaderinc`, `methane`, `mars_mat.gdshaderinc`, `mars_veil`, `mars_knob`, `titan_film`.
- Assets: `sites/candor_occ.bin`; the geometry of three models is also read by Core.
- `Sites`: both places, warm-up of all places at the start, `OpenSky`, and the light from the surroundings that follows it (`EnvSky.Intensity`).
- Hooks of the story: Candor `react`, `light` (does nothing, as in the browser version); Ligeia `free`, `measure`; all six anchors.
- **For D6:** `SitePlan.Rocks` / `OnRock` and `SiteRockLook` in the plan, `RockMaterial` / `AddRocks` / `Undo` / `Indoor` in `SiteBase`, `RockPictures.Load`, `SkyPicture`, `WarmUp.Sample` for `Prepare`, `sitekit.ts` for the exporter. The terrain now also loads without a graphics card, so a place can be built in a headless check as in `RockSitesLoad`.
- Shared or foreign files changed: `Assets.Model` (two users of one model: a model given back while another waits is loaded again), `RowTexture.cs`/`RingTexture.cs` (work without a graphics card), `WarmUp`, `MeshConvert` (colours), `GroundMaterials.Set` (internal), `TriBvh.ClosestPoint` (`alsoBeyond`), `CreatureContext.Fill` (voices, player), `flesh*.gdshaderinc` (`uCrAmbient`), `GameCore.Time` (public setter) and `Shot.cs` (sets the recorded game time), `check.sh` (`RockSitesLoad`), `run.mjs`, `plan.mjs`.

**Tests**
- Exporter `rocksites.ts` → `goldens/rocksites.json.gz` (139 kB), identical in two runs.
- `CandorTests` (9), `LigeiaTests` (8), all passed: anchors 1 mm, meshes 0.2 mm, cave light, veil, rafts, storm, `free`. The real `Eva` walks through the cave in, out and along the walls, and along the shore: every leg arrives within 30 frames of the browser version and 0.15 m of its place.
- Most of these tests were written after the code of Core, not before it. 3 of 17 failed at first. Fixed: the test had not made the suit active; and the nearest point of a mesh now follows the rule of three-mesh-bvh (one block lay 5 mm off).
- `RockSitesLoad` (headless, in `check.sh`): each place is built, looked at up close and taken down twice; 47 resources of the engine after every round; `Sites` allocates 0 bytes per frame inside of both.
- `RockSitesShow` (needs a picture; run with software rendering): passes at "niedrig" and "mittel"; the veil changes 26 to 27 % of a small picture, the rafts 14 %, the sea 50 %, the storm 94 %.
- `SessionsComeAndGo` with software rendering: BAD, only because the ground did not load within its 30 s; its memory limit held (203, 302, 219 MB after the three sessions), which says little while the ground is missing. Not run again with the longer limit E1 has set since.
- `check.sh` on the pushed state: all passed (slow 12, others 591, story 126, 14 engine checks).

**Software rendering**, against the recorded pictures (`compare.py`)
- `site_candor`: exposure 15.33 (recorded 15.44), luminance ratio 0.996, structure 0.999.
- `site_ligeia`: exposure 43.86 (recorded 45.45), luminance ratio 0.976, structure 0.994.
- Looked at: walls, veil with its glints, sand, sea, rafts and pebbles are where the recorded pictures have them. The rafts lie a few pixels off, probably because they drift by the seconds since loading, which are not recorded.

**Decisions and deviations**
- The sky map is calculated on a thread instead of by the graphics card (tables and map together under 1 s). It cannot be recorded in node, so its test only checks symmetry and the irradiance (within a factor of 3 of the simple sky model). While it is made anew the old one stays.
- Large blocks cast into shadow maps by the size of the map (`uCastWithin`), as in the browser version. `thriftyCasters` (heavy meshes left out of coarse maps) is not ported: Godot leaves out by box.
- The knobs of the veil take no shadows, as in the browser version; the glints in the dark of the cave come from that.

**Open points**
- The glitter of the wet shore at Ligeia is drawn out more than in the browser version, and the ground there is up to 9 % darker in the lower part of the picture. That is the shader of the terrain, not this task. The tiny disc of the sun in Titan's haze is missing in the sky.
- In the storm a bright strip two pixels high stays at the horizon, where the sea lies beyond the band of rain. There is no recorded picture of this to compare with.
- Not measured: frame times on a graphics card.

**To look at with a graphics card**
- `--shot site_candor,site_ligeia`, `--check RockSitesShow`, `--check StationLoads` (no long frame on the way there).
- Candor: the veil from 2 m while the lamp drives it back; the seam between sand and rock; light on the way in.
- Ligeia: the sea with the gust front in it and behind it; rafts from close by; costs of the sea at "niedrig" on a weak GPU.

**Review**

Compared statement by statement by reading: `candor.ts`, `ligeia.ts`, `common.ts`, `index.ts`, `mars_mat.ts`, `tit_film.ts`, `flesh.ts` and the parts of `atmosphere.ts` and `chunk.ts` they use, with plans, life, views and shaders of the port. Order of random numbers, anchors, hooks, drawing order, samplers, unloading and loading again agree. Found and fixed:

- `Render/EnvSky.cs`: light from the surroundings did not grow weaker in caves and canyons. `AmbientLightEnergy` has no effect in Godot while the sky gives all of the light, so figure and ship stayed as bright as outside, and the veil of Mars got too much light (red channel in `site_candor` 0.053 instead of 0.031). Now the energy of the background does it. Godot also multiplies the map of the surroundings by that energy when it makes it, so `env.gdshader` divides it out. `EnvMatchesThree` changes the brightness with and without a new map: it failed before (1.000 of the light instead of 0.25), now 0.250 and 0.020. The veil is now at 0.028.
- `flesh.gdshaderinc`: every normal that pointed away from the viewer was turned round; `flesh.ts` does that only for tissue drawn from both sides. By calculation 1 to 4 % of the pixels of a knob, at its outline, and less than 1 % of its light when lit from the viewer's side. Also concerns grazers, singers, the branches of the fans and the skin of the floaters. The first attempt (6a23297) was wrong, because Godot already turns normals round under `cull_front` (shown with a test scene); it was on `cloud/solo` for a short time and is corrected in e3eed92. `ShadersCompile` checks that the define and the drawn sides fit together; it does not measure the light.
- `Candor.cs`: the sand (37 000 triangles) was one mesh and always drawn whole; now in pieces like `chunkStatic`. `RockSitesLoad` failed before and passes now.

Pictures again (software rendering, structure / luminance ratio): `site_candor` 0.999 / 0.996, `site_ligeia` 0.994 / 0.976, `site_daedalus` 0.991 / 0.989, `site_verona` 0.994 / 1.000. Ligeia and Daedalus were taken before the change of the light from the surroundings. `site_candor` needs more than the 90 s of `Shot` on a busy machine without a graphics card; it was taken with a longer limit that is not committed.

Not checked: frame times and the gain from the pieces of sand on a graphics card; the sky map of Titan against independent numbers (only by reading and in the picture); figure and ship in the cave against a recording, since no reference view shows them there; grazers, singers and floaters after the change of the normals (the fans are in `site_damascus`: structure 0.997). The ground around Ligeia belongs to the review of D4. Still open from D5: the bright strip at the horizon in the storm and the missing disc of the sun in Titan's haze.

## D6: Sites in ice

**Built**
- Core, `World/Sites`: `ConamaraPlan`, `DamascusPlan`, `VeronaPlan`, `TritonFeldPlan` with `ConamaraLife`, `DamascusLife`, `TritonFeldLife`; from icekit.ts `IceMesh`, `IceNoise`, `IceLook`, `ReliefSheet`, `HeightRaster`; `CreviceWall`, `CreviceSnow`, `SmoothCurve`. `Creatures/EncFan`, `Creatures/TriChoir`, `Creatures/ChoirAtlas`.
- Picture: `Entities/Sites/{Conamara,Damascus,Verona,TritonFeld}.cs`, `Render/Creatures/{EncFanView,TriChoirView}.cs`. Shaders: `site_ice`, `site_crevice`, `site_crevice_frost`, `crevice_vapour`, `crevice_crystals`, `verona_grains`, `verona_veil`, `fan_branch`, `fan_net`, `choir_far`, `choir_near`, `site_clear_ice`.
- Hooks of the story: Conamara `openCapsule`, `capsuleGone`; Damascus `pulse`, `fan`; Triton `mood`, `wave`, `knocker`, `packKnocker`. All 13 anchors (within 1 mm). Event `knock` (`KnockEvent`). The story around the dive uses only `capsule`, `openCapsule` and `capsuleGone` of Conamara.
- Shared or foreign files changed: `GameEvents.cs` (`KnockEvent`); `SiteBase` (`SetSolid`, `IceMaterial`, `GrainMaterial`, `AddIce`, `CastBeyond`); `Sites` (four places, warm-up); `Assets` (`flip`: three.js turns pictures upside down while loading); `WarmUp.Sample` (`points`); `FarMesh.Points`, now also used by `FilamentsView`; `flesh.gdshaderinc` (its noise moved to `flesh_noise.gdshaderinc`, unchanged); `Shot.cs`; `RockSitesLoad` (its common part is now `SitesCheck`); helpers in `RockSiteTests`; `sitekit.ts`, `run.mjs`, `plan.mjs`, `check.sh` (`IceSitesLoad`).

**Tests**
- Exporter `icesites.ts` → `goldens/icesites.json.gz` (343 kB), identical in two runs.
- `IceKitTests`, `ConamaraTests`, `DamascusTests`, `VeronaTests`, `TritonFeldTests`: 38 cases, all passed: anchors, obstacles, meshes, scatter, threads of the choir, state of the animation. The real `Eva` walks the way of the story there and back at all four places and arrives as in the browser version.
- The tests of Conamara were written before its code. Those of Damascus, Verona and Triton were written together with the code and first run with it; four cases failed at first and were fixed.
- `IceSitesLoad` (headless, in `check.sh`): each place is built, looked at and taken down twice, with its hooks; 73 resources of the engine after every round; `Sites` allocates 0 bytes per frame at each place.
- `check.sh` on the pushed state: all passed (slow 36, others 692, story 126, 18 engine checks).

**Software rendering**, against the recorded pictures (`compare.py`), at "mittel"

| View | Exposure (recorded) | Luminance ratio | Structure |
|---|---|---|---|
| `site_conamara` | 5.97 (5.98) | 0.999 | 0.995 |
| `site_verona` | 177.7 (178.8) | 1.000 | 0.994 |
| `site_triton_feld` | 255.1 (255.1) | 1.004 | 0.993 |
| `site_damascus` | 306.3, set to the recorded value | 0.999 | 0.998 |

- `site_damascus` with its own exposure: 381.5 instead of 306.3, picture 21 % brighter. The fans pulse and the recorded exposure lags behind them (267 to 326 within one beat); its target there was 379.7. `Shot` always measures afresh. So take this view with `--exposure recorded`.
- `site_triton_feld` was at first 22 % too dark, because the choir gets to its brightness within seconds and `Shot` drew only a few pictures. `Shot` now lets places live through the 120 frames of the recording first. This applies to the views of all places; the others have not been taken again.
- At "hoch" all four were drawn without errors of the engine, with the recorded exposure: ratio 1.000 to 1.004, structure 0.995 to 0.998 (the recording is at "mittel"). They need 3 to 7 minutes there without a graphics card, so the 90 s of `Shot` were raised locally, not in the repository.

**Decisions and deviations**
- The picture of the threads for distant rosettes is drawn on the processor instead of a canvas. The strokes are tested, the smoothing of their edges can differ.
- three.js draws the double-sided nets of the fans in two passes, Godot in one. Their normals are negated in `fan_net`, on the assumption that Godot turns them for the back; the picture of Damascus shows no difference that speaks against it.
- The clip of the hammer is compared by its place in the cycle, because its length in the browser version is 1.6000000238 s.
- The limit of 200 m for shadows of small things is missing: the standard shaders have none.
- Left out because nothing uses them: ice sheet and even scatter in tri_choir.ts, scatter in enc_fan.ts. For phase G: `spare`, `shut`, `seat` at Conamara (marked).

**Open points**
- Conamara: the shadow of a crate starts a little farther from it and is shorter than in the browser version, and there are light stripes in the shadow below the far rafts. Verona: a thin dark line in places where the wall meets the slope. All three look like the offset of the shadow maps (`SunShadows`), which applies everywhere; the cause was not examined.
- Not drawn, only checked headless: open dome and lit cabin, rope without capsule, front of light and "answer" of the choir, beating knocker, lamp on ice. The dust at Verona cannot be told apart in its view.
- Not measured: frame times. The clear ice is probably the most expensive shader here, judging by its length only.

**To look at with a graphics card**
- `--shot site_conamara,site_verona,site_triton_feld` and `--shot site_damascus --exposure recorded`.
- Conamara: dome opening, light behind the glass. Damascus: way down into the crevice, vapour in front of the fans, lamp on the nets. Verona: dust at the edge. Triton: wave to the horizon, change from distant rosettes to threads, lamp on the ice.
- Costs of the clear ice at "niedrig" on a weak GPU.

**Review** (D6, places in the ice, fans and choir)

Compared statement by statement with the browser version: `conamara.ts`, `damascus.ts`, `verona.ts`, `triton_feld.ts`, the materials of `icekit.ts`, `enc_fan.ts`, `tri_choir.ts` with all their shaders (colours, y axis, blending, order of transparent things), states and hooks of the story, and what is handed over per frame. The calculated geometry was only skimmed; the recorded values test it.

Faults:
- `Sites.cs` (shared by all places), fixed: `WhenReady` counted as done for good after the first visit. Whoever asked for a place that had been taken down got it at once, without anchors; the browser version waits until it stands again. The checks of places now test it (failed for all four places before). No effect in the story was looked for.
- `Candor.cs` (D5), fixed: the sand was drawn behind the loading screen with another layout of points than on site, so the engine compiled it on the way there. Found by a new part of `IceSitesLoad` and `RockSitesLoad`, which compares shader, layout and kind of everything in a place with what the loading screen drew. The ice places had no gap. It sees only the current quality level; the hitch itself was not measured.
- `fan_net.gdshader`: the minus before the normal was built on an assumption. It has no effect, because the shader turns the normal to the viewer anyway: Damascus drawn in software with and without it is the same to the pixel. Removed with its comment. Both pictures were drawn with the corrected `flesh.gdshaderinc` of D5's review. Also wrong in the report of D6: three.js draws the nets in one pass, not two (`forceSinglePass`).

New: `IceSitesLoad` also tests that the capsule stays gone and the packed knocker stays away on the next visit (no fault found). `IceSitesShow` (needs a picture) draws what had never been drawn; its common part with `RockSitesShow` is now `SitesShow`, and both pass.
Looked at in software rendering, small pictures at "niedrig" and "mittel": open dome with lit lamps and screens, rope without the capsule, front of light, answer of the choir, beating knocker, lamp on the ice. Nothing looked wrong. There is no recording of the browser version for these states. The milky closed dome looks the same in the recorded view of Conamara.
Damascus once more, after `EnvSky` was changed, with the recorded exposure (software rendering): brightness ratio 0.999, structure 0.998, mean difference 1.19 of 255. With its own exposure it is still 24.6 % above the recorded one, as D6 reported.

Left as it is: the panes of the dome receive shadows, in the browser version they do not (a shader of its own would be needed).

Not checked: a real graphics card, speed (also on an Intel UHD 620), the hooks inside the running story beyond the bot in `StoryPlays`. `StationLoads` failed without a window ("figure"), with and without the change of `Sites.cs`; it is not part of `check.sh`.

check.sh on e0dad94: all passed.

## D7: Pictures of the dive under the ice

**Built**
- Core: `World/Lake/` (`IceTile(s)`, `IceShaft`, `LakeBed`, `Chimneys`, `Reef`, `CapsuleBooms`, `LakeSnow`, `LakeRows`), `Creatures/` (`EuropaChoir`, `EuropaSinger`, `EuropaGrazers`), `Game/Displays/CapsulePages.cs` (both displays of the cabin). New in `Dive`: `Grazers`, `Put`.
- Picture: `Entities/Lake/` (`DiveScene` implements `IDiveScene`; views of ceiling, bed, shaft, wreck, snow, singers, grazers, capsule and cabin; `LampShadows`), `Render/Post/WaterStage.cs` (half size, 9/7/5 steps per lamp), `Render/FloatPicture.cs`; shaders `lake_*`, `cabin_*`, `grazer*`, `water*`, `ice_tile`, `post/lake_march`, `post/lake_add`.
- During the dive only things on layer 4 are drawn, `EcholotPost.Only` switches off all other stages, the sun is hidden. Everything is drawn once while the picture is black (`Warm`).
- `Shot` can take the dive views (`ShotDive.cs`), `HudLab` has the state `lot` (both displays of the cabin).
- Shared files changed: `GameSession.cs` (`AddDive`), `EcholotPost.cs` (`Only`), `ModelMaterials.cs` (`Copy`), `CreatureArt.cs` (attributes with fewer than 4 numbers are padded), `Shot.cs`, `HudLab.cs`, `HudLab.Fights.cs`, `Dive.cs`, `Dive.Life.cs`, `ICanvas.cs` and `Canvas2D.cs` (`OnBaseline`), `Sites/MeshData.cs`, `flesh.gdshaderinc`, `flesh_body.gdshaderinc`, `cloud/check.sh` (`DiveLoads`), `tools/assets/plan.mjs` (geometry of the grazers), `goldens/run.mjs`, `goldens/displays.ts`, `DisplayTests.cs`, `ListeningCanvas.cs`, `DiveTests.cs`.

**Tests**
- `LakeTests`, `LakeRowsTests` against `goldens/lake.json.gz`: ice, shaft, ground, chimneys, reef, snow, choir, singer, grazers, booms, recorded calls of both displays; the rows the shaders read; no allocation.
- `DiveTests`: `Put_…`, `Grazers_…`, `Interface_ShowsDepthAndHeadingOfTheDive` (E1's display gets the real values), `ReferenceViews_EndWhereTheyWereRecorded` (capsule and eye within 1e-6 m of `views.json`; measured 2 to 3e-10 m).
- `DiveLoads` (headless, in check.sh): two dives each at `niedrig` and `hoch`. 56 resources after every dive, no node left, 0 bytes per frame at grazers, singers, wreck and from outside.
- `DiveShows` (needs a picture, not in check.sh): passes in software rendering at `niedrig` and `hoch`. Each part changes the picture; the shadows 0.23 % with one lamp, 0.68 % with two.
- Reference views, software rendering, 1280 x 720:

| view | exposure | luminance | mean difference | structure |
|---|---|---|---|---|
| dive_grazers | +0.0 % | 0.998 | 1.83 of 255 | 0.999 |
| dive_reveal | +0.0 % | 0.999 | 2.68 of 255 | 0.971 |

- At `hoch` (4 samples; the recording is `mittel`): 1.80 and 3.04 of 255.
- `cloud/check.sh`: All passed.

**Decisions and deviations**
- Lamp shadows: the lamps are no lights of the engine, so each gets a 1024² view that draws distances; `lake_shadow.gdshaderinc` compares like three.js (5 samples on a turned disc, same bias). Lamp 0 always, both at `hoch`. Only the materials of the lake receive them; capsule, cabin and animals do not cast, as in the browser version.
- `envMapIntensity` of the browser version is not ported: with light from `scene.environment` three.js ignores it. The same was wrong in the ship and the suit since phase B: the cockpit glass seen from outside mirrored 60 % and the gold visor 25 % more than in the browser version, where the factors have no effect. Both factors (`uMirrorGain`) are gone. No recorded picture shows either of them, so this rests on the source of three.js (`WebGLRenderer.js`, `envMap === null`).
- The ceiling is bent in the vertex shader from a small picture instead of on the processor; `IceTile` has the same in C# and is tested.
- The pictures of the two displays stay for the whole session, because their mip levels are only freed with the graphics device.
- The materials of D6 (`site_*`) are lit by sun and sky, those here by lamps through water. Shared are `standard`, `noise` and `MeshData`; nothing was written twice.

**Open points**
- In `dive_reveal` the small animals of the choir swim in other places than in the recording, and the first singer is 0.08 m away (2.57 m in `dive_grazers`, out of sight). In the difference picture this is what stands out; the rest is glitter on the ice. Choir and singers match the browser version in `LakeTests`, so a different time since the start of the dive is likely, but that was not checked.
- Speed was not measured: there was no graphics card. New costs: the half-size pass, and one or two shadow pictures of 1024² per frame.
- The displays of the cabin were seen in the dive views only; the state `lot` was checked for texts that fit, not drawn.
- The import was started once with `godot --import` by mistake; it was repeated with `import.sh`. Only the ignored cache was affected.

**To look at with a graphics card**
- `dive_grazers`, `dive_reveal`; `DiveShows` with `ECHOLOT_OUT`, at `niedrig` and `hoch`.
- A whole dive: shaft, way to the wreck, reveal, way up. No jerk when tiles of the ceiling appear, none when a dive begins.
- Shadows of the lamps on chimneys, ground and wreck while moving: no stripes, no flicker.
- Snow and bubbles from close by, the view from outside, the displays of the cabin.
- `--times` for the water pass on the slowest card, with one lamp shadow and with two.

**Review**

Compared statement by statement: `src/game/dive.ts`, `src/entities/dive/*`, `eur_singer.ts`, `eur_grazer.ts` and the materials of `flesh.ts` with the port, shaders included. In software rendering, nine moments nobody had compared (shaft and breakthrough twice each, open water, approach, sonar, outside view, lake bed; 640 x 360, "niedrig") were set beside the browser version: mean difference 1.4 to 2.8 of 255. Only the bubbles are random and stand elsewhere.

Faults, all fixed; the checks named were seen to fail before:
- `FarMesh`, `RowInstances`: "never cull" makes the engine ignore the layers of a camera, too. **Jupiter stood in the lake as a crescent** (pictures with and without). Now boxes and layers count again during the dive. Check in `DiveShows`.
- For the same reason choir, snow and bubbles were drawn into the shadow pictures of the lamps: 118,000 needless triangles per lamp at the wreck on "hoch". Now the shadows have exactly as many as in the browser version. The guard in `DiveShows` was not seen to fail by itself.
- Not only the dive: .NET could free the arrays of a mesh while the engine still read them, a rare crash while loading. Seen once by chance; with constant collections the program crashed 3 of 3 times, now 0 of 3. All meshes go through `Render/MeshArrays.cs`; new check `MeshesOutliveCollections`.
- `DiveScene.Warm`: tiles of the ceiling lay on top of each other on the way down (`DiveLoads`); the exposure began with the warm-up picture, 24 % too bright (`DiveShows`).
- Missing in the warm-up: the lake bed (1 pipeline compiled in play) and, with 4 samples per pixel, the grazers (3). Now none in the whole dive (`DiveShows`).
- `BedView`: the broken blocks cast shadows, in the browser version they do not (`DiveLoads`). `Dive.Build`: clock of the choir and drift of the snow ran on after unloading (found by reading, no test).

Open point of the builder (`dive_reveal`): it was only the time. The animals pause for the beat, so their places depend on when the dive began. With the steps of the recording the first singer is less than 0.0001 mm from the recorded place, and the choir swims where it did. `ReferenceViews_EndWhereTheyWereRecorded` demands it.

Triangles, shadow pictures included, depth pass not (the engine counts a mesh once per view). "mittel": grazers 475,000, wreck before the reveal 501,000, after it 766,000, from outside 780,000. "hoch", where both lamps cast shadows: 655,000, 748,000, **1,047,000** and **1,061,000**, so above the limit of 1 million; the browser version draws 1,093,000 and 1,164,000 there. `DiveShows` guards 1 million, and 1.1 million on "hoch".

No fault found: dives cut off in the warm-up, on the way down, in the water and on the way up, also by a change of body as when a save is loaded; the main menu while loading and diving; other quality, language and window size on the way. Rescue is only offered on foot. After the D5 change to thin tissue both reference views were taken again: mean difference 1.76 and 1.82 of 255, singers slightly closer to the recording; light from the surroundings unchanged.

Not checked: a real graphics card, and so speed. Left as they are: platelets drawn in one pass (three.js: back faces first), not measured; shadows on back faces shifted along the turned normal, where a trial changed no pixel by more than 12 levels in either view.

## D8: Ship and gear

**Built**
- *Displays of the cockpit*: the pages are in core (`Game/Displays/CockpitPages*`, `Ui/ICanvas`, `DisplayNumbers`, `DisplayTurns`); `Canvas2D` implements `ICanvas`, so dive/cabin.ts can use the same class. `CockpitScreens` only copies the pictures.
- *Prospectors*: `MachineMotion`, `MachineSparks` (core), `ProspectorModel`, `ProspectorsView`, with contact shadow, dust and the ring.
- *Posts*: `PostsView`, `PostModel` (folding, lamp), `PostPreview`, `MastRigView` (ropes, anchors), `CableView` with `CableLay` (core), `GearWarmUp`.
- *Ship*: `EntryGlow`, `DustCloud`, `LampHaze`, `TileNoise` (core); `ShipAir` with `EntryGas`, `LampCones`, `LandingDust` in one half-size picture; hull glows through `ship_skin`.
- *Labels*: `Render/Labels.cs`. The import script `pack_pictures.gd` writes the 18 pictures with writing in both languages (`assets/labels_en/*.de.res`, `*.en.res`, 57 MB). The contents of the picture change with `Loc.Lang`, without a restart. Every model of labelsEn.ts that exists is covered; `astronaut_fp.glb` is loaded by nobody.
- Scanner beam: `MachineSparksView` already started at `Astronaut.Muzzle`; compared, nothing to do.
- Fixed on the way: planets that are not drawn left a dark or bright dot of a few pixels in the top left corner with software rendering (0 / 0 in `stars.glsl`).
- Shared files changed: `Main.cs`, `Interfaces.cs` (`IClouds.Here`), `Things.cs`, `GpuPass.cs` (`PassBlend.Over`), `ModelMaterials.cs` (asks `Labels`), `Shot.cs` (`--lang en`), `stars.glsl`, `standard_body.gdshaderinc` (`STD_EMIT`), `pack_pictures.gd`, `import.sh`, `assets.mjs` (knows the new `.res` files), `run.mjs`, `check.sh`.

**Tests**
- `cloud/check.sh`: "All passed." (591 + 126 + 12 tests), on cloud/solo at effeae3, which contains all of D8.
- Unit tests against recordings of the browser version: `DisplayTests` (calls, numbers, turns, and that all texts fit, both languages), `MachineMotionTests`, `ShipFxTests`. Exporters `displays`, `machinefx`, `shipfx`.
- `GearLoads` (headless, in check.sh): gear appears, moves, folds, goes; no objects left. It was unreliable at first, because it did not wait for the figure that loads at the same time; since then 26 of 26 runs passed, 12 of them with four at a time.
- `CockpitLoads` (in check.sh): letters and widths of the font, pages, labels of all 12 models there and back. Headless it cannot load the cabin or compare the contents of textures; with software rendering it does both, and passed.
- `GearShows` (needs a picture, so not in check.sh; `checks.sh` finds it): passed with software rendering. It only measures that things change the picture; I looked at the pictures myself.
- Displays at 1280×720 with software rendering, cockpit_orbit and cockpit_moon, German and English: all readable by eye. German compared with the browser version: same layout; exposure +0.3 % and −1.3 %. There is no English recording of the browser version to compare with.
- `SessionsComeAndGo` with software rendering **failed** with its limit of 30 s per session: nothing had loaded in full, and 79 MB more were in use after the third session than after the first. With 300 s instead (local change, not committed) it passed: 483 MB after the first full session, 484 MB after the third. It has to be run with a graphics card with its own limit.

**Decisions and deviations**
- Pictures of the hull are not shrunk below "hoch": block-compressed with 4096 pixels they take no more memory than the shrunk, uncompressed ones of the browser version (calculated, not measured).
- Rings of a cable lie at every point of the curve instead of at equal distances.
- Grit and flames are drawn before the soft layers (dust, gas, cones); the order in the browser version differs.
- Normals of a post stay as at rest while it bends, as in the browser version.
- `WallLights` stays 0 in `CockpitRig` (an error of the browser version that shapes its picture).
- If labels cannot be loaded, the old ones stay and a warning is written.

**Open points**
- Phase G: `person()` and `sensors()`.
- After pulling, run `node godot/tools/assets.mjs` and `godot/tools/import.sh` once: all models are imported again, and only that writes the label files. If a picture in `labels_en` changes later, its model has to be imported again by hand.
- `--shot` has no `Receiver`, so the receiver shows "EMPFÄNGER AUS" there, unlike in the recording. In the game it exists.

**To look at with a graphics card**
- `GearShows` with `ECHOLOT_OUT=<folder>`: glow of an entry, dust of a landing on Mars, light cones in haze on Titan, preview, ropes. None of these has been compared with the browser version.
- Time of `ShipAir` on a weak GPU: not measured.
- Changing the language in the settings while a model is in view: whether the picture stops for a moment (up to 2 pictures of 4096 pixels at once).

**Review**

Compared with `src/` statement by statement: prospectors with sparks logic, dust and contact shadow; posts, preview, folding; ropes, anchors, cables; entry glow, landing dust, lamp cones, glow of the hull; the six displays, telemetry, cabin light, panes; English labels.

Faults found and fixed:
1. `ProspectorModel.cs`, `Exterior.cs`: a matrix as shader parameter left 112 bytes per frame for a prospector and 448 while the hull glows, on the heap. Now a place and a quaternion, 0 bytes. `GearLoads` and `ShipFrames` measure it and failed before; `ShipFrames` now runs in `check.sh`.
2. `MastRigView.cs` (left over): the two arrays of 75 points did not allocate in C# (measured: 0 bytes per frame in moving ropes). They still went to the engine as arrays in every frame; now they lie in a float texture of 75 x 2. Pictures of gear, posts and mast in software rendering are the same before and after, bit for bit.
3. `pack_pictures.gd` (left over): the mip levels of all colour and glow pictures in the models were averaged without decoding sRGB, and so were both languages of the labels. At level 4 a prospector had 0.905 of its brightness, posts 0.924, the capsule 0.887, Nereus 0.810, the ship 0.971 (far model 0.905), the display of the scanner 0.417. WebGL averages light. Now 0.97 to 1.03, glowing lettering 0.89 to 1.12; that rest comes from the block compression, the levels before it keep their light exactly. `ModelsConvert` checks 83 pictures and failed before. Importing the models takes 53 s instead of 35 s, peak 1361 instead of 1272 MB. **Everybody has to run `godot/tools/import.sh` once.**
4. `world_map.gdshaderinc` (left over): the Earth from above its south pole has no colours of the other pole, and its radial streaks are in the browser version too. But 15 pixels from the pole there were small edges where the anisotropic filter ends. Now both samples are mixed there; mean difference from the browser version within 40 pixels 4.08 instead of 4.43 of 255 (both software rendering). No automatic test, only the pictures.

Looked into and dropped: dust streaks read from mip level 0 where the browser version lets the card choose (landing picture changes by 0.16 of 255 on average, noise is 0.11). A wreck, posts and the storm after loading: the code does the same, unit tests cover posts and storm.

Not checked: anything on a real graphics card, so no frame times either. Not compared: shaders of sparks and tracks, engine plumes, `ship_lights`, `GroundMark`, `DustRingView`, `Canvas2D`, the helmet view. Changing language and quality while running was only read, not run. Dust, haze and entry gas were not drawn next to the browser version.

`check.sh`: All passed.

## E1: Interface

**Built**
- `core/Ui` (decides, no Godot): `SettingsPage`, `Controls`, `CreditsText` with `CreditsRoll`, `LogPages`, `MenuTexts`, `MapInfo`, `SystemMap`, `PhotoCamera`, `Facts`, `Fmt` (now also in `FmtText.cs`), `BootProgress`; `Readouts` now also has the capsule.
- `game/Ui` (draws): menus with all pages (`Menus`, `Shell`, `Pane`, `Blocks`, `Stops`, `ScrollArea`, `UiButton`), map (`MapScreen`, `MapCanvas`), logbook with recordings (`LogScreen`), photo mode (`PhotoScreen`), credits (`RollScreen`), last page, loading screen with its page for a failed start (`BootScreen`).
- Displays that were calculated but not drawn: ring and pips on prospectors (`GaugeRing`), ice sample with both rings (`IceParts`), glowing prompts, depth/heading/pressure of the capsule with the plumb line between ice and lake bed (`Dials`).
- `IUi` is complete: `Pick`, `Credits`, `OpenMap`, `OpenLog`, `Markers`. The bot notes "marke" by looking at the real list of markers.
- Changing the language rebuilds the interface; during a game it saves and returns to the main menu. All uses of `Loc` in fields, constructors and `Init` were looked through: none keeps an old text.
- Shared files changed: `GameSession` (loading screen, free flight), `RenderHost` (`ReadyShare`), `PictureSize` and `PipelineState` (`FullSize` for photos), `GameEvents` (`PhotoTaken`), `Interfaces` (`IUi.Markers`, `MarkerDef.AtEdge`), `Bot`, `StoryBench`, `cloud/check.sh`, `README`.

**Tests**
- `ScreensTests` and `UiTests`: contents of every menu page, map, logbook, credits and photo camera compared with the browser version in both languages (`goldens/screens`, `goldens/ui`, the latter now with 48 readings of the capsule).
- `--check Ui_AllTextsFit` (headless, in `check.sh`): every screen, all bodies of the map and all pages of the logbook, de and en, 1280×720, 1920×1080, 2560×1080: 1218 pages with 70602 texts, none clipped.
- `--check Ui_KeyboardOnly` (headless, in `check.sh`): every entry, all 13 settings, all bodies and destinations, all logbook pages, photo mode and choices by keyboard; menus, sliders and photo camera by gamepad.
- With software rendering: `--check Ui_Flow` (way of `tests/ui-flow.mjs`), `--check KeysPlayTheMenus`, `dev/hud.tscn -- --check` (no allocations in eight states):
  - `Ui_Flow` and `KeysPlayTheMenus` passed; the first run of `KeysPlayTheMenus` ran into its limit of 20 s for the first line, which is now 180 s because software rendering is slow. `dev/hud.tscn -- --check` passed, 0 bytes in 600 frames in all eight states; it ran before the last small change to the pips.
  - `SessionsComeAndGo` as committed (30 s) FAILS here: the ground is not loaded in time, and the sessions then stop at different points, so its memory comparison ("99 MB left behind") says nothing. With 150 s, not committed, it passed: 483 MB after session 1, 484 MB after session 3.
- `godot/cloud/check.sh`: "All passed.", 729 unit tests and 16 engine checks, both of the interface among them.
- Pictures (software rendering): menus, map, logbook, radio, photo mode, credits, last page, loading screen, choice, and the hud in flight, landing, suit, cruise, dive, prospector fight and ice compared with the browser version side by side at 1280×720 in German. Warnings, title and the test page of the markers were only looked at, not compared. Nearly all states looked at in English, twelve also at 2560×1080 in English. 1920×1080 was only measured by `Ui_AllTextsFit`, not looked at.

**Decisions and deviations**
- The browser version cannot rebind keys, it only shows them. So there is no rebinding here either.
- New: "Beenden/Quit" in both menus (a browser has its tab); pages of text move with arrows and Page keys; the left stick turns the photo camera; after a photo the place of the file is shown (`Pictures/ECHOLOT`), because no browser shows a download.
- The page for a failed start names Vulkan, Direct3D 12 and Metal instead of browsers. "Graphics card lost" is left out: Godot does not report it.
- The note under the language setting says that the game returns to the main menu (the browser version reloads the page).
- While landing the prompts stand above the subtitle; in the browser version they overlap (from B7).
- `Ui_AllTextsFit` leaves out two things on purpose: markers and names on the map follow objects and may overlap others, and the credits are only checked for width, because they roll.

**Open points**
- The rings and pips on prospectors and the displays of ice and capsule were drawn with made-up states of `dev/hud.tscn`, not in a played fight or dive.
- The pips change at once; the browser version fades them over 0.25 s.
- Phase G: everything behind `g.crew` is marked in the code.
- E3: a changed setting arrives as event "settings" (payload `Settings`), a photo as "photo". The calls to `sound` are where the browser version has them.
- The displays of the cockpit belong to D8.

**To look at with a graphics card**
- `tools/review.sh`, `--check Ui_Flow`, `--check KeysPlayTheMenus`, `--check SessionsComeAndGo`; time per frame with `dev/hud.tscn -- --perf`; thin lines and small letters at 1920×1080 and above; gamepad in the hand.

**Review**

- Compared: `src/ui`, the menu part of `src/main.ts`, `src/core/input.ts` and `src/core/settings.ts` with `core/Ui`, `game/Ui`, `GameSession`, `InputBridge`. All 470 pairs of German and English text in these files were compared by a script: what is missing in the port belongs to the crew (phase G) or to the browser, or is put together differently. Read, not tested: each of the 13 settings is used by some system; hot prompts, gauge, ice and depth come from the real systems of C1.
- Fixed, each seen failing in a test or check first (new check `Ui_Edges`, also in `check.sh`):
  - `Shell.cs`: the main menu paused the game, so sound and music behind it were as muffled as in a pause.
  - `PhotoScreen.cs`: closing the photo mode in the three frames in which it takes the picture left the whole interface invisible and the picture in full resolution. Now the picture is taken first, then the mode closes.
  - `GameUi.cs`: whoever was on the choice of language when loading ended was moved to "Continue"/"New journey", and Enter began the game.
  - `BootScreen.cs`: after a failed start the button kept its old language when the language was changed.
  - `KeyCodes.cs`: keys that print a sign were called "COMMA" or "SEMICOLON" (key M on a French keyboard) instead of "," or ";".
  - `PhotoCamera.cs`: with a field of view above about 83° the photo mode began below the 14 mm of its slider.
- Fades of the style sheet that were missing: pips 0.25 s (with a check); sight 0.25 s, its hit 0.15 s and the ring around the ice 0.12 s (by reading, without a test).
- `Ui_AllTextsFit` now also looks at 3840 × 2160 and 5120 × 1440. Tried once besides, without a problem: 3440 × 1440, 1366 × 768, 1600 × 1200, 1280 × 1024, 1024 × 600 and 2160 × 3840.
- Left as it is: for a source without a direction in the background (chorus on Triton) the Listener shows no direction, while the browser version points to the middle of the moon.
- Run: `check.sh`: all passed. In software rendering `Ui_Flow` passed (an earlier run ended without a result when the machine ran out of memory). `KeysPlayTheMenus` hit its 60 s limit for loading and passed with 900 s (not committed). `dev/hud.tscn -- --check` passed, with 0 bytes in 600 frames in all eight states.
- Not checked: a real graphics card, a real gamepad, real keyboards of other layouts, how it sounds, time per frame. `SessionsComeAndGo` was not run.

## E2: Mixer

Nobody has listened to it on loudspeakers yet.

**Built**
- `core/Audio/`: nodes (`Dsp`, `Param`, `Biquad`, `Panner`, `Limiter`, `Fft`, `Convolver`, `Spaces`, `Clip`, `SampleSource`, `MusicStream`, `Player`), graph (`Mixer`, `MediumPaths`), `AudioEngine` behind the interface `IAudioEngine`, `AudioManifest`, `AudioFiles`, and for E3 `Loudness` (LUFS after BS.1770, dBTP, clicks; the measuring part of `tests/audio_check.ts`). Until E3 the system "sound" is `PlainSound`: speech, volumes and pause.
- `game/AudioOut/MixerOutput.cs` replaces `VoicePlayer.cs`: own thread, `AudioStreamGenerator`. Check `SoundPlays` (headless): real files through threads, streams, output and shutdown.
- Exporter `godot/tools/audioweb.mjs`; goldens `webaudio.json.gz`, `audioengine.json.gz`, `loudness.json`. Package NVorbis 0.10.5 in Core.
- Shared files changed: `GameCore.cs` (`RealDt`), `GameSession.cs`, `Main.cs` (quitting waits for `Assets.AllEnded`), `Render/Assets.cs` (lasting threads), `project.godot` (mix rate 48000), `KeysPlayTheMenus.cs`, `check.sh` (leaves out `Under2ms`, runs `SoundPlays` alone at the end), `tools/review.sh`, both README files.

**Tests** (30 new cases, all pass)
- `Biquad_MatchesWebAudio`: 0.00000 dB off at five frequencies, samples at most 3.5e-5. The other nodes at most 6.5e-5 off.
- `Scene_MatchesTheWebEngine`: 11 s of the real `AudioEngine` with calculated sounds and the same calls; difference below the sound: sounds −85 dB, speech −82 dB, music −64 dB, sum −73 dB (every 331st sample compared).
- `Loop_NoClickAtSeam`: 54 real loops; the largest bend at a seam is 2.28 times the largest around it (53.9 times without the `seam` correction).
- `Mixer_10msBlock_Under2ms`: lower quartile 0.13 ms, with every filter moving 0.37 ms, slowest single block 2.9 ms; measured in the cloud only.
- `Mixer_NoAllocations`: 0 bytes in 300 renders. `NoDevice_ClockKeepsRunning`: 200 s without drift, also at 144 Hz.
- `Limiter_HoldsThePeak`: −1.97 dBTP for six full-scale tones. `Voice_DucksTheMusic`: −9.9 dB at 1 kHz.
- `SoundPlays`, three runs: 10.5 s of sound in 10.5 s, no music too late, thread ended within 7 ms.

**Decisions and deviations**
- Chromium stops calculating a node whose last source has ended, at moments that differ from run to run. The exporter therefore feeds zeros into the nodes; the port follows the WebAudio specification.
- Tolerances: music in the scene 2.5e-3 (two runs of the browser already differ by up to 1.9e-3), everything else 2e-4. `Loop_NoClickAtSeam` allows 1.6 times the surroundings or 2.5e-4 (−72 dBFS); `geyser_loop` and `wind_titan_loop` need the second limit.
- NVorbis: `SeekTo` fails on the first and the last page; `VorbisPcm` avoids both ends, tested with all music files.
- Music is streamed 5.5 s ahead, so the numbers for memory differ from the browser.
- Lead of the output: 60 ms, plus 20 ms after every shortage, at most 160 ms. The fixed 60 ms of the plan broke up when the output takes 4096 samples at once.
- Without a sound card time follows the game. If the output stops for 250 ms the clock changes over, and back when it returns.
- The engine has a random generator of its own, so that loading times cannot disturb `g.Rng`.

**To look at with a graphics card and loudspeakers**
- `--check KeysPlayTheMenus`, `--check SessionsComeAndGo`, `tools/quit.sh` (a session needs the graphics device).
- `--check SoundPlays`: listen for clicks, and for the jump back of `cruise` after about 5 s. Pull out headphones or switch the device while it plays.
- In the game: speech, pause in the middle of a line, volume.
- `dotnet test godot/tests --filter FullyQualifiedName~Under2ms` on the slowest computer.

**Review**

Compared statement by statement: `AudioEngine.ts` and `spaces.ts` with `core/Audio`, `MixerOutput` and the exporter, and every call that `director`, `score`, `foley`, `action` and `heart` make.

Fixed, each with a test unless noted:
- Music broke off when the game stood still for long (0.25 s was missing in a standstill of 8 s right after the start of a piece); in the browser it goes on. The ring now holds 10.9 s instead of 5.5 s and is refilled below 3/4. `Music_OutlastsAStandstill`.
- One gain, rate or direction that is not a number stayed in the filters and silenced everything until the end of the session; WebAudio refuses such numbers. No place in the game that produces one is known. `BadNumbers_DoNotSilenceTheRest`.
- The length of a piece in bars (`trackBars`), which the score needs, was missing in `IAudioEngine`: now `TrackBars`.
- No fault, but not tested before: `SoundPlays` now also ends four sessions in the middle of loading, music and speech. No engine, object of Godot or thread is left.

Checked without finding a fault:
- The sound thread allocates 0 bytes in 1000 rounds. It shares one lock with the game, which only takes it while there is no output. No deadlock found on quitting, by reading and in `SoundPlays`.
- Every piece of music starts at the right sample at each fourth bar and at 25 random places per file.
- No music came too late while the grounds of all 11 bodies were loading (without a graphics card).
- `webaudio.json.gz` recorded again: identical. `audioengine.json.gz` differs from run to run, as the report says; the size of the difference was not measured again.

`check.sh` has not passed in one run: with four people on the machine, `Story_Full_MatchesWeb` went over its limit of 30 s (46 s; contents equal). Everything else passed in that run, and this test passed alone afterwards (28 s and 17 s).

Not checked: real loudspeakers, unplugging a device, standstills while a graphics driver compiles shaders, Windows.

## E3: Sound direction

**Built**
- `core/Audio`: `Sound.cs`, `Sound.Events.cs` (director), `Score.cs`, `ScoreCues.cs`, `Foley.cs`, `Foley.Chance.cs`, `Foley.Events.cs`, `ActionSounds.cs`, `ActionSounds.Events.cs`, `Heart.cs`, `GameEar.cs` (everything the sound reads of other systems, in one place; does without systems that do not exist). `PlainSound` is gone.
- Hidden window: while the window is minimised the engine fades out and stands still, and so does the game (`GameSession.Frame`). Losing the focus already paused the game (`InputBridge`).
- Sounds of the interface: `ui_move`, `ui_select`, `ui_back`, at most every 70 ms of real time.
- Shared files changed: `GameSession.cs`, `Rhythm.cs` (`Shift` and `Loose` per thread, because tests run side by side; `Reset`), `GameCore.cs` (a new game resets the beat), `StoryBench.cs` (optional real sound), `KeysPlayTheMenus.cs`, `goldens/run.mjs`; in the interface `GameUi`, `UiButton`, `Stops`, `ChoiceScreen`, `MapScreen`.

**Tests**
- `Score_MatchesWeb`: every call of the engine over the bot's whole story, same tick, same order, same settings. Ending "answer": 6405 calls in 78,690 ticks. Ending "listen" with the fight on the Moon (`score-fights.json.gz`): 6439 calls in 79,540 ticks. Random numbers shared with the game, as there.
- `Sound_MatchesWeb`: the 24 one-player scenes of `tests/audio_check.ts` and one of our own ("alles") with events, places and cues they leave out. The browser code runs in Node with a silent engine; readings, events and calls are recorded (`sound-story.json.gz`, `sound-action.json.gz`, 301 and 152 kB, `--twice` identical). All calls equal, and every 2 s all loops, layers, mix and beat (relative tolerance 1e-6). Two constants changed on purpose made it fail.
- `Loudness_MatchesWeb` (category Slow): the same 24 tapes through the real engine and recordings, rendered offline, against `loudness.json`. Largest differences: sum 0.3 LU, music 0.1, sounds 0.4, voice 0.2 (limit 1). Highest peak -2.8 dBTP (limit -1). No clicks, see below.
- `ActionSoundTests`: the six tests of `tests/action_sound.ts` with the real systems.
- `SoundTests`: volumes change at once; limit of the interface sounds; the sound leaves the random numbers of the game alone; 0 bytes allocated in 1500 frames each on foot, in flight, in a fight and in a storm (silent engine).
- `Story_Full_MatchesWeb` is unchanged and passes.
- **Bug of my own, found late:** `Story_Full_MatchesWeb` failed once beside the sound tests. I did not catch the message of that run. The likely cause: a sound that had not been ended left the visible beat shifted on its thread, and the next story there ran with it. With a beat shifted on purpose the story fails at the first pulses. Now every new game begins with an unshifted beat (`NewGame_BeginsWithTheBeatOfTheBrowserVersion`); no failure in the runs since.
- `SoundPlays` (headless, in check.sh) now also plays 26 s of the game on the Moon in real time: 42 steps, all 42 heard, music and voice run, suspend and resume work, and the first of two games is gone from memory after its end. It uses the systems without picture and smooth balls as ground (`SoundSession.cs`).
- `KeysPlayTheMenus`, now with a minimised window in the middle of a line: passes in software rendering. The minimising is simulated (`Unseen`). A second run hit the 60 s limit for loading on a busy machine. A third, with that limit at 240 s and a temporary printout (neither committed), passed: moving, choosing and Esc each led to their sound.
- `cloud/check.sh`: All passed (692 + 126 + 36 tests and all engine checks), on the state that was pushed last.

**Decisions and deviations**
- The sound has its own random numbers in the game (seed of the session, changed). In the browser version it shares `Math.random` with everything.
- Clicks: the Geiger counter consists of clicks. With 4 of 8 seeds the search found the attack of a tick, so what lies within 3 ms of a planned tick does not count. Anywhere else it does.
- Single passages of a scene are printed but not limited. In three of them, all in "tauchen", the sum differs by more than 1 LU (1.1 to 4.4). Their sounds spread by 1 to 6 LU between 14 seeds of the port. The browser version lies inside that range once and just outside twice (0.1 and 0.7 LU), so I take it for chance.
- `ui_back` can hardly be heard in the browser version, because the menu stops the key event before the sound sees it. Here Esc in a menu plays it, as was evidently meant.
- Opening a menu makes no sound for the entry that is marked first.
- `audio_check.ts` cannot calculate sound in Node (no `OfflineAudioContext`). Its scenes run there with a silent engine; the loudness comes from the existing `loudness.json`.
- Not ported to C#: its measures "voice over the rest" and "beat error" and its life-cycle run with a real audio device.

**Open points**
- No source of sound is missing any more: `sites` (fans of Damascus, film of Ligeia), `clouds` (herd, lightning), `plumes` and `dive` exist under the names the sound asks for. Fans, film and herd have been tested with scripted places only, not with the real ones.
- Phase G (marked in the code): steps silent when the crew asks for it, quieter creaking of the mast, no standstill behind a hidden window.

**To look at with a graphics card, and to listen to with loudspeakers**
- Nobody has heard any of this. Calls and loudness agree with the browser version; whether it sounds right has to be listened to: start and first flight, landing, walking on Moon, Mars and Titan, a fight, the storm, the dive, the choir of Triton, the ending.
- Does the visible beat (creatures, Listener) fall together with the audible one, also with Bluetooth headphones?
- Minimise the real window in the middle of a line and bring it back; pause; change volumes while music plays.
- Interface sounds with mouse, keyboard and gamepad: not too many, not too loud.
- `KeysPlayTheMenus` on a real graphics card.

**Review**

- Compared statement by statement: `src/audio/director.ts`, `score.ts`, `foley.ts`, `action.ts`, `heart.ts` with `Sound`, `Score`, `Foley`, `ActionSounds`, `Heart`, `Rhythm`, `GameEar`; besides every place that emits an event the sound listens to (name and type of what it carries). No difference was found in these files.
- One fault found and fixed, in how the interface works together with the sound. `GameUi.Pop`/`UiState.Pop`: a screen was told that it is closed only after the pause had ended, in `src/ui/ui.ts` before. Whoever paused in the middle of a line, played a recording in the logbook and closed the logbook meanwhile lost the rest of the line: it went on and was cut at once. Shown by two tests that fail with the old order (`Pause_LineSurvivesARecordingOfTheLogbook` with the real audio engine, `Screens_CloseBeforeThePauseEnds`).
- Looked at with temporary recordings of every call to the audio engine (not committed), all in the real session without a graphics card:
  - The whole story, played by the bot: fans of Damascus, film of Ligeia, herd and lightning in the clouds, plumes and the lake start, change and end with their places. No loop of a place stayed on after it had been left.
  - 66 saves from that run, each loaded in a new session of the same process: music and loops fit the place; after a crash the ship falls silent and comes back.
  - Pause, pause behind a minimised window and photo mode, in a new game, a continued game (two places) and free exploration. Where a line was being spoken, it went on each time.
- Left as it is, because by reading the browser version does the same: after "Continue" (seen at `m0/boot`, `m8/horchen` and `m9/folge`, among others) the direction of the stage (sound of the womb; silence at Uranus) is dropped one frame later, when loading ends, so music plays there. During a cruise the wind of a world with air can be at full strength, because it is calculated from the travelling speed and an old pressure.
- Not checked: how it sounds on a real sound card; the volume settings and skipping a conversation with a held key were only read, not played.
- Run: `check.sh`: all passed. `KeysPlayTheMenus` passed as well, before the rebase onto the newest state.

## The whole game in one piece

The review of C2 named a gap: the bot's comparison with the browser version runs on smooth balls without places, dive or interface. New check `StoryPlays` (in `check.sh`): the bot plays the whole story in the real session, with the real ground, all places and creatures, dive, sound and interface, from the first line to the last page.

- Passed without a graphics card (`--headless`), each with all 42 stages in order, credits and last page, no error of the engine and no failed system: style "auto", ending "answer" (42.7 min of play in 215 s); "normal", "listen" (46.2 min in 228 s); "eilig", "answer" (26.7 min in 140 s).
- Memory of the process along the way: 1.2 to 1.9 GB, up and down with the places, no steady growth.
- For this the session had to run without a graphics device. Stars, displays, dust and gas of the ship and the air around transparent things now do without one (`Gpu.Present`, `Gpu.Make`). With a device nothing changes.
- If a system fails while loading, `--autoplay` now ends with that error. Before it waited for ever.
- The check closes the credits as with Esc: they roll in real time, and the bot plays many times faster. `--autoplay … --until free` with `--speed` therefore still ends with "kein Fortschritt" in the last stage, if the roll takes longer than 300 s of play.
- Not covered: the picture. `--autoplay auto --until free --pictures <folder>` with a graphics card gives a picture every 6 s of play; worth looking through once.

## All recorded views on the final state

Software rendering at "mittel", 1280 x 720, against `goldens/shots` with `compare.py`; ratios are Godot / web, structure 1 = same shapes in the same places. All were drawn with the limits of the repository, after the last change to the pictures of the game (d5a0001).

In that run `io_orbit` was not ready within 90 s. Cause: the plumes shift their samples in every picture, as in the browser version, so the exposure never stands still to 1 in 10,000 (largest step seen 2.5 in 10,000), and `Shot` got through only by luck; of ten repeats eight passed, one failed, and one was stopped by hand after 112 pictures, still not steady. **Loosened:** with plumes `Shot` now allows 5 in 10,000 (clouds already had 20). After that `io_orbit` was drawn 10 times out of 10, and the other six views of Io, Enceladus and Triton gave the same numbers as before. A view that does not get ready now says which part was missing.

| View | Luminance ratio | Mean difference (of 255) | Structure |
|---|---|---|---|
| `callisto_ground` | 0.998 | 2.91 | 0.995 |
| `callisto_orbit` | 0.999 | 0.99 | 1.000 |
| `clouds_jupiter` | 1.012 | 4.53 | 0.971 |
| `clouds_saturn` | 0.996 | 3.01 | 0.963 |
| `clouds_venus` | 0.999 | 0.62 | 0.999 |
| `cockpit_moon` | 0.979 | 2.49 | 0.992 |
| `cockpit_orbit` | 0.986 | 2.26 | 0.993 |
| `dive_grazers` | 0.997 | 1.82 | 0.999 |
| `dive_reveal` | 0.998 | 1.76 | 0.994 |
| `enceladus_ground` | 1.002 | 2.84 | 0.997 |
| `enceladus_orbit` | 0.996 | 0.95 | 0.998 |
| `europa_ground` | 1.000 | 3.33 | 0.994 |
| `europa_orbit` | 1.001 | 1.30 | 0.999 |
| `ganymede_ground` | 1.008 | 3.12 | 0.991 |
| `ganymede_orbit` | 0.999 | 0.79 | 1.000 |
| `io_ground` | 1.007 | 4.34 | 0.991 |
| `io_orbit` | 0.998 | 0.65 | 1.000 |
| `mars_ground` | 1.000 | 1.05 | 0.984 |
| `mars_orbit` | 1.000 | 0.79 | 1.000 |
| `mercury_ground` | 1.006 | 5.05 | 0.985 |
| `mercury_orbit` | 0.998 | 1.03 | 1.000 |
| `miranda_ground` | 0.978 | 5.70 | 0.981 |
| `miranda_orbit` | 1.001 | 1.04 | 1.000 |
| `moon_1200m_down` | 0.999 | 1.27 | 0.992 |
| `moon_2m_low_sun` | 1.008 | 6.49 | 0.978 |
| `moon_50km` | 0.999 | 1.58 | 0.997 |
| `orbit_earth_day` | 1.005 | 2.41 | 0.998 |
| `orbit_earth_limb` | 0.996 | 1.13 | 0.999 |
| `orbit_jupiter` | 0.998 | 0.60 | 1.000 |
| `orbit_saturn` | 0.999 | 0.48 | 1.000 |
| `site_candor` | 0.996 | 1.79 | 0.999 |
| `site_conamara` | 0.999 | 3.30 | 0.995 |
| `site_daedalus` | 0.989 | 3.62 | 0.991 |
| `site_damascus` | 1.206 | 9.57 | 0.997 |
| `site_ligeia` | 0.976 | 2.80 | 0.994 |
| `site_triton_feld` | 1.004 | 1.80 | 0.993 |
| `site_verona` | 1.000 | 1.55 | 0.994 |
| `titan_ground` | 1.004 | 1.89 | 0.997 |
| `titan_orbit` | 0.999 | 0.49 | 1.000 |
| `triton_ground` | 0.999 | 2.43 | 0.998 |
| `triton_orbit` | 0.999 | 0.58 | 1.000 |
