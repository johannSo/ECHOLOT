#!/bin/bash
set -e; cd "$(dirname "$0")"; T=${1:-/tmp/echolot-fan}; mkdir -p $T; O=../../public/assets/creatures; X=../../node_modules/.bin/gltf-transform
${PY:-/opt/creatures/v/bin/python} build_fan.py $T $O
$X meshopt $T/fan_raw.glb $O/enc_fan.glb --level medium --quantize-position 14 --quantize-generic 10 > /dev/null; ls -la $O/enc_fan*
