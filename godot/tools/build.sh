#!/bin/bash
# Builds a program to give away:  godot/tools/build.sh [Linux|Windows]
# Result: godot/build/echolot-linux/ and echolot-linux.tar.zst (or -windows and .zip). Needs the export templates.
set -e
cd "$(dirname "$0")/.."
kind=${1:-Linux}; name=echolot-${kind,,}; out=$PWD/build/$name
[ "$kind" = Windows ] && program=echolot.exe || program=echolot.x86_64
node tools/assets.mjs | tail -1
tools/import.sh > /dev/null 2>&1
rm -rf "build/$name"; mkdir -p "$out"
log=$(mktemp); godot --headless --path game --export-release "$kind" "$out/$program" > "$log" 2>&1 || { tail -30 "$log"; exit 1; }
grep -E "^ERROR" "$log" | sort | uniq -c | head || true
[ -s "$out/${program%.*}.pck" ] || { echo "no pack was written"; tail -30 "$log"; exit 1; }
if [ "$kind" = Linux ]; then
  cp tools/laptop/* "$out/"; chmod +x "$out"/*.sh "$out/$program"
  tar -C build --zstd -cf "build/$name.tar.zst" "$name"; ls -lh "build/$name.tar.zst"
else
  (cd build && zip -qr "$name.zip" "$name"); ls -lh "build/$name.zip"
fi
du -sh "$out"
