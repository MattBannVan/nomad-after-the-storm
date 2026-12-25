#!/usr/bin/env python3
"""Self-constructing registry of the things the nomad game is made of.

The registry answers one question per survival function ("bind", "purify_water", "float", ...):
what did historical nomads use, what modern object does the same job, which game item is it,
where is it found and what is dangerous about it. Assemblies (a raft, a hide tent) are stated
as the functions they need, so any element that provides the function can stand in.

    build    taxonomy.json + seed.json + findings/*.json  ->  registry.db, registry.json
    gaps     list unfilled sections and write research prompts for a web-search agent
    enrich   check and summarise sources on Wikipedia (needs network; cached)
    ingest   validate and add a findings file written by a research agent
    emit     write the recipe pack and the asset manifest the game and asset pipeline read
    report   coverage per need (Markdown)
    all      build, emit, report

Standard library only. Everything is rebuilt from the JSON inputs, so the database is disposable.
"""
import argparse
import glob
import json
import os
import re
import sqlite3
import sys
import urllib.parse
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
CONTENT = os.path.join(ROOT, "Assets", "_Afterfall", "Resources", "Content")
DB = os.path.join(HERE, "registry.db")
EXPORT = os.path.join(HERE, "registry.json")
FINDINGS = os.path.join(HERE, "findings")
OUT = os.path.join(HERE, "out")
RECIPE_PACK = "nomad_registry"
ASSET_MANIFEST = os.path.join(ROOT, "tools", "assets", "registry_assets.json")
LIST_SECTIONS = ("ancient", "modern", "game_items", "obtain", "hazards", "sources")
ID_RE = re.compile(r"^[a-z][a-z0-9_]*$")


def load_json(path):
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def write_json(path, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, indent=1, ensure_ascii=False)
        f.write("\n")


OWN_ITEM_PACK = "nomad"


def load_catalog(content=CONTENT):
    """Game item ids and the recipes that already produce each item. Items of our own pack are marked "own"."""
    items, produced = {}, {}
    for path in [os.path.join(content, "items.json")] + sorted(glob.glob(os.path.join(content, "Items", "*.json"))):
        own = os.path.basename(path) == OWN_ITEM_PACK + ".json"
        for it in load_json(path):
            items[it["id"]] = dict(it, own=True) if own else it
    for path in [os.path.join(content, "recipes.json")] + sorted(glob.glob(os.path.join(content, "Recipes", "*.json"))):
        if os.path.basename(path) == RECIPE_PACK + ".json":
            continue
        for r in load_json(path):
            for out in r.get("outputs", []):
                produced.setdefault(out.split(":")[0], []).append(r["id"])
    return items, produced


def validate_findings(doc, taxonomy):
    """Errors in a seed or findings document; an empty list means it can be merged."""
    errors = []
    if not isinstance(doc, dict):
        return ["document must be an object with 'elements' and/or 'assemblies'"]
    for el in doc.get("elements", []):
        eid = el.get("id", "")
        if not ID_RE.match(eid):
            errors.append(f"element id '{eid}' must be snake_case")
        for fn in el.get("functions", []):
            if fn not in taxonomy["functions"]:
                errors.append(f"{eid}: unknown function '{fn}'")
        for sec in LIST_SECTIONS:
            val = el.get(sec, [])
            if not isinstance(val, list) or any(not isinstance(v, str) or not v.strip() for v in val):
                errors.append(f"{eid}: '{sec}' must be a list of non-empty strings")
        for url in el.get("sources", []) if isinstance(el.get("sources", []), list) else []:
            if isinstance(url, str) and not url.startswith("https://"):
                errors.append(f"{eid}: source '{url}' must be an https URL")
        unknown = set(el) - {"id", "functions", *LIST_SECTIONS}
        if unknown:
            errors.append(f"{eid}: unknown fields {sorted(unknown)}")
    for a in doc.get("assemblies", []):
        aid = a.get("id", "")
        if not ID_RE.match(aid):
            errors.append(f"assembly id '{aid}' must be snake_case")
        if a.get("function") and a["function"] not in taxonomy["functions"]:
            errors.append(f"{aid}: unknown function '{a['function']}'")
        if not ID_RE.match(a.get("output", "")):
            errors.append(f"{aid}: output must be a snake_case item id")
        req = a.get("requires", {})
        if not isinstance(req, dict) or not req:
            errors.append(f"{aid}: 'requires' must map elements to quantities")
        else:
            for key, qty in req.items():
                if not isinstance(qty, int) or qty < 1:
                    errors.append(f"{aid}: quantity of '{key}' must be a whole number of at least 1")
    return errors


