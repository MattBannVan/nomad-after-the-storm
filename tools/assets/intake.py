#!/usr/bin/env python3
"""Takes in 3D models you already have (a downloads folder) as game assets.

    scan   <folder>                       what is there, what each could be, what is too heavy (changes nothing)
    import <folder> --source "<where from, licence>" [--only id ...] [--assign file=id ...] [--extras]
                                          copy the usable matches into the project and record them

Models are matched to the assets the game is waiting for (tools/assets/manifest.json and the registry's list) by the
words in their file names; --assign overrides a match. A model is usable when it is at most 60 MB and, for .glb files
(the only kind counted here), at most 150 000 triangles; heavier ones are listed as too heavy. Imported files go to
Assets/_Nomad/Generated/Models/<id>/ and into generated.json, so assets.py will not generate that asset again.
--extras also keeps usable models that match nothing, under Assets/_Nomad/Library/.
Archives (.zip) are looked into. Nothing is uploaded anywhere.
"""
import argparse
import datetime
import json
import os
import re
import struct
import sys
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
MODELS = os.path.join(ROOT, "Assets", "_Nomad", "Generated", "Models")
LIBRARY = os.path.join(ROOT, "Assets", "_Nomad", "Library")
LEDGER = os.path.join(HERE, "generated.json")
EXTENSIONS = (".glb", ".gltf", ".fbx", ".obj", ".blend", ".usdz", ".dae", ".stl")
# What Unity reads, best first; .glb and .gltf need the glTFast package (work package WP-16).
PREFERRED = (".fbx", ".glb", ".obj", ".gltf", ".dae", ".blend")
UNREADABLE = (".usdz", ".stl")
MAX_BYTES, MAX_TRIANGLES = 60 * 1024 * 1024, 150_000
GENERIC_NAMES = ([], ["model"], ["scene"], ["mesh"], ["source"])

# Words in a file name that suggest an asset. An asset id's own words always count.
WORDS = {
    "survivor": ["survivor", "character", "wanderer", "nomad", "scavenger", "hiker", "explorer"],
    "elder": ["elder", "grandma", "grandpa", "grandmother", "grandfather", "senior"],
    "child": ["child", "kid", "boy", "girl"],
    "raider": ["raider", "bandit", "marauder", "thug", "enemy"],
    "cow": ["cow", "cattle", "bull", "ox", "bison"],
    "calf": ["calf"],
    "wolf": ["wolf", "coyote"],
    "wasp_nest": ["wasp", "hornet", "nest", "hive", "beehive"],
    "fruit_tree": ["apple", "orchard"],
    "scout_drone": ["drone", "quadcopter", "uav"],
    "library": ["library"],
    "warehouse": ["warehouse", "depot", "hangar"],
    "nomad_raft": ["raft"],
    "nomad_sail_raft": ["sail", "sailboat"],
    "nomad_travois": ["travois", "sled", "sledge"],
    "nomad_climbing_line": ["grapple", "grappling", "climbing"],
    "nomad_venom_jar": ["jar"],
    "nomad_venom_spear": ["spear"],
    "nomad_smudge_pot": ["smudge", "kettle", "censer"],
    "nomad_rope_corral": ["corral", "fence"],
    "nomad_alarm_line": ["alarm", "bell", "tripwire"],
}


def load(path, default):
    if not os.path.exists(path):
        return default
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def wanted():
    """Asset id -> name, for every model the game is waiting for."""
    m = load(os.path.join(HERE, "manifest.json"), {})
    out = {x["id"]: x.get("name", x["id"]) for x in m.get("models", [])}
    for x in load(os.path.join(HERE, "registry_assets.json"), []):
        out.setdefault(x["id"], x.get("name", x["id"]))
    return out


def words_of(name):
    """Lower-case words of a file name: split on anything that is not a letter, and on camelCase."""
    stem = os.path.splitext(os.path.basename(name))[0]
    stem = re.sub(r"([a-z])([A-Z])", r"\1 \2", stem)
    return [w for w in re.split(r"[^a-z]+", stem.lower()) if w]


def own_words(asset_id):
    return [w for w in asset_id.split("_") if w != "nomad"]


