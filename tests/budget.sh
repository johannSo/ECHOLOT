#!/bin/bash
# Dreiecke und Zeichenaufrufe je Schauplatz zu Fuß neben dem geparkten Schiff, nach Durchgang (Bild, Kaskade 0…2) und Netz aufgeschlüsselt: tests/budget.sh <ordner für Bilder oder -> <qualität> <ort> …
cd "$(dirname "$0")/.."; go() { exec timeout --foreground "${T:-400}" nice -n 2 node tests/budget.mjs "$@"; }
for i in $(seq 1 6000); do for s in 1 2; do exec 9>/tmp/echolot-gl-$s.lock; flock -n 9 && go "$@"; done; sleep 0.5; done; echo "kein freier Slot"; exit 1
