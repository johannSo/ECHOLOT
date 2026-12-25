#!/bin/bash
# Measures frame times for Gate 1. Plug in the charger, close the browser and other programs, start this, and leave the
# computer alone for about five minutes. The result is written next to this file: results/perf-<date>.txt and .json.
cd "$(dirname "$0")" || exit 1
mkdir -p results
./echolot.x86_64 -- --perf --quality mittel,niedrig --out "$PWD/results" "$@"
