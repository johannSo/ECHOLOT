#!/bin/bash
# tests/playthrough.mjs mit Browser-Slot (höchstens zwei Browser maschinenweit); für stückweise Läufe --save/--load benutzen
# MB: so viel Speicher muss in der eigenen Speichergruppe frei sein (sonst beendet der Kernel den Browser); ohne ihn wird der Slot wieder freigegeben
cd "$(dirname "$0")/.."; MB=${MB:-1800}
frei() { local a d; a=$(awk '/MemAvailable/{print int($2/1024)}' /proc/meminfo); d=/sys/fs/cgroup/memory$(awk -F: '$2=="memory"{print $3}' /proc/self/cgroup); if [ -r "$d/memory.limit_in_bytes" ]; then local g=$(( ($(cat $d/memory.limit_in_bytes) - $(cat $d/memory.usage_in_bytes) + $(awk '/^total_inactive_file/{print $2}' $d/memory.stat)) / 1048576 )); [ $g -lt $a ] && a=$g; fi; echo $a; }
for i in $(seq 1 3600); do for s in 1 2; do exec 9>/tmp/echolot-gl-$s.lock; if flock -n 9; then for k in $(seq 1 60); do m=$(frei); if [ $m -ge $MB ]; then echo "frei $m MB"; exec timeout "${T:-300}" node tests/playthrough.mjs "$@"; fi; sleep 1; done; exec 9>&-; sleep 20; fi; done; sleep 0.5; done; echo "kein freier Slot oder zu wenig Speicher"; exit 1
