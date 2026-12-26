# Working on the port in the cloud

The cloud writes code and tests what needs no graphics card. **Pictures, speed and the played game are checked on a computer with a graphics card.** Cloud machines have none: software rendering did not finish one reference view in 280 s.

## For the agent in a cloud session

1. `bash godot/cloud/prepare.sh` makes the clone ready (packages, assets, build, import; a few minutes). Repeat it if the machine was replaced. If `dotnet` or `godot` is missing, run `bash godot/cloud/setup.sh` first.
2. `git switch -c cloud/<task> origin/godot-port`, or `git switch cloud/<task>` if it already exists on GitHub. Check that the tasks yours depends on (table below) are in `godot-port`. If one is missing, stop and say so.
3. Do **only** your task. Commit after each step and push `cloud/<task>` each time: a paused machine can be replaced, and then only pushed work is left.
4. Before you finish: `bash godot/cloud/check.sh` must pass. Then let **one** fresh subagent review the whole diff against the browser version and the plan, and fix what it finds. No workflows, no other subagents.
5. Write `godot/cloud/reports/<task>.md`: what was built, test results with numbers, deviations and decisions (for section 10 of the plan), open points, and **what has to be looked at with a graphics card** (views, places in the game, what should be seen there). Do not edit `docs/PLAN_GODOT.md`; several sessions would collide there.
6. Merge the newest `origin/godot-port` into your branch, run `check.sh` again, push. Do not merge into `godot-port` yourself.

Good to know:
- Pictures you have not seen are not finished. Port shaders line by line, and write in the report that the picture is unchecked. Never claim that a view matches.
- The reference pictures are in `godot/goldens/shots`; you can look at them.
- An engine check that needs a graphics card can be written here; name it in the report. Checks without a picture belong into the list in `check.sh`.
- After changes to the co-op part also run `bash godot/cloud/crew.sh` (or only the suites concerned, `crew.sh kampf eis`). Every test with the trait Category=Long needs a trait Suite that is listed there.
- `check.sh` finds mistakes in `.gdshader` and `.glsl` files. It cannot tell whether they draw the right thing.
- Several sessions work at the same time. Keep changes to shared files (`Main.cs`, `RenderHost.cs`, `GameCore.cs`, `Interfaces.cs`, `GameEvents.cs`) small and list them in the report.
- A small open question: decide, and write it down. A question that changes the game: put it in the report and go on with something else.

## Order

At most four sessions at once. A wave starts when the one before it has been reviewed and merged.

| Wave | Task | Needs | Views to compare afterwards |
|---|---|---|---|
| 1 | **c1** machines, posts, ice, jolts, storm, dive (logic) | – | – |
| 1 | **d1** distant bodies, rings, aurora | – | `orbit_*` |
| 1 | **d4** all surfaces | – | `*_orbit` `*_ground` |
| 1 | **e2** mixer | – | – |
| 2 | **c2** all missions | c1 | – |
| 2 | **d2** clouds and their creatures | d1 | `clouds_*` |
| 2 | **d3** weather and particles | – | – |
| 2 | **d8** ship and gear | c1 | `cockpit_*` |
| 3 | **d5** sites in rock | d4 | `site_candor` `site_ligeia` |
| 3 | **d6** sites in ice | c1, d3, d4 | `site_conamara` `site_damascus` `site_verona` `site_triton_feld` |
| 3 | **d7** dive | c1 | `dive_*` |
| 3 | **e3** sound direction | c2, e2 | – |
| 4 | **e1** interface | c2 | – |
| – | F1 to F3 and Gate 2 | all above | with a graphics card, not in the cloud |
| 5 | **g1** co-op: shared state | Gate 2 | – |
| 6 | **g2** co-op: network and relay | g1 | – |
| 6 | **g3** co-op: figures and interface | g1 | – |
| – | H release | all | with a graphics card, not in the cloud |

## Notes on the tasks

What to port and which tests to write is in section 8 of the plan. This is what has changed since:

- **c1:** Interfaces for `posts` and `machines` exist in `Interfaces.cs`. Open places are marked `// Phase C`. The assertions are in `tests/action_*.ts`.
- **c2:** `Missions/{Mission,Moon,InnerSystem}.cs` show the pattern. `Bot.cs` lacks the parts marked `// Phase C`. The Europa dive needs the small autopilot described in the `about` of the story files. Tests may take 60 s in total: run the 16 runs side by side.
- **d1:** Earth, distant balls, the sun, stars and `Globe` exist. A body with a picture of its own is an `IBodyView` (see `EarthView`).
- **d2:** (Done; `Clouds` has replaced the stand-in `CloudTone`.) Clouds are a full-screen stage of order 10, creatures are transparent objects after it (S4 in `game/spikes/RESULTS.md`).
- **d3:** Stages 8 (plumes) and 9 (squall) of the picture chain. If a stage only dims and adds light, use `PassBlend.Veil`.
- **d4:** Height functions, tiles and looks of all bodies are ported and tested in Core. Find out first what the picture side (`Terrain`, `Rocks`, `Surface`, `terrain.gdshader`) still lacks for the other ten bodies.
- **d5, d6:** `Sites/Daedalus.cs` with `DaedalusPlan.cs` is the pattern; `SiteBase` says how to add a place. Test anchors against data that is already in `goldens`; where none exists, say so in the report, because the exporter `godot/tools/siteweb.mjs` needs a graphics card.
- **d8:** The six cockpit displays are finished. Missing are glow of the entry, light cones, the rolling dust cloud, English lettering on models, and pictures of posts, machines and prospectors.
- **e1:** `Shell`, `Pane`, `Menus`, HUD and markers exist in a small version (marks: `Phase E`).
- **e2:** NVorbis is allowed as a package. Loops carry `seam` values, described in `godot/tools/assets.mjs`. Replaces `VoicePlayer`.
- **e3:** The reference is `goldens/score.json.gz`.
- **g2:** Deploying the relay to a server needs the owner's go-ahead. Test against a local container.

## For the computer with the graphics card

```bash
godot/cloud/start.sh c1            # starts one cloud session (or --print: only shows the text, to paste at claude.ai/code)
godot/tools/review.sh c1           # tests cloud/c1 merged into godot-port: everything, with engine checks, speed test and pictures
```
`review.sh` never changes your branches. When its result is good and the pictures look right:
```bash
git switch godot-port && git pull && git merge --no-ff origin/cloud/c1 && git push
```
Then take the decisions of the report over into section 10 of the plan, tick the boxes and delete the report.

### Setting up the environment (once)
1. Connect GitHub at [claude.ai/code](https://claude.ai/code) and install the Claude GitHub App on this repository. Without the app `claude --cloud` tries to upload the folder instead, and this one is over the limit of 100 MB.
2. There: environment selector → **New environment**. Name `echolot`, network access **Limited** with package managers allowed, allowed domains `downloads.godotengine.org` and `godot-releases.nbg1.your-objectstorage.com` (second source for Godot, in case GitHub refuses the download), setup script: choose the file `godot/cloud/setup.sh`. Environment variables: `BASH_DEFAULT_TIMEOUT_MS=600000`.
3. In a terminal: `claude`, then `/remote-env`, and pick `echolot`.
