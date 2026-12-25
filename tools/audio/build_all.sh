#!/usr/bin/env bash
# score + sfx -> master -> Opus/WebM + src/audio/manifest.json + credits/audio.md, then extra.py adds layers and heartbeat voices, action.py fight, building and storm   (after fetch_samples.sh)
set -euo pipefail; cd "$(dirname "$0")"; PY="${PY:-python3}"
for t in ${@:-$("$PY" -c "import music; print(*music.TR)")}; do "$PY" music.py "$t"; "$PY" master.py "$t"; done   # one process per track: < 2 GB
"$PY" build_sfx.py; "$PY" encode.py; "$PY" make_credits.py; "$PY" extra.py; "$PY" action.py
