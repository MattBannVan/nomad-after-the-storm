# CLAUDE.md

@AGENTS.md

## For Claude Code in this repository

- Start a work package with `/work-package WP-03`. It reads the package from `agents/backlog.json`,
  hands it to the right subagent and verifies the result. Do not implement a package in the main
  conversation: the subagent keeps the reading out of this context.
- Two subagents: `sim-engineer` for the pure C# layers (no Unity needed) and `unity-presenter` for
  `Assets/_Afterfall/Scripts/Presentation` and `Editor` (needs the Unity editor open with Unity MCP).
- "Run the tests" means `./bootstrap.sh --only tests --tests fast`. While iterating, use the quick
  tier with the package's own classes (see the `nomad-tests` skill).
- Plan first for anything touching more than three files. One package per session; `/clear` between
  packages.
- Never run `tools/assets/assets.py` with `--spend`, and never `git push`, without being asked in
  this conversation.
