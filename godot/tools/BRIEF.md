# Rules for agents working on the port

Read first: `docs/PLAN_GODOT.md` (sections 1, 3, 4, 6, 7 and your task), `PLAN.md` §3, `docs/ENGINE.md` (the parts about your systems), `godot/README.md`.

- Work in `/home/joni/Projects/Game/ECHOLOT`, branch `godot-port`. Several agents share this checkout. Touch only the files of your task; if you must change a shared file, keep the change small and list it in your report.
- **Do not commit, stash, switch branches, reset or push.** The coordinator commits after a review.
- Never change `src/`, `public/`, `tests/`, `tools/` or `docs/`. Report plan changes instead of writing them.
- Do the work yourself, without subagents.
- Machine "pc": Fedora 45, GTX 1080, i7 X 980 (6 cores, 12 threads, no AVX), 24 GB. The minimum spec is a laptop with an Intel UHD 620, so judge cost by that. Up to four agents run at once: use at most 3 threads for long jobs.
- Rendering (Godot window or browser) only through `godot/tools/gpu-lock.sh godot/tools/offscreen.sh …`. Hold the lock briefly, never while building. Nothing may appear on the desktop.
- The browser version runs at http://127.0.0.1:5173 (vite dev server). Do not stop it.
- If a build fails because of another agent's unfinished file, wait a minute and retry. For isolation build with your own output: `dotnet test godot/tests --artifacts-path /tmp/echolot-<task>`.
- Make slow commands finish sooner: split independent parts and run them at the same time within the thread limit. A script that checks or measures should take about a minute unless a reliable answer needs longer. Never skip a check to save time.
- No invented results. If something fails or was not run, say so. A test may only be loosened with a reason in the report.
- Temporary files go to `/tmp/echolot-<task>/`. No personal data or project details to outside services.
- Install missing tools with `sudo dnf` if really needed, and report it.

Final report, short: what was built (files), test results with numbers, deviations from the plan and why, open problems, changes to shared files.
