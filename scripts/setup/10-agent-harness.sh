#!/usr/bin/env bash
# Stage 1: the agent harness. Checks the tools every agent needs, prepares the repository and
# validates the work-package queue. With NOMAD_INSTALL=1 it also installs the Meshy CLI and skills.
set -uo pipefail
cd "$(dirname "$0")/../.." || exit 1
status=0

need() { # name, command, why
  if command -v "$2" >/dev/null 2>&1; then printf '  ok       %-8s %s\n' "$1" "$("$2" --version 2>&1 | head -1)"
  else printf '  MISSING  %-8s %s\n' "$1" "$3"; status=1; fi
}
want() {
  if command -v "$2" >/dev/null 2>&1; then printf '  ok       %-8s %s\n' "$1" "$("$2" --version 2>&1 | head -1)"
  else printf '  absent   %-8s %s\n' "$1" "$3"; fi
}

echo "Required tools:"
need git git "version control"
need python3 python3 "registry, asset pipeline and repository tools"
need dotnet dotnet "headless simulation build and tests (.NET SDK 10 or later)"
echo "Optional tools:"
want node node "Meshy CLI (models) needs Node.js 22 or later"
want gh gh "filing work packages as GitHub issues"
want git-lfs git-lfs "models, textures and audio are stored with Git LFS"
want meshy meshy "3D generation; install with: npm i -g meshy-cli"

# Git LFS for this clone only. The upstream commit-msg hook (tools/setup-dev.sh) is deliberately not
# installed: it rejects agent co-author trailers, and this repository is built by agents.
if command -v git-lfs >/dev/null 2>&1; then git lfs install --local >/dev/null && echo "Git LFS enabled for this clone."; fi

if [ "${NOMAD_INSTALL:-0}" = "1" ] && command -v npm >/dev/null 2>&1 && ! command -v meshy >/dev/null 2>&1; then
  echo "Installing the Meshy CLI and its agent skills..."
  npx --yes meshy-cli@latest install || status=1
fi

echo "Credentials (never stored in the repository):"
for var in MESHY_API_KEY ELEVENLABS_API_KEY; do
  if [ -n "${!var:-}" ]; then echo "  set      $var"; else echo "  not set  $var"; fi
done
[ -z "${MESHY_API_KEY:-}" ] && echo "  (Meshy also accepts a browser sign-in: meshy auth login)"

echo "Agent files:"
for f in AGENTS.md CLAUDE.md .claude/commands/work-package.md .claude/settings.json agents/README.md agents/backlog.json agents/prompts/work-package.md; do
  if [ -f "$f" ]; then echo "  ok       $f"; else echo "  MISSING  $f"; status=1; fi
done
python3 scripts/agents/backlog.py check || status=1
python3 scripts/agents/backlog.py next
exit $status
