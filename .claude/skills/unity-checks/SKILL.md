---
name: unity-checks
description: How to verify presentation work in the Unity editor for this repository - console, EditMode and PlayMode tests, the scripted tour and a player build. Use after changing anything under Presentation, Editor or Assets/_Nomad.
user-invocable: false
---

# Unity checks

Needs Unity 6000.3.28f1 with an activated licence. Set `UNITY` to the editor binary, for example
`/c/Program Files/Unity/Hub/Editor/6000.3.28f1/Editor/Unity.exe`.

## With the editor open (Unity MCP)

1. Trigger a recompile and read the console. Zero errors, and no new warnings from files you changed.
2. Run the EditMode and PlayMode tests from the Test Runner through Unity MCP and read the results.
3. Enter Play Mode, exercise what you changed, and read the console again.

## From the command line (editor closed)

```bash
tools/run-unity-checks.sh editmode playmode     # results in Logs/unity-checks/
tools/run-unity-checks.sh tour                  # scripted playthrough of every system; macOS build
./bootstrap.sh --only unity                     # tests plus a player build for this OS
```

Unity cannot run in batch mode while the same project is open in the editor.

## Without a licence

`UNITY_CONTENTS=<editor Contents or Data folder> ./bootstrap.sh --only unity` compile-checks every
assembly against Unity's reference DLLs. It catches API and type errors only; it does not run anything.

## Models brought in with tools/assets/intake.py

They land in `Assets/_Nomad/Generated/Models/<id>/model.<ext>` and are listed in `tools/assets/generated.json`.
`.fbx` and `.obj` import as they are; `.glb` and `.gltf` need the `com.unity.cloud.gltfast` package (WP-16).
Check each in the editor for scale (a person is about 1.8 m), up axis, pivot at the feet, and materials.

## Report

State which of these you ran and the numbers. If none could run, say the work is unverified in Unity.
