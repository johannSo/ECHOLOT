#!/bin/bash
# full rebuild: ./deliver.sh all   |  only pack existing raw GLBs: ./deliver.sh
# prerequisites: downloads listed in credits/astronaut.md under $ASTRO_SCRATCH/dl (see common.py), python with bpy/numpy/scipy/PIL
set -e; cd "$(dirname "$0")"; PY=${PY:-/opt/bl/bin/python}; export ASTRO_SIZE=2048 FACE_SIZE=2048
W=${ASTRO_SCRATCH:-/tmp/echolot_astronaut}/work; O=../../public/assets/astronaut; mkdir -p $O
if [ "$1" = all ]; then
  $PY glove.py; $PY soft.py torso,brief,leg_L,leg_R,arm_L,arm_R,cap_L,cap_R,cuff_L,cuff_R; $PY head.py; $PY decals.py; $PY build.py; $PY ao.py; $PY face.py; $PY paint.py; $PY scanner.py; $PY anim.py; $PY export.py main+lod+fp
fi
node pack.mjs $W/astronaut.glb $O/astronaut.glb
node pack.mjs $W/astronaut_lod1.glb $O/astronaut_lod1.glb --ratio suit_soft=.38,suit_hard=.36,face=.17,eyes=.35 --error .04
node seat.mjs
node shade.mjs
node pack.mjs $W/astronaut_fp.glb $O/astronaut_fp.glb
node pack.mjs $W/scanner.glb $O/scanner.glb
