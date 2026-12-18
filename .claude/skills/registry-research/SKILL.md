---
name: registry-research
description: Fill the empty sections of the Nomad registry (historical nomad tools, modern equivalents, where found, sources) from web sources and ingest the findings. Use for registry research packages or when asked to extend the registry.
allowed-tools:
  - Bash
  - Read
  - Write
  - WebSearch
  - WebFetch
---

# Registry research

## Steps

1. Run `python3 tools/registry/registry.py gaps`. Read `tools/registry/out/research_queue.json`: each
   entry is one question with the exact JSON shape of the answer.
2. For each entry, search the web and open the pages. Record only what a page you opened supports,
   and put that page's https URL in `sources`. Prefer encyclopaedias, museums and ethnographies.
3. `game_items` may only contain ids that exist in `Assets/_Afterfall/Resources/Content/Items/*.json`.
   Check with grep. If nothing fits, leave it empty: the registry will list the object as needing an item.
4. Write one file per element to a temporary path and run
   `python3 tools/registry/registry.py ingest <file>`. A rejected file lists what is wrong; fix and retry.
5. Run `python3 tools/registry/registry.py enrich` (verifies Wikipedia sources) and then
   `python3 tools/registry/registry.py all` and `python3 scripts/site/build.py`.

## Rules

- Never edit `registry.json`, `COVERAGE.md`, `Recipes/nomad_registry.json` or `registry_assets.json`
  by hand; they are generated.
- Describe what tools were for and where they are found. Do not write instructions for making weapons
  or poisons; the game abstracts those.
- Report every claim you could not source, instead of leaving it in.
