#!/bin/bash
# Kormoran asset pipeline. usage: tools/ship/make.sh <workdir>   (Blender-python with bpy 5.x, numpy, scipy, pillow; node)
# 1 geometry  2 hull atlas  3 mech atlas + AO bake (Cycles CPU, tiled + resumable)  4 textures/geometry dump  5 glb
set -e
D="$(cd "$(dirname "$0")" && pwd)"; W="${1:?workdir}"; P=${PY:-/opt/bl/bin/python}; OUT="$D/../../public/assets/ship"; mkdir -p "$W/fonts" "$OUT"
[ -f "$W/fonts/BarlowCondensed-SemiBold.ttf" ] || curl -sf -o "$W/fonts/BarlowCondensed-SemiBold.ttf" https://raw.githubusercontent.com/google/fonts/main/ofl/barlowcondensed/BarlowCondensed-SemiBold.ttf
$P "$D/hull.py"                                   # canopy.json
$P "$D/build.py" "$W"
PASSES=uv $P "$D/bake.py" "$W" 2048
REUSE=1 Q_base=2 Q_normal=2 PASSES=base,rm,normal,hull $P "$D/bake.py" "$W" 2048 3
REUSE=1 PASSES=ao $P "$D/bake.py" "$W" 1024 40
$P -W ignore "$D/hulltex.py" "$W" "$W/fonts" "$W/ao_hull.npy"
$P "$D/finish.py" "$W"
$P "$D/dump.py" "$W"; node "$D/pack.mjs" "$W" "$OUT/ship.glb"
$P "$D/dump.py" "$W" lod; node "$D/pack.mjs" "$W" "$OUT/ship_lod1.glb" lod
for f in ship ship_lod1; do node "$D/check.mjs" "$OUT/$f.glb" | grep "TRIS\|extent"; done
$P "$D/savebl.py" "$W"
