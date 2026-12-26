#!/bin/bash
# Opens 2 to 4 windows of the game on this computer, already aboard the same ship and in the lobby. The first window casts off.
#   tools/crew.sh [2|3|4] [--from stage] [--bot] [--keep] [-- options of godot]
# --from m3/schuerfer  begin there instead of a new journey (the lobby offers "your own journey", it is chosen already).
#                      Missions: m0 to m10; a wrong stage prints the list of the mission.
# --bot                bots cast off and play in all windows, to look on. Each window writes what it knows into FOLDER/<seat>/state.
# --keep               keeps the save games of the last time (they lie in FOLDER and never touch your own ones).
# SIZE=960x540 window size, FOLDER=/tmp/echolot-crew, SOUND=all lets all windows play sound instead of only the first,
# PROGRAM="…/echolot.x86_64" uses an exported build. Closing the windows or Ctrl+C here ends everything.
# Each window counts as a computer of its own; the keys go to the window in front. Nothing leaves this computer
# unless you open the ship's address to others: the first game listens for the home network, as "At home" always does.
set -u
here=$(cd "$(dirname "$0")/.." && pwd)
n=2; from=(); bot=; keep=
while [ $# -gt 0 ]; do
  case $1 in
    2|3|4) n=$1 ;;
    --from) from=(--from "${2:?--from needs a stage, for example m3/schuerfer}"); shift ;;
    --bot) bot=1 ;;
    --keep) keep=1 ;;
    --) shift; break ;;
    *) sed -n '2,12s/^# \{0,1\}//p' "$0"; exit 2 ;;
  esac
  shift
done
bots=(); [ -z "$bot" ] || bots=(--crew-bot "$n")
size=${SIZE:-960x540}; folder=$(realpath -m -- "${FOLDER:-/tmp/echolot-crew}"); w=${size%x*}; h=${size#*x}
mkdir -p "$folder"; rm -f "$folder/ship"
# Only what this script has made there itself.
[ -n "$keep" ] || for i in 0 1 2 3; do rm -f "$folder/$i"/echolot.*.json "$folder/$i"/quit "$folder/$i"/state; done
if [ -n "${PROGRAM:-}" ]; then program=("$PROGRAM"); else
  dotnet build "$here/game/Echolot.csproj" -v q --nologo >"$folder/build.log" 2>&1 || { grep -E "error" "$folder/build.log" | sort -u | head; exit 1; }
  program=(godot --path "$here/game")
fi
pids=()
trap 'kill "${pids[@]}" 2>/dev/null' INT TERM
for ((i = 0; i < n; i++)); do
  sound=(); [ $i = 0 ] || [ "${SOUND:-}" = all ] || sound=(--audio-driver Dummy)
  "${program[@]}" --windowed --resolution "$size" --position "$((i % 2 * (w + 10) + 20)),$((i / 2 * (h + 50) + 50))" "${sound[@]}" "$@" -- \
    --crew "$folder" --seat "$i" "${from[@]}" "${bots[@]}" >"$folder/window-$i.log" 2>&1 &
  pids+=($!)
done
echo "$n windows, logs and save games in $folder"
bad=0
for i in "${!pids[@]}"; do wait "${pids[$i]}"; code=$?; [ $code = 0 ] || [[ $code =~ ^(130|137|143)$ ]] || { bad=1; echo "window $((i + 1)) ended with an error:"; grep -E "ERROR|WARNING" -A3 "$folder/window-$i.log" | head -12; }; done
exit $bad
