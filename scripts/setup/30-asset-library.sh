#!/usr/bin/env bash
# Stage 3: the asset library. Rebuilds the registry, writes the recipe pack and the list of objects
# that still need a model, verifies sources when the network allows it, and prints what Meshy and
# ElevenLabs would generate. It never spends credits: creation is an explicit, separate command.
set -uo pipefail
cd "$(dirname "$0")/../.." || exit 1

python3 tools/registry/registry.py all >/dev/null || exit 1
python3 tools/registry/registry.py gaps | tail -1 || exit 1
python3 tools/registry/registry.py enrich | grep -v '^registry: [0-9]* elements' || echo "(sources will be verified the next time this runs online)"
python3 tools/registry/registry.py report | sed -n '/\*\*/p'
python3 tools/generate_meta.py >/dev/null || exit 1

echo
python3 tools/assets/assets.py plan || exit 1
python3 tools/assets/assets.py audio | head -2
cat <<'EOF'

To use models you already have (spends nothing):
  python3 tools/assets/intake.py scan   "$HOME/Downloads"
  python3 tools/assets/intake.py import "$HOME/Downloads" --source "<where from, licence>"

To create the assets (uses your Meshy and ElevenLabs credits):
  python3 tools/assets/assets.py models --spend --max-credits 700
  ELEVENLABS_API_KEY=... python3 tools/assets/assets.py audio --spend
EOF
