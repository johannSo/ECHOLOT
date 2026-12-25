#!/bin/bash
# ui-shots.mjs mit derselben Sperre wie shot.sh
cd "$(dirname "$0")/.."; for i in $(seq 1 600); do for s in 1 2; do exec 9>/tmp/echolot-gl-$s.lock; if flock -n 9; then exec timeout "${T:-170}" node tests/ui-shots.mjs "$@"; fi; done; sleep 0.5; done; echo "kein freier Slot"; exit 1
