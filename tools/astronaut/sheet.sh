#!/bin/bash
D=$(dirname $0); O=${ASTRO_SCRATCH:-/tmp/echolot_astronaut}; rm -f $O/work/sh_*.png; /opt/bl/bin/python $D/sheet.py $1 ${2:-8} ${3:-side} && $D/shot.sh sheet.json && montage $O/work/sh_*.png -tile x1 -geometry +1+1 $O/work/sheet_$1_${3:-side}.png
