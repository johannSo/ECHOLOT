#!/bin/bash
# Imports new and changed assets and shaders. Use this instead of "godot --import": the engine does not notice when a file
# that a .glsl shader includes has changed, and would go on with the old shader (wrong numbers, no error).
cd "$(dirname "$0")/../game" || exit 1
cache=.godot/imported
newest=$(ls -t shaders/post/*.glslinc 2>/dev/null | head -1)
if [ -n "$newest" ] && [ -d "$cache" ]; then
  find "$cache" -maxdepth 1 -name '*.glsl-*' ! -newer "$newest" -delete
fi
exec godot --headless --path . --import "$@"
