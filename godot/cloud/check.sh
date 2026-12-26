#!/bin/bash
# Everything that can be tested without a graphics card: build, unit tests, import and the engine checks that need no picture.
# Exit code 1 if anything fails. The rest runs on a computer with a graphics card: godot/tools/review.sh
cd "$(dirname "$0")/.." || exit 1
out=$(mktemp -d); bad=0
dotnet build Echolot.sln > "$out/build" 2>&1 || { grep -E "error" "$out/build" | sort -u | head -20; echo "BAD   build"; exit 1; }
dotnet build relay > "$out/relay" 2>&1 || { grep -E "error" "$out/relay" | sort -u | head -20; echo "BAD   build of the relay"; exit 1; }
echo "ok    build"
# Files made from the browser version. After a pull new ones may be missing; if all are there, this takes 2 s.
node tools/assets.mjs > "$out/assets" 2>&1 || { echo "BAD   assets"; tail -20 "$out/assets"; exit 1; }
tools/import.sh > "$out/import" 2>&1 || { echo "BAD   import"; tail -20 "$out/import"; exit 1; }

declare -A jobs
tests() { # name, filter
  timeout 900 dotnet test tests --no-build --filter "$2" > "$out/$1" 2>&1 &
  jobs[$1]=$!
}
check() { # name, limit in s
  timeout "${2:-120}" godot --headless --path game -- --check "$1" > "$out/$1" 2>&1 &
  jobs[$1]=$!
}
finish() {
  for name in "${!jobs[@]}"; do
    if wait "${jobs[$name]}"; then echo "ok    $name $(grep -oE 'Passed: +[0-9]+' "$out/$name" | tr -s ' ')"; else
      bad=1; echo "BAD   $name, log: $out/$name"; grep -E "^FAIL|^ERROR|SHADER ERROR|\[FAIL\]|Error Message|Assert|error" "$out/$name" | head -12 | cut -c1-300
    fi
  done
  jobs=()
}
# The speed tests are left out: they only mean something on a quiet computer (review.sh runs them).
# The long ones of the co-op part (Category=Long) have a script of their own: godot/cloud/crew.sh
tests story "Category!=Slow&Category!=Long&FullyQualifiedName~Story"
tests others "Category!=Slow&Category!=Long&FullyQualifiedName!~Story&FullyQualifiedName!~Under8ms&FullyQualifiedName!~Under2ms"
tests slow "Category=Slow"
finish
for name in ShadersCompile PostShadersCompile BodyViewsLoad GlobeMeetsTerrain ModelsConvert MeshesOutliveCollections ShipGeometry ShipFrames AllGroundsLoad WeatherLoads GearLoads CrewLoads CrewDives CrewCamp RockSitesLoad IceSitesLoad DiveLoads CockpitLoads CloudsLoad Ui_AllTextsFit Ui_KeyboardOnly Ui_KeyboardCrew Ui_Edges; do check $name; done
finish
check ModelsReload
check StoryPlays 850 # the bot plays the whole story in the real session, 2 to 4 minutes
finish
check SoundPlays # runs in real time, so alone
finish
[ $bad = 0 ] && echo "All passed." || echo "NOT all passed."
exit $bad
