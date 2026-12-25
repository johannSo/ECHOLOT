#!/bin/bash
# Setup script of the cloud environment (claude.ai/code, "Setup script"). Runs as root on Ubuntu 24.04 before a session starts;
# the result is kept for later sessions if it takes less than five minutes. Installs .NET 10, ffmpeg and Godot 4.8 with C#.
# Everything that belongs to the repository is done by godot/cloud/prepare.sh.
set -e
version=4.8-stable
name=Godot_v${version}_mono_linux_x86_64
sha512=1f1c74707951bb597000bdeaabf5b2ce3df30db558abb5c6a8acd626893bd2cce17b53bca544e1f5ef7431e24670195220e77c236cf4c6eb84e07b0dd337ca6c

packages() {
  export DEBIAN_FRONTEND=noninteractive
  apt-get update -qq || true # a foreign package source may be unreachable; the install below decides
  apt-get install -y -qq --no-install-recommends dotnet-sdk-10.0 ffmpeg unzip curl ca-certificates libfontconfig1 python3-numpy python3-pil > /dev/null
}

godot() {
  mkdir -p /opt/godot
  python3 - "$1" <<'P'
import sys, zipfile
zipfile.ZipFile(sys.argv[1]).extractall("/opt/godot")
P
}

packages
file=$(mktemp)
curl -fsSL --retry 3 -o "$file" "https://github.com/godotengine/godot/releases/download/$version/$name.zip"
echo "$sha512  $file" | sha512sum --check --quiet
godot "$file"
rm -f "$file"
chmod +x "/opt/godot/$name/Godot_v${version}_mono_linux.x86_64"
ln -sf "/opt/godot/$name/Godot_v${version}_mono_linux.x86_64" /usr/local/bin/godot
dotnet --version
godot_version=$(/usr/local/bin/godot --headless --version)
echo "Godot $godot_version"