def match(name, ids):
    """The asset a file name suggests, or "": the one with the most matching words, the more specific on a tie."""
    have = set(words_of(name))
    best, score = "", 0
    for aid in ids:
        own = own_words(aid)
        hits = len(have & set(WORDS.get(aid, []))) + 2 * len(have & set(own))
        if all(w in have for w in own):
            hits += 2
        if hits > score or (hits == score and hits > 0 and len(own) > len(own_words(best))):
            best, score = aid, hits
    return best


def glb_triangles(data):
    """Triangles in a binary glTF (its JSON chunk says how many indices or vertices each primitive draws), or None."""
    try:
        if data[:4] != b"glTF":
            return None
        length, kind = struct.unpack_from("<II", data, 12)
        if kind != 0x4E4F534A:
            return None
        doc = json.loads(data[20:20 + length].decode("utf-8"))
        accessors, total = doc.get("accessors", []), 0
        for mesh in doc.get("meshes", []):
            for prim in mesh.get("primitives", []):
                if prim.get("mode", 4) != 4:
                    continue
                source = prim["indices"] if "indices" in prim else prim.get("attributes", {}).get("POSITION")
                if source is not None:
                    total += accessors[source]["count"] // 3
        return total
    except (ValueError, KeyError, IndexError, TypeError, struct.error, UnicodeDecodeError):
        return None


def read_file(path):
    with open(path, "rb") as f:
        return f.read()


def read_zipped(path, inner):
    with zipfile.ZipFile(path) as z:
        return z.read(inner)


def find(folder):
    """Every model under the folder, also inside zip archives: name, extension, size, where, and how to read it."""
    found = []
    for base, _, files in os.walk(folder):
        for f in sorted(files):
            path = os.path.join(base, f)
            ext = os.path.splitext(f)[1].lower()
            if ext in EXTENSIONS:
                found.append({"name": f, "ext": ext, "bytes": os.path.getsize(path), "where": os.path.relpath(path, folder),
                              "read": (read_file, path)})
            elif ext == ".zip":
                try:
                    with zipfile.ZipFile(path) as z:
                        infos = [i for i in z.infolist() if not i.is_dir() and os.path.splitext(i.filename)[1].lower() in EXTENSIONS]
                except zipfile.BadZipFile:
                    continue
                for info in infos:
                    inner = os.path.splitext(info.filename)[1].lower()
                    # A model in an archive is usually named after the archive, not "model.glb".
                    label = f if words_of(info.filename) in GENERIC_NAMES else info.filename
                    found.append({"name": os.path.splitext(os.path.basename(label))[0] + inner, "ext": inner, "bytes": info.file_size,
                                  "where": os.path.relpath(path, folder) + "!" + info.filename, "read": (read_zipped, path, info.filename)})
    return found


def content(model):
    fn, *args = model["read"]
    return fn(*args)


def assess(folder, assign=None):
    """Each model with the asset it suits, its triangle count where known, and a verdict."""
    ids, assign, rows = wanted(), assign or {}, []
    for m in find(folder):
        m["asset"] = assign.get(m["name"]) or assign.get(m["where"]) or match(m["name"], ids)
        m["triangles"] = glb_triangles(content(m)) if m["ext"] == ".glb" and m["bytes"] <= 4 * MAX_BYTES else None
        heavy = m["bytes"] > MAX_BYTES or (m["triangles"] or 0) > MAX_TRIANGLES
        m["verdict"] = "unreadable" if m["ext"] in UNREADABLE else "too heavy" if heavy else "use" if m["asset"] else "extra"
        rows.append(m)
    # One file per asset: the format Unity reads best, then the lightest.
    chosen = {}
    for m in rows:
        if m["verdict"] != "use":
            continue
        key = (PREFERRED.index(m["ext"]) if m["ext"] in PREFERRED else len(PREFERRED), m["bytes"])
        if m["asset"] not in chosen or key < chosen[m["asset"]][0]:
            chosen[m["asset"]] = (key, m)
    for m in rows:
        if m["verdict"] == "use" and chosen[m["asset"]][1] is not m:
            m["verdict"] = "duplicate"
    return rows


def size(n):
    return f"{n / 1048576:.1f} MB" if n >= 1048576 else f"{max(1, n // 1024)} KB"


def assignments(args):
    return dict(a.split("=", 1) for a in args.assign or [])