def merge(taxonomy, docs):
    """Union the documents: later lists extend earlier ones, later assemblies replace earlier ones."""
    elements, assemblies = {}, {}
    for origin, doc in docs:
        for el in doc.get("elements", []):
            cur = elements.setdefault(el["id"], {"id": el["id"], "functions": [], "origin": {}, **{s: [] for s in LIST_SECTIONS}})
            for key in ("functions", *LIST_SECTIONS):
                for v in el.get(key, []):
                    if v not in cur[key]:
                        cur[key].append(v)
                        cur["origin"].setdefault(key, {})[v] = origin
        for a in doc.get("assemblies", []):
            assemblies[a["id"]] = dict(a, origin=origin)
    return elements, assemblies


def resolve(elements, assemblies, items, produced):
    """Link elements to game items and decide what each assembly becomes."""
    problems = []
    for el in elements.values():
        el["linked"] = [i for i in el["game_items"] if i in items]
        for missing in [i for i in el["game_items"] if i not in items]:
            problems.append(f"{el['id']}: game item '{missing}' is not in the catalogue")
    for a in assemblies.values():
        inputs, unresolved = [], []
        for key, qty in a["requires"].items():
            eid, _, preferred = key.partition(":")
            el = elements.get(eid)
            if el is None:
                problems.append(f"{a['id']}: requires unknown element '{eid}'")
                unresolved.append(eid)
                continue
            if preferred and preferred not in el["linked"]:
                problems.append(f"{a['id']}: '{preferred}' is not a linked game item of '{eid}'")
            choice = preferred if preferred in el["linked"] else (el["linked"][0] if el["linked"] else "")
            if choice:
                inputs.append(f"{choice}:{qty}")
            else:
                unresolved.append(eid)
        a["inputs"] = inputs
        a["unresolved"] = unresolved
        # An item we added has no upstream art: it still needs a model after its recipe exists.
        a["needs_model"] = a["output"] not in items or bool(items[a["output"]].get("own"))
        if a["output"] not in items:
            a["status"] = "needs_item"
        elif unresolved:
            a["status"] = "needs_input"
        elif produced.get(a["output"]):
            a["status"] = "exists"
        else:
            a["status"] = "recipe"
    return problems


def gaps_of(taxonomy, elements):
    """(element id, section) pairs that are still empty, plus functions no element provides."""
    missing = [(el["id"], sec) for el in elements.values() for sec in taxonomy["required_sections"]
               if not (el["linked"] if sec == "game_items" else el[sec])]
    provided = {fn for el in elements.values() for fn in el["functions"]}
    return missing, sorted(set(taxonomy["functions"]) - provided)


