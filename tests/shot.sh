#!/bin/bash
# Wie shot.mjs, aber höchstens zwei Browser gleichzeitig auf der Maschine (Software-Rendering).
cd "$(dirname "$0")/.."; for i in $(seq 1 600); do for s in 1 2; do exec 9>/tmp/echolot-gl-$s.lock; if flock -n 9; then exec timeout "${T:-170}" node tests/shot.mjs "$@"; fi; done; sleep 0.5; done; echo "kein freier Slot"; exit 1
