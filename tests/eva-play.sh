#!/bin/bash
# Wie shot.sh (höchstens zwei Browser maschinenweit), für tests/eva-play.mjs; wartet blockierend auf einen Platz
cd "$(dirname "$0")/.."; for i in $(seq 1 700); do for s in 1 2; do exec 9>/tmp/echolot-gl-$s.lock; if flock -w "$((i > 1 ? 1 : 0))" 9; then exec timeout "${T:-170}" node tests/eva-play.mjs "$@"; fi; done; done; echo "kein freier Slot"; exit 1
