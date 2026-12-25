#!/bin/bash
# renders views; waits in line for one of the machine-wide browser slots
cd "$(dirname "$0")"; exec flock /tmp/echolot-gl-${SLOT:-1}.lock timeout "${T:-500}" node shot.cjs "$@"
