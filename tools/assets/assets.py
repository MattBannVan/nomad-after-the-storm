#!/usr/bin/env python3
"""Generates the game's models (Meshy) and audio (ElevenLabs) from tools/assets/manifest.json
plus the objects the registry says are still missing (registry_assets.json).

    plan            what would be generated, and the Meshy credit estimate (free, nothing is created)
    models --spend  create missing models with the official `meshy` CLI, within --max-credits
    audio  --spend  create missing sound effects, music and narration with the ElevenLabs API

Without --spend nothing is sent that costs credits. Sign in first: `meshy auth login` (or MESHY_API_KEY)
and ELEVENLABS_API_KEY. Results go to Assets/_Nomad/Generated and are recorded in generated.json, so
a second run only creates what is missing.
"""
import argparse
import datetime
import json
import os
import shutil
import subprocess
import sys
import urllib.error
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
GENERATED = os.path.join(ROOT, "Assets", "_Nomad", "Generated")
LEDGER = os.path.join(HERE, "generated.json")
ELEVEN = "https://api.elevenlabs.io/"


def load(path, default):
    if not os.path.exists(path):
        return default
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def manifest():
    m = load(os.path.join(HERE, "manifest.json"), {})
    known = {x["id"] for x in m.get("models", [])}
    for extra in load(os.path.join(HERE, "registry_assets.json"), []):
        if extra["id"] not in known:
            m.setdefault("models", []).append({"id": extra["id"], "name": extra["name"], "prompt": extra["prompt"], "from": "registry"})
    return m


def record(ledger, asset_id, **info):
    ledger[asset_id] = dict(info, created=datetime.datetime.now(datetime.timezone.utc).isoformat(timespec="seconds"))
    with open(LEDGER, "w", encoding="utf-8") as f:
        json.dump(ledger, f, indent=1)
        f.write("\n")


def meshy_command():
    if shutil.which("meshy"):
        return ["meshy"]
    if shutil.which("npm"):
        return ["npm", "exec", "--yes", "--package=meshy-cli@1", "--", "meshy"]
    return None


def meshy(args):
    """Runs the meshy CLI and returns its JSON envelope (ok, result, error)."""
    proc = subprocess.run(meshy_command() + args + ["--format", "json"], capture_output=True, text=True)
    try:
        return json.loads(proc.stdout)
    except json.JSONDecodeError:
        return {"ok": False, "error": {"message": (proc.stderr or proc.stdout).strip()[-400:]}}


def model_prompt(m, model):
    return f"{model['prompt']}, {m.get('style', '')}".strip(", ")


def plan(args):
    m, ledger = manifest(), load(LEDGER, {})
    todo = {k: [x for x in m.get(k, []) if x["id"] not in ledger] for k in ("models", "sfx", "music", "voice")}
    print("To generate: " + ", ".join(f"{len(v)} {k}" for k, v in todo.items()))
    if not todo["models"]:
        return 0
    if meshy_command() is None:
        print("meshy CLI not available (install Node.js, then `npm i -g meshy-cli`); no credit estimate.")
        return 0
    probe = meshy(["make", model_prompt(m, todo["models"][0]), "--dry-run"])
    if not probe.get("ok"):
        print("meshy dry run failed:", (probe.get("error") or {}).get("message"))
        return 1
    each = probe["result"]["estimated_credits"]
    rigs = sum(1 for x in todo["models"] if x.get("rig"))
    print(f"Meshy estimate: {len(todo['models'])} models x {each} credits = {len(todo['models']) * each} credits "
          f"(the CLI's own estimate for one model; {rigs} characters also need rigging and animation, priced separately).")
    for x in todo["models"]:
        print(f"  {x['id']:<22} {x['name']}")
    return 0