def scan(args):
    rows = assess(args.folder, assignments(args))
    if not rows:
        print("No model files found (looked for " + ", ".join(EXTENSIONS) + ", also inside .zip).")
        return 0
    ledger, ids = load(LEDGER, {}), wanted()
    print(f"{'verdict':<10} {'asset':<20} {'size':>9} {'triangles':>10}  file")
    for m in sorted(rows, key=lambda r: (r["verdict"] != "use", r["verdict"], r["asset"], r["where"])):
        tris = f"{m['triangles']:,}" if m["triangles"] is not None else "-"
        print(f"{m['verdict']:<10} {m['asset'] or '-':<20} {size(m['bytes']):>9} {tris:>10}  {m['where']}")
    use = {m["asset"] for m in rows if m["verdict"] == "use"}
    print(f"\n{len(use)} of {len(ids)} wanted assets have a usable model here: " + (", ".join(sorted(use)) or "none"))
    print("Still without a model: " + (", ".join(sorted(set(ids) - use - set(ledger))) or "none"))
    others = [f"{n} {v}" for v, n in ((v, sum(1 for m in rows if m["verdict"] == v)) for v in ("extra", "too heavy", "duplicate", "unreadable")) if n]
    if others:
        print("Also: " + ", ".join(others) + "  (extra = fits no wanted asset)")
    print('\nTo bring the usable ones in:  python3 tools/assets/intake.py import "<folder>" --source "<where from, licence>"')
    print('To correct a match:           --assign "file name.glb=asset_id"      To keep extras too: --extras')
    return 0


def take_in(args):
    rows = assess(args.folder, assignments(args))
    ledger, done = load(LEDGER, {}), 0
    stamp = datetime.datetime.now(datetime.timezone.utc).isoformat(timespec="seconds")
    for m in rows:
        extra = m["verdict"] == "extra" and args.extras
        if m["verdict"] != "use" and not extra:
            continue
        if not extra and args.only and m["asset"] not in args.only:
            continue
        if extra:
            slug = "_".join(words_of(m["name"])) or "model"
            out, key = os.path.join(LIBRARY, slug, "model" + m["ext"]), "library:" + slug
        else:
            out, key = os.path.join(MODELS, m["asset"], "model" + m["ext"]), m["asset"]
        if key in ledger and not args.replace:
            print(f"kept      {key}: already has a model ({ledger[key].get('tool')}); --replace to swap it")
            continue
        os.makedirs(os.path.dirname(out), exist_ok=True)
        with open(out, "wb") as f:
            f.write(content(m))
        ledger[key] = {"tool": "downloaded", "file": m["where"], "source": args.source, "bytes": m["bytes"], "triangles": m["triangles"],
                       "path": os.path.relpath(out, ROOT).replace(os.sep, "/"), "created": stamp}
        done += 1
        print(f"imported  {key} <- {m['where']} ({size(m['bytes'])})")
    os.makedirs(os.path.dirname(LEDGER), exist_ok=True)
    with open(LEDGER, "w", encoding="utf-8") as f:
        json.dump(ledger, f, indent=1, sort_keys=True)
        f.write("\n")
    print(f'{done} models imported, each recorded in tools/assets/generated.json with its source: "{args.source}".')
    if done:
        print("Next: python3 tools/generate_meta.py, add a row to docs/ASSET_LICENSES.md, then commit (models are stored with Git LFS).")
    return 0


def main(argv=None):
    p = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    sub = p.add_subparsers(dest="cmd", required=True)
    for name in ("scan", "import"):
        s = sub.add_parser(name)
        s.add_argument("folder")
        s.add_argument("--assign", nargs="*", help='"file name=asset_id" to override a match')
        if name == "import":
            s.add_argument("--source", required=True, help="where the models came from and their licence; recorded with each")
            s.add_argument("--only", nargs="*", help="asset ids to limit the import to")
            s.add_argument("--extras", action="store_true", help="also keep usable models that match no wanted asset")
            s.add_argument("--replace", action="store_true", help="replace an asset that already has a model")
    args = p.parse_args(argv)
    if not os.path.isdir(args.folder):
        sys.exit(f"intake: no such folder: {args.folder}")
    return scan(args) if args.cmd == "scan" else take_in(args)


if __name__ == "__main__":
    sys.exit(main())
