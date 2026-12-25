# Report: tasks C1 to E3 (branch `cloud/solo`)

Built in a cloud session without a graphics card. Every number below comes from a run in that container; pictures and speed have **not** been judged there.

General decisions:
- Several tasks ran side by side, each in a worktree of its own, and were put on `cloud/solo` one after the other (rebase, build, push). So the commits of different tasks alternate, and the order of the sections is not the order of the commits.
- The commits carry the author of the existing commits of `godot-port`.
- `src/`, `public/`, `tests/` and `tools/` are unchanged.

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

