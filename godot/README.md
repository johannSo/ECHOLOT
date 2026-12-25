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
godot --headless --path godot/game --import         # import after new assets
godot/tools/gpu-lock.sh godot/tools/offscreen.sh godot --display-driver wayland --path godot/game -- --shot <view> <out.png>
godot/tools/gpu-lock.sh godot/tools/offscreen.sh godot --display-driver wayland --path godot/game -- --check <Name>
```
- `gpu-lock.sh` lets only one Godot or browser window render at a time. Hold it only while rendering, never while building.
- `offscreen.sh` gives the window an invisible display on the real GPU. Frame times for the gates are measured in a visible window instead.
- `--check` runs one of the tests that need the engine and exits with 0 or 1.

## How the picture is built
- `Main` builds the `GameCore` and calls `Step`. `Render/RenderHost` is its `IFrameHost`: camera, sun, global uniforms, then every `IRenderPart` in the order it was added. New parts get their own class and are added in `Main`; they do not change `RenderHost`.
- The camera stands at (0, 0, 0). Nodes are moved only with `RenderHost.Place(node, truePos)`.
- Shaders include `shaders/globals.gdshaderinc` (light, lamps) and work in scene axes with the camera at 0. Own lighting: everything but the sun goes to `EMISSION`; the sun goes to `SPECULAR_LIGHT` in `light()`, times `ATTENUATION`. Values from `fragment()` reach `light()` through varyings. Avoid names Godot already uses (`E`, `PI`, `TAU`).
- Ground: `core/World/TileTree` and `RockField` decide (no Godot), `Render/Terrain` and `Render/Rocks` draw, `Render/Surface` loads and frees. Materials that lie on the ground include `shaders/surf.gdshaderinc` (reflection, light from the sky, far shadows) and take the look with `Terrain.ApplyLook`.
- Casters: Godot draws all four shadow splits in every frame, so large things need tight boxes. `Render/SunShadows.Splits` tells what reaches a split, `Render/Chunks` divides large meshes.
- `godot --gpu-profile … --check GroundCost` prints triangles, draw calls and times of the ground. `dotnet test --filter "Category!=Slow"` leaves out the 45 s descent.
- Models use `shaders/standard.gdshader`.
- `Render/Assets` loads files on threads and returns `GameTask`s.
- Measured patterns and traps: `game/spikes/RESULTS.md`.

## Rules for code
- Ordinary readable C#: one statement per line, English names and comments. The TypeScript is dense; do not copy its layout, only its behaviour, numbers and order of evaluation.
- Keep names of systems, events, ids, settings and save fields. Name the source file at the top of each class (`// Port of src/world/height.ts`).
- True positions are `DVec3` in the axes of the reference body. Only `Place` turns them into Godot vectors.
- No allocations per frame. No packages beyond NVorbis and xUnit. Warnings are errors.
- `Echolot.Core` is always compiled with optimisation, so speed tests are meaningful in Debug.
