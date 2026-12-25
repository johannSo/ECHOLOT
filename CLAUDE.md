# ECHOLOT: rules for agents

Two versions live here: the browser game (`src/`, TypeScript, three.js) and its port to Godot 4.8 with C# (`godot/`), on branch `godot-port`.

**For the port, read first:** `docs/PLAN_GODOT.md` (sections 1, 3, 4, 6, 7, 10 and your task), `godot/README.md`, and the parts of `docs/ENGINE.md` about your systems. In a cloud session also `godot/cloud/README.md`.

## Rules for the port
- Never change `src/`, `public/`, `tests/` or `tools/`: the browser version is the reference. Never touch or push `main`.
- One branch per task. Plain commit messages ("Godot port C1: …"), no AI attribution, no session links. No pull requests unless asked.
- Every task follows the same cycle: write the named tests, see them fail, port the files, see them pass, commit.
- A system of the browser version becomes a class with `IGameSystem`. Logic goes to `godot/core` (no Godot there), pictures to `godot/game`. What the picture needs is a plain property.
- Use `GameTask` for every async method of the game, never `Task`. `Math.random()` becomes `g.Rng.Next()`, called in the same order.
- `DVec3` is a value type. `a.add(b)` in TypeScript changes `a`: watch for aliases such as `const p = s.pos`.
- Allocate nothing per frame in `Update` and `Late`. The slowest computer to support has an Intel UHD 620, so judge every full-screen pass by that.
- Co-op comes in phase G. Until then leave out what is behind `g.crew` and mark the place with `// Phase G: …`.
- Import with `godot/tools/import.sh`, never with `godot --import`.
- No invented results. If something failed or was not run, say so. A test may only be loosened with a reason in the report.
- No personal data and no details of anybody's computer in the repository: it is public.
