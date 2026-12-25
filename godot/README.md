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

## Rules for code
- Ordinary readable C#: one statement per line, English names and comments. The TypeScript is dense; do not copy its layout, only its behaviour, numbers and order of evaluation.
- Keep names of systems, events, ids, settings and save fields. Name the source file at the top of each class (`// Port of src/world/height.ts`).
- True positions are `DVec3` in the axes of the reference body. Only `Place` turns them into Godot vectors.
- No allocations per frame. No packages beyond NVorbis and xUnit. Warnings are errors.
- `Echolot.Core` is always compiled with optimisation, so speed tests are meaningful in Debug.
