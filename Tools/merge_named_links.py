"""Merge newly resolved named links into an existing local story graph.

Use after exporting the same level with export_map_logic.py. Game data stays
outside Git. The original graph is backed up before any change.
"""
import argparse
import json
from pathlib import Path


def link_key(link):
    return (link["output"], link["input"], link["target"], round(link["delay"], 5),
            link["once"], link["parameter"])


def merge(existing, exported, backup):
    old = json.loads(existing.read_text(encoding="utf-8-sig"))
    new = json.loads(exported.read_text(encoding="utf-8-sig"))
    a = {e["node"]: e for e in old["entities"]}
    b = {e["node"]: e for e in new["entities"]}
    if not a.keys() <= b.keys():
        raise ValueError("Graphs do not describe the same level")
    extra = b.keys() - a.keys()
    for node in sorted(extra):
        old["entities"].append(b[node])
        a[node] = b[node]
    added = 0
    for node, entity in a.items():
        if (entity["name"], entity["kind"]) != (b[node]["name"], b[node]["kind"]):
            raise ValueError(f"Mismatched entity {node}")
        links = entity.setdefault("links", [])
        known = {link_key(link) for link in links}
        for link in b[node].get("links", []):
            key = link_key(link)
            if key not in known:
                links.append(link)
                known.add(key)
                added += 1
    if added or extra:
        if not backup.exists():
            backup.write_bytes(existing.read_bytes())
        existing.write_text(json.dumps(old, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"Added {added} links and {len(extra)} entities")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    for name in ("existing", "exported", "backup"):
        parser.add_argument("--" + name, required=True, type=Path)
    args = parser.parse_args()
    merge(args.existing, args.exported, args.backup)
