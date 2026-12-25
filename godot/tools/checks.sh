#!/bin/bash
# Runs the engine checks one after the other, each in its own process with its own time limit:  godot/tools/checks.sh [Name …]
cd "$(dirname "$0")/.." || exit 1
names=("$@"); [ ${#names[@]} -eq 0 ] && mapfile -t names < <(grep -rhoP '^public sealed (partial )?class \K\w+(?= : (\w*Check)\b)' game/Checks | sort)
bad=0
for name in "${names[@]}"; do
  start=$SECONDS
  out=$(SIZE=1400x900 tools/gpu-lock.sh timeout "${LIMIT:-90}" tools/offscreen.sh godot --display-driver wayland --path game -- --check "$name" 2>&1); code=$?
  if [ $code -eq 0 ]; then echo "ok    $name ($((SECONDS - start)) s)"; grep "^KNOWN" <<< "$out" | sed 's/^/      /'; else
    bad=$((bad + 1)); [ $code -eq 124 ] && echo "TIME  $name: not finished after ${LIMIT:-90} s" || echo "BAD   $name (exit code $code)"
    grep -E "^FAIL|^ERROR|SHADER ERROR" <<< "$out" | head -5 | cut -c1-300
  fi
done
echo "$((${#names[@]} - bad)) of ${#names[@]} checks passed"; exit $((bad > 0))