def build(args=None):
    taxonomy = load_json(os.path.join(HERE, "taxonomy.json"))
    docs = [("seed", load_json(os.path.join(HERE, "seed.json")))]
    for path in sorted(glob.glob(os.path.join(FINDINGS, "*.json"))):
        docs.append((os.path.relpath(path, HERE), load_json(path)))
    errors = [f"{origin}: {e}" for origin, doc in docs for e in validate_findings(doc, taxonomy)]
    if errors:
        sys.exit("registry: invalid input\n  " + "\n  ".join(errors))
    for need, spec in taxonomy["needs"].items():
        for fn in spec["functions"]:
            if fn not in taxonomy["functions"]:
                sys.exit(f"registry: need '{need}' names unknown function '{fn}'")
    items, produced = load_catalog()
    elements, assemblies = merge(taxonomy, docs)
    problems = resolve(elements, assemblies, items, produced)
    verified = load_json(os.path.join(HERE, "verified_sources.json")) if os.path.exists(os.path.join(HERE, "verified_sources.json")) else {}

    if os.path.exists(DB):
        os.remove(DB)
    db = sqlite3.connect(DB)
    db.executescript("""
        create table need(id text primary key, title text);
        create table function(id text primary key, description text, action text);
        create table need_function(need text, function text);
        create table element(id text primary key);
        create table element_function(element text, function text);
        create table fact(element text, section text, value text, origin text, verified integer);
        create table assembly(id text primary key, name text, output text, status text, chapter integer, ancient text);
        create table assembly_requirement(assembly text, element text, preferred text, quantity integer);
    """)
    for nid, spec in taxonomy["needs"].items():
        db.execute("insert into need values(?,?)", (nid, spec["title"]))
        db.executemany("insert into need_function values(?,?)", [(nid, fn) for fn in spec["functions"]])
    for fid, spec in taxonomy["functions"].items():
        db.execute("insert into function values(?,?,?)", (fid, spec["desc"], spec.get("action", "")))
    for el in elements.values():
        db.execute("insert into element values(?)", (el["id"],))
        db.executemany("insert into element_function values(?,?)", [(el["id"], fn) for fn in el["functions"]])
        for sec in LIST_SECTIONS:
            for v in el[sec]:
                ok = int(v in verified) if sec == "sources" else int(v in items) if sec == "game_items" else 0
                db.execute("insert into fact values(?,?,?,?,?)", (el["id"], sec, v, el["origin"].get(sec, {}).get(v, ""), ok))
    for a in assemblies.values():
        db.execute("insert into assembly values(?,?,?,?,?,?)", (a["id"], a["name"], a["output"], a["status"], a.get("chapter", 0), a.get("ancient", "")))
        for key, qty in a["requires"].items():
            eid, _, preferred = key.partition(":")
            db.execute("insert into assembly_requirement values(?,?,?,?)", (a["id"], eid, preferred, qty))
    db.commit()
    db.close()

    missing, unprovided = gaps_of(taxonomy, elements)
    export = {
        "needs": taxonomy["needs"], "functions": taxonomy["functions"],
        "elements": [{k: v for k, v in el.items() if k != "origin"} for el in elements.values()],
        "assemblies": list(assemblies.values()),
        "verified_sources": sorted(u for u in verified if verified[u].get("ok")),
        "gaps": {"sections": [f"{e}.{s}" for e, s in missing], "functions_without_element": unprovided},
        "problems": problems,
    }
    write_json(EXPORT, export)
    print(f"registry: {len(elements)} elements, {len(assemblies)} assemblies, {len(missing)} empty sections, "
          f"{len(unprovided)} functions without an element, {len(problems)} problems")
    for p in problems:
        print("  problem:", p)
    return export


