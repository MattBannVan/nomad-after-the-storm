#!/usr/bin/env bash
# Stage 2: Unity. Finds the editor version the project is pinned to, then runs the in-editor tests
# and a player build. Without a licensed editor it exits 10 (skipped): the headless tests in stage 4
# still cover the simulation.
#   UNITY           path to the Unity editor binary (otherwise the usual Hub locations are searched)
#   UNITY_CONTENTS  an unlicensed editor's Contents/Data folder: runs the compile check only
#   NOMAD_BUILD     macos | windows | none   (default: by host OS; Linux hosts build nothing)
set -uo pipefail
cd "$(dirname "$0")/../.." || exit 1

version=$(sed -n 's/^m_EditorVersion: //p' ProjectSettings/ProjectVersion.txt)
echo "Project is pinned to Unity $version."

unity="${UNITY:-}"
if [ -z "$unity" ]; then
  for candidate in \
    "/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity" \
    "$HOME/Unity/Hub/Editor/$version/Editor/Unity" \
    "/c/Program Files/Unity/Hub/Editor/$version/Editor/Unity.exe"; do
    [ -x "$candidate" ] && unity="$candidate" && break
  done
fi

if [ -z "$unity" ]; then
  if [ -n "${UNITY_CONTENTS:-}" ]; then
    echo "No licensed editor; compile-checking against $UNITY_CONTENTS."
    python3 tools/unity-compile-check/compile_check.py --unity "$UNITY_CONTENTS"
    exit $?
  fi
  cat <<EOF
Unity $version was not found, so the editor checks and the build are skipped.
  Install:  Unity Hub > Installs > Install Editor > $version (add Windows or Mac Build Support)
  Then:     UNITY=/path/to/Unity ./bootstrap.sh --only unity
EOF
  exit 10
fi
echo "Using $unity"
export UNITY="$unity"

if [ "${NOMAD_INSTALL:-0}" = "1" ] && ! grep -q '"com.coplaydev.unity-mcp"' Packages/manifest.json; then
  # Editor-only bridge that lets Claude, Copilot and other MCP clients drive the open editor.
  python3 - <<'EOF'
import json
path = "Packages/manifest.json"
m = json.load(open(path))
m["dependencies"]["com.coplaydev.unity-mcp"] = "https://github.com/CoplayDev/unity-mcp.git?path=/MCPForUnity#main"
m["dependencies"] = dict(sorted(m["dependencies"].items()))
json.dump(m, open(path, "w"), indent=2)
open(path, "a").write("\n")
print("Added Unity MCP to Packages/manifest.json; open the project and use Window > MCP for Unity to connect your agent.")
EOF
fi

python3 tools/generate_meta.py || exit 1
status=0
tools/run-unity-checks.sh editmode playmode || status=1

target="${NOMAD_BUILD:-}"
if [ -z "$target" ]; then
  case "$(uname -s)" in Darwin) target=macos ;; MINGW*|MSYS*|CYGWIN*) target=windows ;; *) target=none ;; esac
fi
case "$target" in
  macos) method=BuildMacOS ;;
  windows) method=BuildWindows ;;
  *) method="" ;;
esac
if [ -n "$method" ]; then
  mkdir -p Logs/unity-checks
  "$unity" -batchmode -quit -projectPath . -executeMethod "Afterfall.EditorTools.BuildCommands.$method" \
    -logFile Logs/unity-checks/build.log && echo "Player built under Builds/." || { echo "Build failed; see Logs/unity-checks/build.log"; status=1; }
else
  echo "No player build on this host (set NOMAD_BUILD=macos or windows to force one)."
fi
exit $status
