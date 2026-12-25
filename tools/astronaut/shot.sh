#!/bin/bash
# shot.sh <json> [glb] : retries, because the shared machine may OOM-kill the browser
O=${ASTRO_SCRATCH:-/tmp/echolot_astronaut}; for i in 1 2 3 4; do timeout 300 node $(dirname $0)/shot.cjs ${2:-/scratch/work/astronaut.glb} $O/work $O/$1 $3 2>&1 | grep -v -E "Perf|clips" | cut -c1-400 > $O/o.txt; cat $O/o.txt; grep -qE "crashed|closed" $O/o.txt || break; sleep 5; done
