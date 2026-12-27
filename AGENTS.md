# Working on Nomad: After the Storm

A Unity 6 survival game built on the MIT-licensed AFTERFALL simulation (`upstream` remote).
The vision, the reuse catalogue and the plan are in `site/`; the work queue is `agents/backlog.json`.

## Rules

1. **Simulation first.** Game rules live in `Assets/_Afterfall/Scripts/{Core,Domain,Persistence,Services}`:
   pure C# 9, netstandard2.1, no `UnityEngine`. Unity code in `Presentation` only renders state and
   sends commands. If a rule can be tested without Unity, it belongs in the simulation.
2. **Content is data.** Items, recipes, buildings, technologies and the story are JSON in
   `Assets/_Afterfall/Resources/Content`. The loader rejects unknown fields; `ContentValidator`
   checks every reference. Prefer new data over new code.
3. **Do not hand-edit generated files.** `Recipes/nomad_registry.json`, `tools/registry/registry.json`,
   `tools/registry/COVERAGE.md` and `tools/assets/registry_assets.json` come from
   `python3 tools/registry/registry.py all`. Change `tools/registry/seed.json` or add a findings file.
4. **Keep upstream mergeable.** Do not rename the `Afterfall` namespaces, assemblies or folders.
   New Unity assets of ours go under `Assets/_Nomad`.
5. **Deterministic and saved.** Every random draw uses a saved stream; new state must round-trip
   through a save and load from older saves (docs/decisions/ADR-0004-save-format.md).
6. **Every file under `Assets/` needs a `.meta`:** run `python3 tools/generate_meta.py`.
7. **Never spend credits unasked.** `tools/assets/assets.py` creates nothing without `--spend`.
   Keys come from the environment (`MESHY_API_KEY`, `ELEVENLABS_API_KEY`), never from a file in Git.

## Commands

```bash
./bootstrap.sh                                   # harness, Unity, asset library, tests; one summary
./bootstrap.sh --only tests --tests quick        # under a minute: NOMAD_TEST_CLASSES="StoryTests ..."
./bootstrap.sh --only tests --tests fast         # about four minutes: all but world generation
./bootstrap.sh --only tests --tests full         # about thirteen minutes: what CI runs
python3 tools/registry/registry.py all           # rebuild registry, recipe pack, coverage report
python3 scripts/agents/backlog.py next           # packages each agent can start
python3 scripts/agents/backlog.py prompt WP-05   # the prompt for one package
```

With only a .NET SDK newer than 10 installed, the scripts set `DOTNET_ROLL_FORWARD=Major` for you;
set it yourself when calling `dotnet test` directly.

## Where things are

| What | Where |
|---|---|
| Systems, tick rates, entity model | `docs/ARCHITECTURE.md` |
| Content file formats | `docs/CONTENT_PIPELINE.md` |
| Item capabilities (food, tool, trap, camp, readable...) | `docs/items/ITEM_SYSTEM.md` |
| World generation | `docs/WORLD_GENERATION.md`, `docs/world/` |
| Test levels and the scripted tour | `docs/TESTING.md` |
| Story chapters and objectives | `Assets/_Afterfall/Resources/Content/story.json`, `Domain/Story` |
| Registry (needs, functions, elements, assemblies) | `tools/registry/` |
| Meshy and ElevenLabs asset list | `tools/assets/manifest.json` |
| Taking in models already downloaded | `tools/assets/intake.py` (`scan`, then `import --source`) |

## Checks before a pull request

- The fast test tier passes; CI runs the full suite, `dotnet format --verify-no-changes`, a
  warnings-as-errors build and the `.meta` check.
- Presentation changes cannot be verified without Unity. Say so in the pull request and list what a
  person should look at in the editor.
- Upstream's commit hook forbids agent co-author trailers; this repository allows them. Do not
  offer agent-attributed commits to upstream.
