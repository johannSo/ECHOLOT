#!/bin/bash
# Runs a command while holding both render slots, so only one Godot or browser window renders at a time.
# Shares its lock files with tests/shot.sh: never call that (or tests/*.sh that lock) from inside this script.
for i in 1 2; do exec {fd}>"/tmp/echolot-gl-$i.lock"; flock -w "${GPU_WAIT:-3600}" "$fd" || { echo "gpu-lock: no free slot" >&2; exit 75; }; done
exec "$@"
