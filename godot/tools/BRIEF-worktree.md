# Extra rules for a task in its own checkout

- You are in a separate git worktree. Everything in `BRIEF.md` holds, except: work in **your** checkout, and **commit there** on your branch (plain message starting with "Godot port <task>:", no AI attribution, no push). The coordinator reviews and merges.
- `node_modules` and `godot/game/assets` are not in a fresh worktree. If you need them, link them from the main checkout (`/home/joni/Projects/Game/ECHOLOT`) and leave the links out of the commit.
- `core/Game/` holds the shared parts: `GameCore` (frame loop, systems by name), `GameTask` (use it for every async method of the game, never `Task`), `GameInput`, `ShipState`, `PipelineState`, `Interfaces.cs`, `GameEvents.cs` (payload records). `tests/Golden.cs` reads the reference data in `godot/goldens` (formats: `godot/goldens/README.md`).
- A system of the browser version becomes a class with `IGameSystem`. Where it mixes logic and picture (three.js objects), put the logic into Core and expose what the picture needs as plain properties; note at the top of the class what the Godot side has to draw. Parts that need a model or a mesh get it through a small interface.
- Vectors are value types here. `a.add(b)` in TypeScript changes `a`; watch for aliases (`const p = s.pos`) that rely on that.
- Co-op comes in phase G: leave out everything behind `g.crew` and mark the place with `// Phase G: …` in a few words.
- `Math.random()` becomes `g.Rng.Next()`, called in the same order.
- Allocate nothing per frame in `Update` and `Late` (a test with `GC.GetAllocatedBytesForCurrentThread` is a good idea).