def gaps(args):
    reg = build()
    taxonomy = load_json(os.path.join(HERE, "taxonomy.json"))
    by_el = {}
    for ref in reg["gaps"]["sections"]:
        eid, sec = ref.split(".")
        by_el.setdefault(eid, []).append(sec)
    queue = []
    schema = ('{"elements":[{"id":"<id>","functions":[...],"ancient":[...],"modern":[...],"game_items":[...],'
              '"obtain":[...],"hazards":[...],"sources":["https://..."]}]}')
    for eid, secs in by_el.items():
        el = next(e for e in reg["elements"] if e["id"] == eid)
        queue.append({"element": eid, "sections": secs, "prompt": (
            f"Research task for the Nomad registry. Element '{eid}' (functions: {', '.join(el['functions'])}; "
            f"known ancient forms: {', '.join(el['ancient']) or 'none'}; known modern forms: {', '.join(el['modern']) or 'none'}). "
            f"Search the web and fill these empty sections: {', '.join(secs)}. "
            "'ancient' = what historical nomadic or hunter-gatherer peoples used; 'modern' = scavengeable present-day objects that do the same job; "
            "'obtain' = where a survivor would find it (building or land type); 'sources' = https URLs you actually opened that support the entries; "
            "'game_items' = ids from Assets/_Afterfall/Resources/Content/Items/*.json only (leave empty if none fits). "
            f"Reply with JSON only, in this shape, and save it as tools/registry/findings/{eid}.json: {schema}")})
    for fn in reg["gaps"]["functions_without_element"]:
        queue.append({"function": fn, "sections": ["element"], "prompt": (
            f"Research task for the Nomad registry. No element provides the function '{fn}' ({taxonomy['functions'][fn]['desc']}). "
            f"Search the web for how historical nomadic peoples did this and the modern scavengeable equivalent, then write one new element. "
            f"Reply with JSON only, saved as tools/registry/findings/{fn}.json: {schema}")})
    write_json(os.path.join(OUT, "research_queue.json"), queue)
    print(f"registry: {len(queue)} research prompts -> {os.path.relpath(os.path.join(OUT, 'research_queue.json'), ROOT)}")
    return queue


def wikipedia_summary(url, timeout=15):
    title = url.rsplit("/wiki/", 1)[1]
    api = "https://en.wikipedia.org/api/rest_v1/page/summary/" + urllib.parse.quote(urllib.parse.unquote(title), safe="")
    req = urllib.request.Request(api, headers={"User-Agent": "nomad-registry/0.1 (github.com/MattBannVan/nomad-after-the-storm)"})
    with urllib.request.urlopen(req, timeout=timeout) as resp:
        data = json.load(resp)
    return {"ok": data.get("type") == "standard", "title": data.get("title", ""), "summary": data.get("extract", "")[:400]}


def enrich(args, fetch=wikipedia_summary):
    reg = build()
    path = os.path.join(HERE, "verified_sources.json")
    cache = load_json(path) if os.path.exists(path) else {}
    urls = sorted({u for el in reg["elements"] for u in el["sources"] if "wikipedia.org/wiki/" in u and u not in cache})
    checked = failed = 0
    for url in urls:
        try:
            cache[url] = fetch(url)
            checked += 1
        except Exception as ex:  # offline, blocked or a missing page: leave it unverified
            failed += 1
            if failed == 1:
                print(f"registry: cannot reach Wikipedia ({ex}); sources stay unverified", file=sys.stderr)
            if failed >= 3 and checked == 0:
                break
    write_json(path, cache)
    bad = [u for u, v in cache.items() if not v.get("ok")]
    print(f"registry: {checked} sources checked, {failed} unreachable, {len(bad)} do not resolve to an article")
    for u in bad:
        print("  not an article:", u)
    build()
    return 0 if not failed else 2


def ingest(args):
    taxonomy = load_json(os.path.join(HERE, "taxonomy.json"))
    doc = load_json(args.file)
    errors = validate_findings(doc, taxonomy)
    if errors:
        sys.exit("registry: findings rejected\n  " + "\n  ".join(errors))
    dest = os.path.join(FINDINGS, os.path.basename(args.file))
    write_json(dest, doc)
    print(f"registry: accepted -> {os.path.relpath(dest, ROOT)}")
    build()


