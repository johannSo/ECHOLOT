#!/bin/bash
# Wie audio_check.mjs, aber höchstens zwei Browser gleichzeitig auf der Maschine (gemeinsame Sperre mit shot.sh).
cd "$(dirname "$0")/.."; for i in $(seq 1 600); do for s in 1 2; do exec 9>/tmp/echolot-gl-$s.lock; if flock -w 2 9; then exec timeout "${T:-300}" node tests/audio_check.mjs "$@"; fi; done; done; echo "kein freier Slot"; exit 1
