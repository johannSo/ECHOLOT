#!/bin/bash
# Packs the measuring mode of spike S6 as a stand-alone Linux program for the laptop:  godot/game/spikes/laptop.sh <target folder>
# Works on a copy of the project; nothing in the repository changes. Needs the export templates.
set -e
here=$(cd "$(dirname "$0")" && pwd); src=$(cd "$here/../.." && pwd); out=$(mkdir -p "$1" && cd "$1" && pwd); top=$(mktemp -d); tmp=$top/godot; mkdir "$tmp"; ln -s "$src/../src" "$top/src"; trap 'rm -rf "$top"' EXIT
rsync -a --exclude bin --exclude obj --exclude .godot --exclude assets --exclude s5 --exclude tests --exclude goldens "$src/" "$tmp/"
sed -i 's|^run/main_scene=.*|run/main_scene="res://spikes/launcher.tscn"|' "$tmp/game/project.godot"
rm -f "$tmp/game/spikes/.gdignore" "$tmp/game/spikes/bc_import.gd"
cat > "$tmp/game/export_presets.cfg" <<'E'
[preset.0]
name="Linux"
platform="Linux"
runnable=true
export_filter="all_resources"
include_filter=""
exclude_filter=""
export_path=""
[preset.0.options]
binary_format/embed_pck=false
texture_format/s3tc_bptc=true
binary_format/architecture="x86_64"
E
cd "$tmp"; dotnet build game/Echolot.csproj -v q -m:3; godot --headless --path game --import > /dev/null 2>&1 || true
godot --headless --path game --export-release Linux "$out/echolot-bench.x86_64"
cat > "$out/measure.sh" <<'E'
#!/bin/bash
# Plug in the charger, close the browser, start this, leave the computer alone for about three minutes. Result: report-*.md next to this file.
cd "$(dirname "$0")"; r=report-$(date +%H%M%S)
./echolot-bench.x86_64 --gpu-profile -- --spike bench --window --collect 100 --extra 3 --report "$PWD/$r.md" | grep "^RESULT ##"
echo "Written: $PWD/$r.md"
E
chmod +x "$out/measure.sh"; du -sh "$out"
