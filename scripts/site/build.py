#!/usr/bin/env python3
"""Refreshes the generated parts of site/*.html from the backlog and the registry.

Run after changing agents/backlog.json or rebuilding the registry: python3 scripts/site/build.py
"""
import html
import json
import os
import re

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))


def load(rel):
    with open(os.path.join(ROOT, rel), encoding="utf-8") as f:
        return json.load(f)


def inject(rel, marker, content):
    path = os.path.join(ROOT, rel)
    with open(path, encoding="utf-8") as f:
        text = f.read()
    pattern = re.compile(rf"<!--{marker}-->.*?<!--/{marker}-->", re.S)
    if not pattern.search(text):
        raise SystemExit(f"{rel}: marker {marker} not found")
    with open(path, "w", encoding="utf-8") as f:
        f.write(pattern.sub(lambda _: f"<!--{marker}-->\n{content}\n  <!--/{marker}-->", text))


def packages():
    backlog = load("agents/backlog.json")
    tags = {"done": "yes", "in_progress": "part", "ready": "no"}
    rows = ["<tr><th>Id</th><th>Package</th><th>Agent</th><th>Layer</th><th>After</th><th>State</th></tr>"]
    for p in backlog["packages"]:
        rows.append(
            f"<tr><td>{p['id']}</td><td><strong>{html.escape(p['title'])}</strong><br>{html.escape(p['goal'])}</td>"
            f"<td>{p['agent']}</td><td>{p['layer']}</td><td>{', '.join(p['depends'])}</td>"
            f"<td><span class=\"tag {tags[p['status']]}\">{p['status'].replace('_', ' ')}</span></td></tr>")
    return '  <div class="wrap"><table>\n  ' + "\n  ".join(rows) + "\n  </table></div>"


def registry():
    reg = load("tools/registry/registry.json")
    linked = {i for e in reg["elements"] for i in e["linked"]}
    sources = {u for e in reg["elements"] for u in e["sources"]}
    cards = [
        (len(reg["functions"]), f"functions across {len(reg['needs'])} needs"),
        (len(reg["elements"]), f"elements, linked to {len(linked)} existing game items"),
        (sum(1 for a in reg["assemblies"] if a["status"] in ("recipe", "exists")), f"of {len(reg['assemblies'])} assemblies already craftable in the game"),
        (len(reg["gaps"]["sections"]), f"empty sections queued for research; {len(reg['verified_sources'])} of {len(sources)} sources verified online"),
    ]
    out = ['  <div class="grid">'] + [f'    <div class="card"><div class="big">{n}</div><p>{html.escape(t)}</p></div>' for n, t in cards] + ["  </div>"]
    rows = ["<tr><th>Function</th><th>Historical</th><th>Modern equivalent</th><th>In the game</th></tr>"]
    for e in reg["elements"][:12]:
        rows.append(f"<tr><td>{', '.join(e['functions']).replace('_', ' ')}</td><td>{html.escape(', '.join(e['ancient'][:3]))}</td>"
                    f"<td>{html.escape(', '.join(e['modern'][:3]))}</td><td>{', '.join(f'<code>{i}</code>' for i in e['linked'][:3]) or 'to be created'}</td></tr>")
    out += ['  <div class="wrap"><table>', "  " + "\n  ".join(rows), "  </table></div>",
            f'  <p class="note">The first twelve of {len(reg["elements"])} elements, from the registry as committed. The historical entries are seed knowledge '
            "until the research workflow has verified their sources.</p>"]
    return "\n".join(out)


if __name__ == "__main__":
    inject("site/plan.html", "PACKAGES", packages())
    inject("site/index.html", "REGISTRY", registry())
    print("site: plan.html and index.html refreshed")
