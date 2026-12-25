#!/usr/bin/env bash
# Rebuilds the sample caches from the original public sources (about 6 GB of downloads, 2 GB kept).
#   MSFX=/pfad/zum/arbeitsordner tools/audio/fetch_samples.sh
# python deps: numpy scipy soundfile pyloudnorm numba matplotlib  |  tools: git curl unzip ffmpeg
set -euo pipefail
: "${MSFX:?MSFX (working directory) must be set}"; HERE="$(cd "$(dirname "$0")" && pwd)"; PY="${PY:-python3}"; export MSFX
mkdir -p "$MSFX/dl/iowa/cello" "$MSFX/perc/pedal" "$MSFX/perc/rel"; cd "$MSFX/dl"
[ -d vsco ] || git clone --depth 1 https://github.com/sgossner/VSCO-2-CE.git vsco
if [ ! -d vcsl ]; then
  git clone --filter=blob:none --no-checkout --depth 1 https://github.com/sgossner/VCSL.git vcsl
  git -C vcsl sparse-checkout set --no-cone '/*.md' '/LICENSE*' '/Idiophones/Friction Idiophones/Wine Glasses/' '/Idiophones/Struck Idiophones/' \
    '/Chordophones/Zithers/Upright Piano, Knight/' '/Chordophones/Zithers/Psaltery, Bowed and Plucked/LongBow/' '/Chordophones/Composite Chordophones/Concert Harp/' \
    '/Aerophones/Edge-blown Aerophones/' '/Aerophones/Lip Aerophones/Didgeridoo/' '/Membranophones/'
  git -C vcsl checkout HEAD
fi
U="https://theremin.music.uiowa.edu/sound%20files/MIS"
[ -f iowa/cello.zip ] || curl -fL -o iowa/cello.zip "$U/Strings/cello2012/Cello.arco.stereo.1644.1.zip"
unzip -joq iowa/cello.zip '*.aif' -d iowa/cello
for f in 40tamtam.bow 28tamtam.bow 20windgong.bow 40tamtam.pp 40tamtam.mf; do curl -fsL -o "iowa/$f.aif" "$U/Percussion/gongs%20&%20tamtams/$f.aif"; done
for f in 18crash.bow 20crash.bow 19chinese.bow 21ride.bow; do curl -fsL -o "iowa/$f.aif" "$U/Percussion/cymbals/suspended%20cymbals/bowed/$f.aif"; done
while read -r f; do p="$(find . -type f -name "$(basename "$f")" -print -quit)"; [ -n "$p" ] && { mkdir -p "$(dirname "$MSFX/perc/$f")"; cp "$p" "$MSFX/perc/$f"; } || echo "missing $f"; done < "$HERE/perc_files.txt"
cd "$HERE"; "$PY" sources.py "$MSFX/raw"; "$PY" samplelib.py; "$PY" retune.py cello violin cb psaltery recorder recorder_t glass vibes_bow
