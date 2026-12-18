# Agents

Three agents carry the work. Each takes whole work packages from `backlog.json`; none of them needs
the others' context, only the merged repository.

| Agent | Takes | Why this agent | How it is checked |
|---|---|---|---|
| **GitHub Copilot coding agent** | Simulation and content packages (`layer: sim`, `content`) | Works from an issue to a pull request with no machine of yours involved; the simulation needs no Unity | CI runs the full headless suite on every pull request |
| **Claude Code** (with the Unity editor and Unity MCP) | Presentation packages (`layer: presentation`) | Needs to open the editor, read its console, run PlayMode tests and the scripted tour | `tools/run-unity-checks.sh` on the machine with Unity |
| **Grok** (live web search) | Registry research and review (`layer: research`) | Answers the registry's research prompts from sources it opens; reviews merged work without sharing the author's blind spots | `registry.py ingest` rejects malformed findings; `enrich` verifies sources |

## Running a package

```bash
python3 scripts/agents/backlog.py next          # what each agent can start now
python3 scripts/agents/backlog.py prompt WP-05  # the complete prompt for that package
python3 scripts/agents/backlog.py issues --create   # one GitHub issue per package (assign to Copilot)
```

- **Copilot:** assign the issue to Copilot. Review the pull request when CI is green.
- **Claude Code:** in the repository, with Unity open and Unity MCP connected
  (`./bootstrap.sh --only unity --install` adds the package): run `/work-package WP-03`.
- **Grok:** paste the prompt together with `tools/registry/out/research_queue.json`; save the JSON it
  returns and run `python3 tools/registry/registry.py ingest <file>`.

When a package merges, set its `status` to `done` in `backlog.json`; `next` then releases the
packages that depended on it.

## Why the prompts look the way they do

`prompts/work-package.md` is one template for every package. It was shaped by what cost time in
the first packages:

- **Name the nearest existing system.** The base has 441 scripts; an agent told to "add herds" reads
  for an hour, one told to "extend `Domain/Animals/Livestock.cs` the way `ZombieSystem` is ticked and
  saved" starts in minutes.
- **Tests before code, one per rule in the goal.** The goal sentences are the acceptance list.
- **Three test tiers.** The full suite takes 13 minutes; the quick tier runs the package's own
  classes in under a minute, so an agent can iterate dozens of times per session.
- **Scope is a list of folders.** Packages for different agents touch different folders, so they
  can run at the same time without merge conflicts.
- **Say what was left out.** A pull request that lists its omissions is reviewed in a fraction of
  the time of one that claims everything.

## Claude Code setup

The repository carries a Claude Code configuration built on the command → agent → skill pattern from
[shanraisshan/claude-code-best-practice](https://github.com/shanraisshan/claude-code-best-practice):

| Piece | File | Role |
|---|---|---|
| Memory | `CLAUDE.md` (imports `AGENTS.md`), `.claude/rules/simulation.md` | Short always-loaded rules; the simulation rules load only when those folders are touched |
| Command | `.claude/commands/work-package.md` | `/work-package WP-id`: reads the brief, delegates, verifies independently, reports. It may not implement or skip verification |
| Subagents | `.claude/agents/sim-engineer.md`, `unity-presenter.md` | Do the work in their own context, so the main conversation stays small |
| Skills | `.claude/skills/nomad-tests`, `unity-checks`, `registry-research` | How to test, how to verify in Unity, how to research; preloaded into the subagents |
| Settings | `.claude/settings.json` | Test and registry commands run without prompts; spending credits, committing and pushing always ask |

Practices taken from that repository and applied here: keep `CLAUDE.md` far under 200 lines; "run the
tests" must work on the first try; one package per session; plan before multi-file changes; have a
different model check the result (Copilot's review on the pull request, Grok in WP-23).
None of this configuration has been run in Claude Code yet; adjust it after the first package.
