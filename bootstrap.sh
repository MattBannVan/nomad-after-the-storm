#!/usr/bin/env bash
# Master setup: runs the four stages in order and prints one summary.
#   1 agent harness   tools, repository settings and the work-package queue the agents read
#   2 Unity build     editor checks and a player build (skipped, not failed, without a licensed editor)
#   3 asset library   registry -> recipes and asset manifest; Meshy and ElevenLabs plan (spends nothing)
#   4 testing         registry tests and the headless simulation tests
#
# Usage: ./bootstrap.sh [--only harness|unity|assets|tests] [--tests quick|fast|full] [--install]
#   --tests    which simulation test tier stage 4 runs (default: fast)
#   --install  let stage 1 install the Meshy CLI and its agent skills, and stage 2 add Unity MCP
set -uo pipefail
cd "$(dirname "$0")" || exit 1

only="" tier="fast" install=0
while [ $# -gt 0 ]; do
  case "$1" in
    --only) only="$2"; shift ;;
    --tests) tier="$2"; shift ;;
    --install) install=1 ;;
    -h|--help) sed -n '2,11p' "$0"; exit 0 ;;
    *) echo "bootstrap: unknown option $1" >&2; exit 2 ;;
  esac
  shift
done
export NOMAD_INSTALL="$install" NOMAD_TEST_TIER="$tier"

stages=("harness:scripts/setup/10-agent-harness.sh" "unity:scripts/setup/20-unity-build.sh"
        "assets:scripts/setup/30-asset-library.sh" "tests:scripts/setup/40-testing.sh")
summary=() failed=0
for entry in "${stages[@]}"; do
  name="${entry%%:*}" script="${entry#*:}"
  [ -n "$only" ] && [ "$only" != "$name" ] && continue
  printf '\n=== %s (%s) ===\n' "$name" "$script"
  bash "$script"
  code=$?
  # Exit 0 = done, 10 = skipped because something optional is absent, anything else = failed.
  case $code in
    0) summary+=("ok       $name") ;;
    10) summary+=("skipped  $name") ;;
    *) summary+=("FAILED   $name (exit $code)"); failed=1 ;;
  esac
done

printf '\n=== summary ===\n'
printf '%s\n' "${summary[@]}"
exit $failed
