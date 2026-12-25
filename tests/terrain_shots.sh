#!/bin/bash
# Reiht sich in die maschinenweite Browser-Warteschlange ein (höchstens zwei gleichzeitig): erst freie Plätze probieren, sonst an einem Platz warten.
cd "$(dirname "$0")/.."; go() { exec timeout --foreground "${T:-400}" nice -n 2 node tests/terrain_shots.mjs "$@"; }
for s in 1 2; do exec 9>/tmp/echolot-gl-$s.lock; flock -n 9 && go "$@"; done
exec 9>/tmp/echolot-gl-$((1+RANDOM%2)).lock; flock -w 3000 9 && go "$@"; echo "kein freier Slot"; exit 1
