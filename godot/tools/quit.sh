#!/bin/bash
# Starts the game again and again, closes it after different times (also while it loads) and measures how long quitting takes.
#   gpu-lock.sh offscreen.sh quit.sh [starts] [folder]      ARGS="--check Name" runs that instead of the menu
# Slower than LIMIT seconds: native stacks of all threads go to folder/hang-<n>.txt (gdb). Exit code 1 if that happened or a run failed.
n=${1:-20}; out=${2:-/tmp/echolot-quit}; limit=${LIMIT:-2}; mkdir -p "$out"; cd "$(dirname "$0")/../game" || exit 1
bad=0; worst=0
for ((i = 1; i <= n; i++)); do
  wait=$(awk -v i="$i" 'BEGIN { printf "%.2f", 0.05 + (i * 37 % 60) / 15 }')
  args=${ARGS:---quit-after $wait}; log="$out/run-$i.log"; : > "$log"
  # shellcheck disable=SC2086
  godot --display-driver wayland --path . -- $args > "$log" 2>&1 & pid=$!
  begin=; hung=
  while kill -0 $pid 2>/dev/null; do
    now=$(date +%s%N)
    [ -z "$begin" ] && grep -qE '^(closing|ok  |BAD )' "$log" && begin=$now
    if [ -n "$begin" ] && [ -z "$hung" ] && (( now - begin > limit * 1000000000 )); then
      hung=1; echo "run $i ($args): still there after $limit s"
      # The futex address minus 0x2d0 is the thread that the main thread waits for.
      timeout 40 gdb -p $pid -batch -ex 'set pagination off' -ex 'info proc mappings' -ex 'thread apply all bt 40' -ex 'thread 1' -ex 'info registers' > "$out/hang-$i.txt" 2>&1
      for ((k = 0; k < 40; k++)); do kill -0 $pid 2>/dev/null || break; sleep 0.2; done
      if kill -0 $pid 2>/dev/null; then echo "  and 8 s later"; kill -9 $pid; else echo "  ended by itself"; fi
    fi
    sleep 0.02
  done
  wait $pid; code=$?
  ms=$(( ($(date +%s%N) - ${begin:-$(date +%s%N)}) / 1000000 ))
  (( ms > worst )) && worst=$ms
  if [ -n "$hung" ] || [ $code != 0 ]; then bad=$((bad + 1)); echo "run $i ($args): exit code $code after $ms ms"; fi
done
echo "$n starts, $bad bad, longest quit $worst ms"
[ $bad = 0 ]
