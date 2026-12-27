#!/usr/bin/env bash
# Stage 4: tests. Registry and tooling tests, Unity .meta coverage, then the headless simulation tests.
#   NOMAD_TEST_TIER  quick  only the classes named in NOMAD_TEST_CLASSES (default: story and content), under a minute
#                    fast   everything except the world-generation classes, about four minutes
#                    full   the whole suite, about thirteen minutes (what CI runs)
set -uo pipefail
cd "$(dirname "$0")/../.." || exit 1
status=0

python3 -m unittest discover -s tools/registry -p 'test_*.py' 2>&1 | tail -3 || status=1
python3 -m unittest discover -s scripts/agents -p 'test_*.py' 2>&1 | tail -3 || status=1
python3 -m unittest discover -s tools/assets -p 'test_*.py' --buffer 2>&1 | tail -3 || status=1
python3 tools/generate_meta.py --check || { echo "Missing .meta files: run python3 tools/generate_meta.py"; status=1; }

proj=tools/dotnet/AfterfallSim.Tests/AfterfallSim.Tests.csproj
tier="${NOMAD_TEST_TIER:-fast}"
slow="BasinTests InteriorTests RegionTests MoraleTests VehicleCompartmentTests LivestockTests"
case "$tier" in
  quick)
    filter=""
    for c in ${NOMAD_TEST_CLASSES:-StoryTests ContentAndCraftingTests RecipeGraphTests}; do filter="${filter:+$filter|}FullyQualifiedName~.$c."; done ;;
  fast)
    filter=""
    for c in $slow; do filter="${filter:+$filter&}FullyQualifiedName!~.$c."; done ;;
  full) filter="" ;;
  *) echo "unknown test tier '$tier'" >&2; exit 2 ;;
esac

# The test project targets .NET 10; a newer SDK alone runs it with roll-forward.
export DOTNET_ROLL_FORWARD="${DOTNET_ROLL_FORWARD:-Major}" DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
echo "Simulation tests ($tier)..."
log=$(mktemp)
if [ -n "$filter" ]; then dotnet test "$proj" --filter "$filter" >"$log" 2>&1; else dotnet test "$proj" >"$log" 2>&1; fi
code=$?
grep -E "^(Passed!|Failed!)|^\s+Failed |error [A-Z]+[0-9]+" "$log" | sort -u | head -40
[ $code -ne 0 ] && { status=1; echo "Full log: $log"; } || rm -f "$log"
exit $status
