#!/bin/bash
# Starts the game again and again, closes it after different times (also while it loads) and measures how long quitting takes.
#   gpu-lock.sh offscreen.sh quit.sh [starts] [folder]
# PROGRAM="…/echolot.x86_64" tests an exported build. ARGS="--check Name" runs that instead of the menu. FIRST=0.05 LAST=4: range
# of the times in s. Slower than LIMIT seconds: native stacks of all threads go to folder/hang-<n>.txt (gdb).
# Exit code 1 if that happened, or if a run failed or crashed. folder/times.txt: run, time of closing, ms to the end, exit code.
n=${1:-20}; out=${2:-/tmp/echolot-quit}; limit=${LIMIT:-2}; mkdir -p "$out"; rm -f "$out"/{times,hang-*}.txt
program=${PROGRAM:-godot --path $(cd "$(dirname "$0")/../game" && pwd)}
bad=0; worst=0
for ((i = 1; i <= n; i++)); do
  wait=$(awk -v i="$i" -v a="${FIRST:-0.05}" -v b="${LAST:-4}" 'BEGIN { printf "%.2f", a + (i * 37 % 60) / 60 * (b - a) }')
  args=${ARGS:---quit-after $wait}; log="$out/run-$i.log"; : > "$log"
  # shellcheck disable=SC2086
  $program --display-driver wayland -- $args > "$log" 2>&1 & pid=$!
  begin=; hung=
  while kill -0 $pid 2>/dev/null; do
    now=$(date +%s%N)
    [ -z "$begin" ] && grep -qE '^(closing|ok  |BAD |[a-z]+ after )' "$log" && begin=$now
    if [ -n "$begin" ] && [ -z "$hung" ] && (( now - begin > limit * 1000000000 )); then
      hung=1; echo "run $i ($args): still there after $limit s"
      timeout 40 gdb -p $pid -batch -ex 'set pagination off' -ex 'thread apply all bt 40' > "$out/hang-$i.txt" 2>&1
      kill -9 $pid 2>/dev/null
    fi
    sleep 0.02
  done
  wait $pid 2>/dev/null; code=$?
  ms=$(( ($(date +%s%N) - ${begin:-$(date +%s%N)}) / 1000000 ))
  (( ms > worst )) && worst=$ms
  echo "$i $wait $ms $code" >> "$out/times.txt"
  if [ -n "$hung" ] || [ $code != 0 ]; then bad=$((bad + 1)); echo "run $i ($args): exit code $code after $ms ms"; fi
done
echo "$n starts, $bad bad, longest quit $worst ms, $(awk '$3 > 1600' "$out/times.txt" | wc -l) ended by the last resort"
[ $bad = 0 ]