def models(args):
    m, ledger = manifest(), load(LEDGER, {})
    todo = [x for x in m.get("models", []) if x["id"] not in ledger and (not args.only or x["id"] in args.only)]
    if not args.spend:
        print(f"{len(todo)} models to create. Add --spend --max-credits N to create them.")
        return plan(args)
    if meshy_command() is None:
        sys.exit("assets: the meshy CLI is required (npm i -g meshy-cli)")
    remaining = args.max_credits
    for x in todo:
        prompt = model_prompt(m, x)
        est = meshy(["make", prompt, "--dry-run"])
        cost = (est.get("result") or {}).get("estimated_credits")
        if cost is None or cost > remaining:
            print(f"assets: stopping before '{x['id']}': estimate {cost}, budget left {remaining}")
            return 3
        out = os.path.join(GENERATED, "Models", x["id"])
        res = meshy(["make", prompt, "-o", out, "--max-credits", str(cost)])
        if not res.get("ok"):
            # The CLI says how to recover (it never creates the same task twice); stop rather than guess.
            print(f"assets: '{x['id']}' failed: {json.dumps(res.get('error'))[:600]}")
            return 1
        remaining -= cost
        task = ((res.get("result") or {}).get("submission") or {}).get("task_id", "")
        record(ledger, x["id"], tool="meshy", prompt=prompt, task_id=task, credits=cost, path=os.path.relpath(out, ROOT), rig=bool(x.get("rig")))
        print(f"assets: {x['id']} -> {os.path.relpath(out, ROOT)} ({cost} credits, {remaining} left)")
    return 0


def eleven(path, body, key):
    req = urllib.request.Request(ELEVEN + path, data=json.dumps(body).encode(), method="POST",
                                 headers={"xi-api-key": key, "content-type": "application/json"})
    with urllib.request.urlopen(req, timeout=300) as resp:
        return resp.read()


def audio(args):
    m, ledger = manifest(), load(LEDGER, {})
    jobs = []
    for x in m.get("sfx", []):
        body = {"text": x["prompt"], "duration_seconds": x.get("seconds"), "loop": bool(x.get("loop"))}
        jobs.append((x, "Sfx", "v1/sound-generation", body))
    for x in m.get("music", []):
        jobs.append((x, "Music", "v1/music", {"prompt": x["prompt"], "music_length_ms": int(x["seconds"] * 1000), "force_instrumental": True}))
    for x in m.get("voice", []):
        if x.get("voice_id"):
            jobs.append((x, "Voice", "v1/text-to-speech/" + x["voice_id"], {"text": x["text"]}))
        else:
            print(f"assets: '{x['id']}' skipped: set its voice_id in manifest.json (a voice from your ElevenLabs library)")
    jobs = [j for j in jobs if j[0]["id"] not in ledger and (not args.only or j[0]["id"] in args.only)]
    if not args.spend:
        print(f"{len(jobs)} audio files to create. Add --spend to create them (uses ElevenLabs credits).")
        for x, kind, _, _ in jobs:
            print(f"  {kind:<6} {x['id']}")
        return 0
    key = os.environ.get("ELEVENLABS_API_KEY")
    if not key:
        sys.exit("assets: set ELEVENLABS_API_KEY")
    for x, kind, path, body in jobs:
        out = os.path.join(GENERATED, "Audio", kind, x["id"] + ".mp3")
        try:
            data = eleven(path, body, key)
        except urllib.error.HTTPError as ex:
            print(f"assets: '{x['id']}' failed: HTTP {ex.code} {ex.read()[:300].decode(errors='replace')}")
            return 1
        os.makedirs(os.path.dirname(out), exist_ok=True)
        with open(out, "wb") as f:
            f.write(data)
        record(ledger, x["id"], tool="elevenlabs", endpoint=path, prompt=body.get("text") or body.get("prompt"), path=os.path.relpath(out, ROOT))
        print(f"assets: {x['id']} -> {os.path.relpath(out, ROOT)}")
    return 0


def main(argv=None):
    p = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    sub = p.add_subparsers(dest="cmd", required=True)
    sub.add_parser("plan")
    for name in ("models", "audio"):
        s = sub.add_parser(name)
        s.add_argument("--spend", action="store_true", help="create assets (uses paid credits)")
        s.add_argument("--only", nargs="*", help="asset ids to limit the run to")
        if name == "models":
            s.add_argument("--max-credits", type=int, default=0, help="total Meshy credits this run may use")
    args = p.parse_args(argv)
    return {"plan": plan, "models": models, "audio": audio}[args.cmd](args)


if __name__ == "__main__":
    sys.exit(main())
