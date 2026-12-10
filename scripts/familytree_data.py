"""Back up and copy family trees through the public API (standard library only).

Examples
  # Save every family on the site to backups/familytree-<date>.json
  python familytree_data.py backup --source https://alshani.runasp.net

  # Copy one family from the local API to the online site
  python familytree_data.py copy --source http://localhost:5175 --family-id <id> --target https://alshani.runasp.net

  # Restore one family from a backup file into a site
  python familytree_data.py copy --from-file backups/familytree-20261210-1400.json --family-id <id> --target https://...
"""
import argparse
import datetime
import json
import os
import sys
import urllib.error
import urllib.request
from collections import defaultdict


def call(base, method, path, body=None):
    data = json.dumps(body, ensure_ascii=False).encode("utf-8") if body is not None else None
    req = urllib.request.Request(base.rstrip("/") + "/api" + path, data=data, method=method,
                                 headers={"Content-Type": "application/json; charset=utf-8"})
    try:
        with urllib.request.urlopen(req, timeout=60) as r:
            raw = r.read().decode("utf-8")
            return json.loads(raw) if raw else None
    except urllib.error.HTTPError as e:
        detail = e.read().decode("utf-8", "replace")
        try:
            detail = json.loads(detail).get("detail") or detail
        except ValueError:
            pass
        sys.exit(f"{method} {path} failed ({e.code}): {detail}")


def backup(args):
    families = call(args.source, "GET", "/families")
    trees = [call(args.source, "GET", f"/families/{f['id']}/tree") for f in families]
    os.makedirs(args.out, exist_ok=True)
    stamp = datetime.datetime.now().strftime("%Y%m%d-%H%M")
    path = os.path.join(args.out, f"familytree-{stamp}.json")
    with open(path, "w", encoding="utf-8") as f:
        json.dump({"source": args.source, "takenAt": stamp, "trees": trees}, f, ensure_ascii=False, indent=2)
    people = sum(len(t["persons"]) for t in trees)
    print(f"Saved {len(trees)} families, {people} people -> {path}")


def load_tree(args):
    if args.from_file:
        with open(args.from_file, encoding="utf-8") as f:
            trees = json.load(f)["trees"]
        match = [t for t in trees if t["family"]["id"] == args.family_id]
        if not match:
            sys.exit(f"Family {args.family_id} is not in {args.from_file}")
        return match[0]
    return call(args.source, "GET", f"/families/{args.family_id}/tree")


def copy(args):
    tree = load_tree(args)
    family, persons = tree["family"], tree["persons"]
    sons = defaultdict(list)
    for p in persons:
        sons[p["fatherId"]].append(p)
    root = sons[None][0]

    created = call(args.target, "POST", "/families",
                   {"name": family["name"], "location": family["location"], "lineage": [root["name"]]})
    new_id = {root["id"]: created["personId"]}
    if root["birthDate"] or root["deathDate"]:
        update(args.target, created["personId"], root)

    queue = [root]
    while queue:
        father = queue.pop(0)
        for son in sorted(sons[father["id"]], key=lambda p: p["birthOrder"]):
            added = call(args.target, "POST", "/persons", {
                "fatherId": new_id[father["id"]], "name": son["name"], "birthOrder": son["birthOrder"],
                "birthDate": son["birthDate"], "deathDate": son["deathDate"]})
            new_id[son["id"]] = added["id"]
            queue.append(son)
        print(f"\r{len(new_id)}/{len(persons)} people copied", end="", flush=True)

    print(f"\nDone: {family['name']} - {family['location']} -> {args.target.rstrip('/')}/families/{created['family']['id']}")


def update(base, person_id, p):
    call(base, "PUT", f"/persons/{person_id}", {
        "name": p["name"], "birthOrder": p["birthOrder"], "birthDate": p["birthDate"], "deathDate": p["deathDate"]})


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="command", required=True)

    b = sub.add_parser("backup", help="save every family to a JSON file")
    b.add_argument("--source", required=True, help="site URL, e.g. https://alshani.runasp.net")
    b.add_argument("--out", default="backups", help="folder for backup files")
    b.set_defaults(run=backup)

    c = sub.add_parser("copy", help="copy one family to another site")
    src = c.add_mutually_exclusive_group(required=True)
    src.add_argument("--source", help="site URL to read the family from")
    src.add_argument("--from-file", help="backup file to read the family from")
    c.add_argument("--family-id", required=True)
    c.add_argument("--target", required=True, help="site URL to create the family in")
    c.set_defaults(run=copy)

    args = parser.parse_args()
    args.run(args)


if __name__ == "__main__":
    main()
