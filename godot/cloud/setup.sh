#!/bin/bash
# Setup script of the cloud environment (claude.ai/code, "Setup script"). Runs as root on Ubuntu 24.04 before a session starts;
# the result is kept for later sessions if it takes less than five minutes. Installs .NET 10, ffmpeg and Godot 4.8 with C#.
# Everything that belongs to the repository is done by godot/cloud/prepare.sh. Can be repeated.
set -e
version=4.8-stable
name=Godot_v${version}_mono_linux_x86_64
sha512=1f1c74707951bb597000bdeaabf5b2ce3df30db558abb5c6a8acd626893bd2cce17b53bca544e1f5ef7431e24670195220e77c236cf4c6eb84e07b0dd337ca6c
# The second address is the mirror of the Godot project. It needs two allowed domains, see godot/cloud/README.md.
sources=(
  "https://github.com/godotengine/godot/releases/download/$version/$name.zip"
  "https://downloads.godotengine.org/?version=4.8&flavor=stable&slug=mono_linux_x86_64.zip&platform=linux.64"
)

packages() {
  export DEBIAN_FRONTEND=noninteractive
  apt-get update -qq || true # some other package source may be unreachable; the install below decides
  apt-get install -y -qq --no-install-recommends dotnet-sdk-10.0 ffmpeg libfontconfig1 python3-numpy python3-pil > /dev/null
}

engine() {
  local file url
  file=$(mktemp)
  for url in "${sources[@]}"; do
    if curl -fsSL --retry 3 -o "$file" "$url" && echo "$sha512  $file" | sha512sum --check --quiet; then
      mkdir -p /opt/godot
      python3 -c 'import sys, zipfile; zipfile.ZipFile(sys.argv[1]).extractall(sys.argv[2])' "$file" /opt/godot
      chmod +x "/opt/godot/$name/Godot_v${version}_mono_linux.x86_64"
      ln -sf "/opt/godot/$name/Godot_v${version}_mono_linux.x86_64" /usr/local/bin/godot
      return 0
    fi
    echo "Godot is not available from $url" >&2
  done
  return 1
}

engine &
download=$!
packages
wait $download
echo ".NET $(dotnet --version), Godot $(/usr/local/bin/godot --headless --version)"
