#!/bin/bash
# Imports new and changed assets and shaders. Use this instead of "godot --import": the engine does not notice when a file
# that a .glsl shader includes, or the import script of the models, has changed, and would go on with the old result without an error.
cd "$(dirname "$0")/../game" || exit 1
cache=.godot/imported
newest=$(ls -t shaders/post/*.glslinc shaders/{noise,sstep,squall_shape}.gdshaderinc 2>/dev/null | head -1)
if [ -n "$newest" ] && [ -d "$cache" ]; then
  find "$cache" -maxdepth 1 -name '*.glsl-*' ! -newer "$newest" -delete
fi
# The same for the script that packs models
if [ -d "$cache" ]; then
  for script in import/pack_pictures.gd import/rock_pictures.gd; do
    find "$cache" -maxdepth 1 -name '*.glb-*' ! -newer "$script" -delete
  done
  # It also writes the pictures with labels, German and English
  [ -e assets/labels_en/hull_base.en.res ] || rm -f "$cache"/*.glb-*
fi
exec godot --headless --path . --import "$@"
