#!/bin/bash
# Wie shot.sh (höchstens zwei Browser maschinenweit), für tests/multi.mjs
cd "$(dirname "$0")/.."; for i in $(seq 1 6000); do for s in 1 2; do exec 9>/tmp/echolot-gl-$s.lock; if flock -n 9; then exec timeout "${T:-170}" node tests/multi.mjs "$@"; fi; done; sleep 0.5; done; echo "kein freier Slot"; exit 1
