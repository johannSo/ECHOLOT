#!/bin/bash
# full pipeline: ./make.sh <workdir> [bake-res bake-spp]   (python with bpy 5, numpy, scipy, pillow; xatlas is fetched into <workdir>/pyx)
set -e; cd "$(dirname "$0")"; PY=${PY:-/opt/bl/bin/python}; WK=$(mkdir -p "$1"; realpath "$1"); DL=${DL:-$WK/dl}
if [ -z "$SKIP_TILES" ]; then
  for id in SurfaceImperfections001 SurfaceImperfections003 SurfaceImperfections007 Scratches002 Fingerprints002 Fabric030 Fabric048; do   # ambientCG, CC0
    [ -d "$DL/$id" ] || { mkdir -p "$DL/$id"; curl -fsSL -o "$DL/$id.zip" "https://ambientcg.com/get?file=${id}_1K-JPG.zip"; unzip -qo "$DL/$id.zip" -d "$DL/$id"; }
  done
  nice $PY tiles.py "$WK" "$DL"
fi
[ -d "$WK/pyx/xatlas" ] || [ -n "$PYTHONPATH" ] || { mkdir -p "$WK/pyx"; python3 -m pip download --python-version 3.13 --only-binary=:all: --no-deps xatlas==0.0.11 -d "$WK/pyx"; (cd "$WK/pyx" && unzip -qo xatlas*.whl); }
PYTHONPATH=${PYTHONPATH:-$WK/pyx} nice $PY build.py "$WK"
nice $PY bake.py "$WK" ${2:-1280} ${3:-96}; nice $PY export.py "$WK"; nice node pack.mjs "$WK" ../../public/assets/ship/cockpit.glb
