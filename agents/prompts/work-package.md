# {{id}}: {{title}}

You are working in the repository `nomad-after-the-storm`, a Unity 6 survival game built on the
MIT-licensed AFTERFALL simulation. Read `AGENTS.md` first; it is short and its rules are binding.

**Your role:** {{agent}}

## Goal

{{goal}}

## Where to work

Layer: **{{layer}}**. Change only what the goal needs, inside:

{{scope}}

Depends on: {{depends}} (already merged). If you find one of these is missing something you need,
stop and say so in the pull request instead of rebuilding it.

## How to work

1. Find the nearest existing system and copy its shape: how it is defined in content JSON, ticked,
   saved, validated and tested. `docs/ARCHITECTURE.md` lists every system and its tick rate.
2. Write the tests first, in `Assets/Tests/EditMode` (pure NUnit). State each rule the goal names as
   one test. Tests must be deterministic: fixed seeds, no wall-clock time.
3. Implement in the simulation layers (no `UnityEngine` there). New saved state must load from older
   saves. New content must pass `ContentValidator`.
4. Run the quick tier while you work, then the fast tier before you finish:

   ```bash
   NOMAD_TEST_CLASSES="{{test_classes}}" ./bootstrap.sh --only tests --tests quick
   ./bootstrap.sh --only tests --tests fast
   ```

5. Run `python3 tools/generate_meta.py` so every new file under `Assets/` has a `.meta`.
6. Update the one document that describes what you changed (`docs/ARCHITECTURE.md`,
   `docs/CONTENT_PIPELINE.md` or `docs/CONTROLS.md`).

## Done means

- Verification passes: {{verify}}.
- Every rule in the goal has a test that fails without your change.
- Existing tests pass unchanged, or the pull request explains each one you had to change.
- The pull request description lists: what was built, what was left out and why, and anything a
  person must check in the Unity editor.

Do not add dependencies, rename upstream namespaces or folders, or touch files outside the scope
unless the goal cannot be met otherwise; if so, say which and why.
