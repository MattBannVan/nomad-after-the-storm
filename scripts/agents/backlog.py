#!/usr/bin/env python3
"""The work-package queue in agents/backlog.json.

    check            validate ids, agents, dependencies (no cycles)
    next             packages each agent can start now
    prompt WP-05     the full prompt to hand to that package's agent
    issues [--create]  one GitHub issue per unfinished package (prints them unless --create)
"""
import argparse
import json
import os
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
BACKLOG = os.path.join(ROOT, "agents", "backlog.json")
TEMPLATE = os.path.join(ROOT, "agents", "prompts", "work-package.md")
STATUSES = ("ready", "in_progress", "done")


def load():
    with open(BACKLOG, encoding="utf-8") as f:
        return json.load(f)


def problems(backlog):
    out, ids = [], [p["id"] for p in backlog["packages"]]
    for dup in sorted({i for i in ids if ids.count(i) > 1}):
        out.append(f"duplicate id {dup}")
    by_id = {p["id"]: p for p in backlog["packages"]}
    for p in backlog["packages"]:
        if p["agent"] not in backlog["agents"]:
            out.append(f"{p['id']}: unknown agent '{p['agent']}'")
        if p["status"] not in STATUSES:
            out.append(f"{p['id']}: unknown status '{p['status']}'")
        for d in p["depends"]:
            if d not in by_id:
                out.append(f"{p['id']}: depends on unknown {d}")
    state = {}

    def visit(pid, trail):
        if state.get(pid) == "done" or pid not in by_id:
            return
        if state.get(pid) == "open":
            out.append("dependency cycle: " + " -> ".join(trail + [pid]))
            return
        state[pid] = "open"
        for d in by_id[pid]["depends"]:
            visit(d, trail + [pid])
        state[pid] = "done"

    for pid in by_id:
        visit(pid, [])
    return out


def startable(backlog):
    """Packages that are not started and whose dependencies are all done."""
    done = {p["id"] for p in backlog["packages"] if p["status"] == "done"}
    return [p for p in backlog["packages"] if p["status"] == "ready" and all(d in done for d in p["depends"])]


def render(backlog, package):
    with open(TEMPLATE, encoding="utf-8") as f:
        text = f.read()
    tests = [v for v in package["verify"] if v.endswith("Tests")]
    values = {
        "id": package["id"], "title": package["title"], "goal": package["goal"], "layer": package["layer"],
        "agent": backlog["agents"][package["agent"]],
        "scope": "\n".join(f"- `{s}`" for s in package["scope"]) or "- (no files: report only)",
        "depends": ", ".join(package["depends"]) or "none",
        "verify": ", ".join(package["verify"]) or "none",
        "test_classes": " ".join(tests) or "StoryTests",
    }
    for key, value in values.items():
        text = text.replace("{{" + key + "}}", value)
    return text


def main(argv=None):
    p = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    sub = p.add_subparsers(dest="cmd", required=True)
    sub.add_parser("check")
    sub.add_parser("next")
    sub.add_parser("prompt").add_argument("id")
    sub.add_parser("issues").add_argument("--create", action="store_true")
    args = p.parse_args(argv)
    backlog = load()

    if args.cmd == "check":
        found = problems(backlog)
        for line in found:
            print("backlog:", line)
        print(f"backlog: {len(backlog['packages'])} packages, {len(found)} problems")
        return 1 if found else 0
    if args.cmd == "next":
        ready = startable(backlog)
        for agent in backlog["agents"]:
            mine = [f"{p['id']} {p['title']}" for p in ready if p["agent"] == agent]
            print(f"  {agent:<8} can start: " + ("; ".join(mine) if mine else "nothing (waiting on dependencies)"))
        return 0
    if args.cmd == "prompt":
        match = [x for x in backlog["packages"] if x["id"] == args.id]
        if not match:
            sys.exit(f"backlog: no package {args.id}")
        print(render(backlog, match[0]))
        return 0
    if args.cmd == "issues":
        todo = [x for x in backlog["packages"] if x["status"] != "done"]
        if not args.create:
            for x in todo:
                print(f"{x['id']}: {x['title']}  [{x['agent']}, {x['layer']}]")
            print(f"{len(todo)} issues would be created in {backlog['repo']}. Add --create to file them.")
            return 0
        existing = subprocess.run(["gh", "issue", "list", "--repo", backlog["repo"], "--state", "all", "--limit", "500",
                                   "--json", "title", "-q", ".[].title"], capture_output=True, text=True)
        if existing.returncode != 0:
            sys.exit("backlog: cannot list issues: " + existing.stderr.strip())
        titles = set(existing.stdout.splitlines())
        for x in todo:
            title = f"{x['id']}: {x['title']}"
            if title in titles:
                print("exists  ", title)
                continue
            made = subprocess.run(["gh", "issue", "create", "--repo", backlog["repo"], "--title", title, "--body", render(backlog, x)],
                                  capture_output=True, text=True)
            print(("created " if made.returncode == 0 else "FAILED  ") + title, made.stdout.strip() or made.stderr.strip())
        return 0


if __name__ == "__main__":
    sys.exit(main())
