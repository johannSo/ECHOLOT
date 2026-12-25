#!/bin/bash
# run.sh <scene> <shots json> <names for the sheet...>
S=${OUT:-/tmp/echolot-creatures}; mkdir -p $S/shots; cd "$(dirname "$0")"
rm -f $S/shots/m.jpg; for n in "${@:3}"; do case $n in REF*|*_s) ;; *) rm -f $S/shots/$n.png;; esac; done
for try in 1 2 3 4; do
  for w in $(seq 40); do [ $(awk "/MemAvailable/{print int(\$2/1024)}" /proc/meminfo) -gt 1800 ] && break; sleep 5; done  # shared machine: wait for memory
  node capture.mjs "$1" $S/shots "$2" ${SIZE:-960x540} 2>&1 | tail -${TAIL:-25} | tee $S/cap.log; grep -q "crashed\|closed" $S/cap.log || break; echo retry $try; sleep 8; done; T=${TILE:-2x}; shift 2; cd $S/shots; montage $(for n in "$@"; do echo $n.png; done) -background '#333' -geometry ${GEO:-900x+4+4} -quality 90 -tile $T m.jpg
