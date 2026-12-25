#!/bin/bash
# Runs a command on an invisible Wayland display with the real GPU, so test windows never appear on the desktop.
# SIZE=1920x1080 changes the virtual monitor. Needs mutter. stdout and stderr arrive merged on stdout, the exit code is kept.
# Combine: gpu-lock.sh offscreen.sh godot --display-driver wayland …
d=$(mktemp -d); trap 'rm -rf "$d"' EXIT; mkfifo "$d/out"; cat "$d/out" & reader=$!
export NO_AT_BRIDGE=1 GTK_A11Y=none ECHOLOT_D="$d" ECHOLOT_WL="echolot-$$"
dbus-run-session -- mutter --headless --wayland --no-x11 --wayland-display "$ECHOLOT_WL" --virtual-monitor "${SIZE:-1280x720}" -- \
  bash -c 'env -u DISPLAY WAYLAND_DISPLAY="$ECHOLOT_WL" "$@" > "$ECHOLOT_D/out" 2>&1; echo $? > "$ECHOLOT_D/code"' _ "$@" > "$d/log" 2>&1
if [ ! -f "$d/code" ]; then kill $reader 2>/dev/null; echo "offscreen: display did not start" >&2; tail -20 "$d/log" >&2; exit 70; fi
wait $reader; exit "$(cat "$d/code")"
