#!/bin/bash
# The long tests of the co-op part: whole games with two to four players, suite by suite, as tests/crewsim.mjs does for the browser version.
# At most two suites run at once. Exit code 1 if anything fails.
#   godot/cloud/crew.sh              all suites
#   godot/cloud/crew.sh kampf eis    only these
cd "$(dirname "$0")/.." || exit 1
# Suites and how many seconds each one takes on a machine with four cores, the longest first.
declare -A seconds=([idle]=1 [who]=1 [trouble]=1 [story]=1 [faelle]=1 [sturm]=1 [eis]=1 [missions]=1 [kampf]=1 [sitz]=1 [takt]=1 [tor]=1 [wire]=1 [relay]=1 [geruest]=1)
order=(trouble idle who story faelle sturm eis missions kampf sitz takt tor wire relay geruest)
