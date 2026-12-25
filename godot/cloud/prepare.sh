#!/bin/bash
# Makes a fresh clone ready to work in: npm packages, converted assets, build, import. Can be repeated at any time and then only
# does what is missing. Needed once per cloud session, and again if the machine was replaced.
cd "$(dirname "$0")/../.." || exit 1
step() { # name, command …
  local start=$SECONDS log; log=$(mktemp); local name=$1; shift
  if "$@" > "$log" 2>&1; then echo "ok    $name ($((SECONDS - start)) s)"; rm -f "$log"; else echo "BAD   $name, log: $log"; tail -20 "$log"; exit 1; fi
}
command -v dotnet > /dev/null && command -v godot > /dev/null || { echo "dotnet or godot is missing. Run as root: bash godot/cloud/setup.sh"; exit 1; }
# npm writes this file at the end of an install; it is older than the lock file when packages have changed.
# Never through a link: "npm ci" would empty the folder of the other checkout.
[ -L node_modules ] || [ node_modules/.package-lock.json -nt package-lock.json ] || step "npm packages" npm ci --no-audit --no-fund
step "assets" node godot/tools/assets.mjs
step "build" dotnet build godot/Echolot.sln
step "import" godot/tools/import.sh
