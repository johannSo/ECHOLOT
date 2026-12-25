# Report: tasks C1 to E3 (branch `cloud/solo`)

Built in a cloud session without a graphics card. Every number below comes from a run in that container; pictures and speed have **not** been judged there.

General decisions:
- Several tasks ran side by side, each in a worktree of its own, and were put on `cloud/solo` one after the other (rebase, build, push). So the commits of different tasks alternate, and the order of the sections is not the order of the commits.
- The commits carry the author of the existing commits of `godot-port`.
- `src/`, `public/`, `tests/` and `tools/` are unchanged.