def emit(args=None):
    reg = build()
    recipes, assets = [], []
    for a in reg["assemblies"]:
        if a["status"] == "recipe":
            r = {"id": f"nomad_{a['id']}", "name": a["name"], "inputs": a["inputs"], "outputs": [f"{a['output']}:1"]}
            if a.get("station"):
                r["station"] = a["station"]
            if a.get("tools"):
                r["tools"] = a["tools"]
            r["duration"] = float(a.get("duration", 20))
            r["category"] = a.get("category", "Nomad")
            # The book on the assembly's function teaches it; the journal records whose method it was.
            book = reg["functions"].get(a.get("function", ""), {}).get("book", "")
            if book:
                r["taughtBy"] = book
                if a.get("people"):
                    r["origin"] = a["people"]
            recipes.append(r)
        if a["needs_model"]:
            assets.append({"id": a["output"], "kind": "model", "name": a["name"], "prompt": a.get("asset_prompt", a["name"]),
                           "reason": a["status"] if a["status"].startswith("needs_") else "needs_model",
                           "assembly": a["id"], "blocked_by": a["unresolved"]})
    pack_path = os.path.join(CONTENT, "Recipes", RECIPE_PACK + ".json")
    write_json(pack_path, recipes)
    index_path = os.path.join(CONTENT, "recipe_packs.json")
    index = load_json(index_path)
    if RECIPE_PACK not in index:
        index.append(RECIPE_PACK)
        write_json(index_path, index)
    write_json(ASSET_MANIFEST, assets)
    print(f"registry: {len(recipes)} recipes -> {os.path.relpath(pack_path, ROOT)}; "
          f"{len(assets)} objects still need a model -> {os.path.relpath(ASSET_MANIFEST, ROOT)}")
    return recipes, assets


def report(args=None):
    reg = build()
    by_fn = {}
    for el in reg["elements"]:
        for fn in el["functions"]:
            by_fn.setdefault(fn, []).append(el)
    empty = set(reg["gaps"]["sections"])
    required = load_json(os.path.join(HERE, "taxonomy.json"))["required_sections"]
    lines = ["# Registry coverage", "",
             "Generated by `tools/registry/registry.py report`. A function is covered when an element provides it "
             "and every required section of that element is filled.", "",
             "| Need | Functions | Covered | Elements | Linked game items |", "|---|---|---|---|---|"]
    total = covered_total = 0
    for nid, spec in reg["needs"].items():
        covered, els, linked = 0, set(), set()
        for fn in spec["functions"]:
            fn_els = by_fn.get(fn, [])
            els.update(e["id"] for e in fn_els)
            linked.update(i for e in fn_els for i in e["linked"])
            if any(all(f"{e['id']}.{s}" not in empty for s in required) for e in fn_els):
                covered += 1
        total += len(spec["functions"])
        covered_total += covered
        lines.append(f"| {spec['title']} | {len(spec['functions'])} | {covered} | {len(els)} | {len(linked)} |")
    lines += ["", f"**{covered_total} of {total} functions covered.** "
              f"{len(reg['verified_sources'])} of {len({u for e in reg['elements'] for u in e['sources']})} sources verified online.", "",
              "## Assemblies", "", "| Assembly | Output | Status | Inputs | Waiting for |", "|---|---|---|---|---|"]
    for a in reg["assemblies"]:
        lines.append(f"| {a['name']} | `{a['output']}` | {a['status']} | {', '.join(a['inputs'])} | {', '.join(a['unresolved'])} |")
    lines += ["", "Status: `recipe` = emitted into the game; `exists` = the game already has a recipe; "
              "`needs_item` = the output is not a game item yet; "
              "`needs_input` = an element it needs has no game item yet. "
              "Every object of ours without upstream art is in the asset manifest, craftable or not.", ""]
    if reg["gaps"]["sections"]:
        lines += ["## Empty sections", "", ", ".join(f"`{g}`" for g in reg["gaps"]["sections"]), ""]
    text = "\n".join(lines)
    with open(os.path.join(HERE, "COVERAGE.md"), "w", encoding="utf-8") as f:
        f.write(text)
    print(text)
    return covered_total, total


def main(argv=None):
    p = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    sub = p.add_subparsers(dest="cmd", required=True)
    for name in ("build", "gaps", "enrich", "emit", "report", "all"):
        sub.add_parser(name)
    sub.add_parser("ingest").add_argument("file")
    args = p.parse_args(argv)
    if args.cmd == "all":
        emit()
        report()
        return 0
    result = {"build": build, "gaps": gaps, "enrich": enrich, "ingest": ingest, "emit": emit, "report": report}[args.cmd](args)
    return result if isinstance(result, int) else 0


if __name__ == "__main__":
    sys.exit(main())
