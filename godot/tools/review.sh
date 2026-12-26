#!/bin/bash
# Tests a branch from the cloud on a computer with a graphics card, merged into the newest godot-port:
#   godot/tools/review.sh c1|solo [view …]       (views: names from goldens/views.json; without any, those of the table in cloud/README.md)
# Works in a checkout of its own and never changes your branches. Pictures, logs and the report: <checkout>-results/<task>/
cd "$(dirname "$0")/../.." || exit 1
main=$PWD; task=${1,,}; shift
[ -n "$task" ] || { echo "usage: review.sh task [view …]"; exit 1; }
dir=${REVIEW_DIR:-$HOME/.cache/echolot-review}; out=$dir-results/$task; bad=0
branch=${REVIEW_BRANCH:-origin/cloud/$task}
mkdir -p "$out"
exec > >(tee "$out/result.txt") 2>&1 # what failed can still be read afterwards
git fetch origin || exit 1
git rev-parse -q --verify "$branch" > /dev/null || { echo "There is no branch $branch."; exit 1; }
[ -d "$dir" ] || git worktree add --detach "$dir" origin/godot-port || exit 1
cd "$dir" || exit 1
[ -z "$(git status --porcelain --untracked-files=no)" ] || { echo "$dir has changes of its own. Look at them first."; exit 1; }
git checkout --detach origin/godot-port || exit 1
if ! git merge --no-ff --no-edit "$branch"; then
  git merge --abort
  echo "BAD   does not merge into godot-port. Resolve that on cloud/$task first."
  exit 1
fi
outside=$(git diff --name-only origin/godot-port HEAD | grep -vE '^godot/')
[ -n "$outside" ] && printf 'LOOK  changed outside of godot/: %s\n' $outside
[ -e node_modules ] || ln -s "$main/node_modules" node_modules # prepare.sh installs nothing through a link

echo "== build, unit tests, checks without a picture"
godot/cloud/prepare.sh && godot/cloud/check.sh || bad=1

echo "== speed test"
if dotnet test godot/tests --no-build --filter "FullyQualifiedName~Under8ms|FullyQualifiedName~Under2ms" > "$out/speed.log" 2>&1; then echo "ok    speed"; else
  bad=1; echo "BAD   speed, log: $out/speed.log"
fi

echo "== engine checks with the graphics card"
LIMIT=${LIMIT:-240} godot/tools/checks.sh || bad=1

views=("$@")
if [ ${#views[@]} -eq 0 ]; then
  mapfile -t views < <(python3 - "$task" <<'P'
import fnmatch, json, re, sys
rows = [line for line in open("godot/cloud/README.md", encoding="utf-8") if f"| **{sys.argv[1]}** " in line]
wanted = re.findall(r"`([^`]+)`", rows[0].split("|")[4]) if rows else []
for view in json.load(open("godot/goldens/views.json", encoding="utf-8"))["views"]:
    if sys.argv[1] == "solo" or any(fnmatch.fnmatch(view, pattern) for pattern in wanted):
        print(view)
P
)
fi
if [ ${#views[@]} -gt 0 ]; then
  echo "== pictures"
  for view in "${views[@]}"; do
    # The fans pulse, and the recorded exposure lags behind their light. A fresh measurement is a fifth brighter, in the browser version too.
    exposure=(); [ "$view" = site_damascus ] && exposure=(--exposure recorded)
    if ! SIZE=1400x900 godot/tools/gpu-lock.sh timeout 120 godot/tools/offscreen.sh godot --display-driver wayland --path godot/game -- \
      --shot "$view" "$out/$view.png" "${exposure[@]}" > "$out/$view.log" 2>&1; then
      bad=1; echo "BAD   $view was not taken, log: $out/$view.log"
      continue
    fi
    if text=$(python3 godot/tools/compare.py "godot/goldens/shots/$view.webp" "$out/$view.png" --out "$out/$view-sheet.png"); then word=ok; else word=BAD; bad=1; fi
    printf '%-5s %-18s %s\n' "$word" "$view" "$(head -n 1 <<< "$text")"
  done
  echo "Look at the sheets: $out/*-sheet.png"
fi

if [ -f "godot/cloud/reports/$task.md" ]; then cp "godot/cloud/reports/$task.md" "$out/report.md"; echo "Report of the session: $out/report.md"; else
  bad=1; echo "BAD   godot/cloud/reports/$task.md is missing"
fi
[ $bad = 0 ] && echo "All tests passed. Now look at the pictures." || echo "NOT all passed."
exit $bad
