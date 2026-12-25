#!/bin/bash
# build_grazer.sh : raw SDF mesh -> hi / lo LOD -> meshopt GLB
set -e; cd "$(dirname "$0")"; T=${1:-/tmp/echolot-grazer}; mkdir -p $T; O=../../public/assets/creatures; X=../../node_modules/.bin/gltf-transform
${PY:-/opt/creatures/v/bin/python} build_grazer.py $T
$X weld $T/grazer_raw.glb $T/w.glb > /dev/null
$X simplify $T/w.glb $T/hi.glb --ratio 0.13 --error 0.0014 > /dev/null; $X simplify $T/w.glb $T/lo.glb --ratio 0.035 --error 0.012 > /dev/null
for l in hi lo; do $X meshopt $T/$l.glb $O/eur_grazer_$l.glb --level medium --quantize-position 13 --quantize-generic 10 > /dev/null; $X inspect $O/eur_grazer_$l.glb | grep -E "TRIANGLES|body|gut" | head -4; done; ls -la $O
