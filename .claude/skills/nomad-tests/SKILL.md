---
name: nomad-tests
description: How to run the headless simulation tests of this repository in three tiers (quick, fast, full) and read the result. Use whenever tests need to be run or a test failure needs to be investigated.
user-invocable: false
---

# Nomad tests

The simulation is tested without Unity. The NUnit files in `Assets/Tests/EditMode` are compiled and
run by `tools/dotnet/AfterfallSim.Tests`.

## Tiers

| Tier | Command | Takes | Use |
|---|---|---|---|
| quick | `NOMAD_TEST_CLASSES="StoryTests PersistenceTests" ./bootstrap.sh --only tests --tests quick` | under a minute | while iterating; name the classes your change touches |
| fast | `./bootstrap.sh --only tests --tests fast` | about 4 minutes | before reporting done; skips the six world-generation classes |
| full | `./bootstrap.sh --only tests --tests full` | about 13 minutes | only when world generation, livestock, morale or vehicles changed; CI runs it on every pull request |

Exit code 0 and a line starting `Passed!` mean success. On failure the script prints the failed test
names and the path of the full log; read the log for the assertion message.

## One test

```bash
DOTNET_ROLL_FORWARD=Major dotnet test tools/dotnet/AfterfallSim.Tests/AfterfallSim.Tests.csproj \
  --filter "FullyQualifiedName~StoryTests.Chapters_AdvanceInOrder"
```

## Rules for new tests

- Pure NUnit, namespace `Afterfall.Tests`, one class per system, file in `Assets/Tests/EditMode`.
- Start from `TestSupport.NewSession(seed)`; fix the seed; set `s.Threats.SpawningEnabled = false`
  unless threats are the subject.
- Advance time with `TestSupport.Run(session, seconds)`, never with the wall clock.
- New saved state needs a save and load test (see `StoryTests.SaveAndLoad_KeepTheChapter...`).
- After adding a file under `Assets/`, run `python3 tools/generate_meta.py`.

## Also checked by CI

```bash
dotnet build tools/dotnet/AfterfallSim/AfterfallSim.csproj -c Release -warnaserror
dotnet format whitespace tools/dotnet/AfterfallSim.Tests/AfterfallSim.Tests.csproj --verify-no-changes
python3 tools/generate_meta.py --check
```
