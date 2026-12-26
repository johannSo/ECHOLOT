#!/bin/bash
# The tests of the co-op part with whole games of two to four players, suite by suite, as tests/crewsim.mjs does for the browser version.
# At most two suites run at once. Exit code 1 if anything fails.
#   godot/cloud/crew.sh              all suites
#   godot/cloud/crew.sh kampf eis    only these
# RUN="command" is put before every run, for example a script that waits until the computer has room.
cd "$(dirname "$0")/.." || exit 1
# Seconds that each suite takes on four cores while another one runs, the longest first.
order=(trouble idle who missions story relay faelle sturm eis kampf wire takt sitz tor geruest)
declare -A seconds=([trouble]=365 [idle]=325 [who]=221 [missions]=126 [story]=107 [relay]=79 [faelle]=62 [sturm]=51 [eis]=49 [kampf]=36 [wire]=30 [takt]=25 [sitz]=25 [tor]=20 [geruest]=4)

chosen=()
for name in "$@"; do
  [ -n "${seconds[$name]:-}" ] || { echo "Unknown suite: $name. There are: ${order[*]}"; exit 1; }
done
sum=0; most=0
for name in "${order[@]}"; do
  [ $# = 0 ] || [[ " $* " == *" $name "* ]] || continue
  chosen+=("$name"); sum=$((sum + seconds[$name]))
  [ "${seconds[$name]}" -gt $most ] && most=${seconds[$name]}
done
total=$(((sum + 1) / 2)); [ $total -lt $most ] && total=$most

out=$(mktemp -d); bad=0
dotnet build tests > "$out/build" 2>&1 || { grep -E "error" "$out/build" | sort -u | head -20; echo "BAD   build"; exit 1; }
echo "${#chosen[@]} suites, together about $((total / 60)) min $((total % 60)) s on four cores: ${chosen[*]}"

declare -A names started
next=0; began=$SECONDS
start() {
  local name=${chosen[$next]}
  # shellcheck disable=SC2086 # RUN may bring its own arguments
  ${RUN:-} timeout 3600 dotnet test tests --no-build --filter "Suite=$name" > "$out/$name" 2>&1 &
  names[$!]=$name; started[$!]=$SECONDS; next=$((next + 1))
}
while [ $next -lt ${#chosen[@]} ] || [ ${#names[@]} -gt 0 ]; do
  while [ $next -lt ${#chosen[@]} ] && [ ${#names[@]} -lt 2 ]; do start; done
  wait -n -p pid "${!names[@]}"; code=$?
  name=${names[$pid]}; took=$((SECONDS - started[$pid])); unset "names[$pid]"
  passed=$(grep -oE 'Passed: +[0-9]+' "$out/$name" | grep -oE '[0-9]+'); failed=$(grep -oE 'Failed: +[0-9]+' "$out/$name" | grep -oE '[0-9]+')
  # A filter that finds nothing ends without an error.
  if [ $code = 0 ] && [ "${passed:-0}" -gt 0 ]; then printf 'ok    %-9s %3d passed, %4d s\n' "$name" "$passed" $took; else
    bad=1; printf 'BAD   %-9s %3d passed, %d failed, %4d s, log: %s\n' "$name" "${passed:-0}" "${failed:-0}" $took "$out/$name"
    grep -E "\[FAIL\]|error|Aborted" "$out/$name" | sort -u | head -20 | cut -c1-250
  fi
done
[ $bad = 0 ] && echo "All passed in $((SECONDS - began)) s." || echo "NOT all passed."
exit $bad
