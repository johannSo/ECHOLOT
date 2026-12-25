#!/bin/bash
# Fills game/s5 with six models in five import variants and three planet maps for spike S5. Afterwards: godot --headless --path godot/game --import
set -e
cd "$(dirname "$0")/.."; A=assets; [ -f $A/ship/ship.glb ] || { echo "run godot/tools/assets.mjs first" >&2; exit 1; }
variant() { # name, embedded_image_handling, import script
  for m in ship/ship ship/cockpit astronaut/astronaut props/rocks_lunar creatures/enc_fan creatures/eur_grazer_hi; do
    b=$(basename $m); mkdir -p s5/$1/$b; cp $A/$m.glb s5/$1/$b/
    if [ "$1" = raw ]; then printf '[remap]\n\nimporter="keep"\n' > s5/raw/$b/$b.glb.import; continue; fi
    sed -e "s/embedded_image_handling=.*/embedded_image_handling=$2/" -e "s|import_script/path=.*|import_script/path=\"$3\"|" \
      -e '/^uid=/d;/^path=/d;/^source_file/d;/^dest_files/d' $A/$m.glb.import > s5/$1/$b/$b.glb.import
  done
}
variant lossless 3 ""; variant basis 2 ""; variant extract 1 ""; variant bc 3 res://spikes/bc_import.gd; variant raw
mkdir -p s5/ktx; cp $A/bodies/moon/color.ktx2 s5/ktx/moon.ktx2; cp $A/bodies/ariel/color.ktx2 s5/ktx/ariel.ktx2; cp $A/bodies/earth/clouds.ktx2 s5/ktx/
