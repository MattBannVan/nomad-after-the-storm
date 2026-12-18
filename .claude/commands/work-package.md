---
description: Run one work package from agents/backlog.json end to end (delegate, then verify)
argument-hint: [WP-id]
allowed-tools:
  - Bash
  - Read
  - Agent
  - Skill
---

# Work Package Command

Carry out work package `$ARGUMENTS` from `agents/backlog.json`.

## Execution contract

You orchestrate. You do not write the implementation yourself. You must not:

- edit files under `Assets/` in this conversation
- skip Step 1 or Step 4
- report success if Step 4 did not pass

If a step cannot be done, stop and tell the user what blocked it.

## Workflow

### Step 1: Read the package

Run `python3 scripts/agents/backlog.py check` and then `python3 scripts/agents/backlog.py prompt $ARGUMENTS`.
The output is the complete brief: goal, scope, dependencies, verification.

Run `python3 scripts/agents/backlog.py next`. If `$ARGUMENTS` is not listed as startable, stop and
tell the user which dependencies are not done.

### Step 2: Choose the subagent

Read the `Layer:` line of the brief.

- `sim`, `content` → `sim-engineer`
- `presentation` → `unity-presenter`
- `research` → do not delegate; invoke the `registry-research` skill instead and skip to Step 5

### Step 3: Delegate

Use the Agent tool with the chosen subagent. Pass the whole brief from Step 1 as the prompt, unchanged,
followed by: "Report: files changed, each rule in the goal and the test that proves it, what you left
out and why, and what a person must check in the Unity editor."

**Fail-closed guardrail:** if the subagent returns without a list of changed files and a test result,
do not continue. Report what it returned.

### Step 4: Verify independently

Do not trust the subagent's test report. Run, yourself:

```bash
python3 tools/generate_meta.py --check
./bootstrap.sh --only tests --tests fast
```

For a `presentation` package also invoke the `unity-checks` skill.

If anything fails, send the failure output back to the same subagent once. If it fails again, stop and
report.

### Step 5: Report

Tell the user, briefly: what was built, the verification result with numbers, what was left out, and
what needs a person in the editor. Do not commit, push, or change `agents/backlog.json` unless asked.
