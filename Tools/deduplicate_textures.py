"""Share byte-identical exported textures without changing their pixels.

Run after exporting maps and before importing new scenes. Maps 1–5 retain
their paths because existing scenes already reference those assets. Original
files and manifests are moved to the supplied backup directory on apply.
"""
import argparse
import collections
import hashlib
import json
import os
import shutil
from pathlib import Path


def digest(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(chunk)
    return h.digest()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", required=True, type=Path)
    parser.add_argument("--backup", required=True, type=Path)
    parser.add_argument("--apply", action="store_true")
    args = parser.parse_args()
    root = args.project / "Assets/ThirdPartyGameData"
    maps = sorted((p for p in root.glob("Map*") if p.is_dir()),
                  key=lambda p: int(p.name[3:]))
    by_size = collections.defaultdict(list)
    for folder in maps:
        for path in sorted((folder / "Textures").glob("*.png")):
            by_size[path.stat().st_size].append(path)
    replacements = {}
    for paths in by_size.values():
        if len(paths) < 2:
            continue
        first = {}
        for path in paths:
            key = digest(path)
            canonical = first.setdefault(key, path)
            number = int(path.parent.parent.name[3:])
            if canonical != path and number >= 6:
                replacements[path] = canonical
    print(f"{len(replacements)} byte-identical textures, "
          f"{sum(p.stat().st_size for p in replacements) / 1024**3:.2f} GiB", flush=True)
    if not args.apply:
        return
    if args.backup.exists():
        raise RuntimeError("Backup directory already exists")
    for folder in maps:
        number = int(folder.name[3:])
        if number >= 6 and (folder / f"Map{number}VR.unity").exists():
            raise RuntimeError(f"Map {number} is already imported; its references must be preserved")
    args.backup.mkdir(parents=True)
    changes = collections.defaultdict(dict)
    for old, new in replacements.items():
        changes[old.parent.parent][old.name] = new.relative_to(args.project).as_posix()
    for folder, names in changes.items():
        dest = args.backup / folder.name
        dest.mkdir(parents=True)
        manifest = folder / "map.json"
        shutil.copy2(manifest, dest / "map.json")
        data = json.loads(manifest.read_text(encoding="utf8"))
        for material in data["materials"]:
            if material.get("texture") in names:
                material["texture"] = names[material["texture"]]
        temp = manifest.with_suffix(".json.tmp")
        temp.write_text(json.dumps(data, separators=(",", ":"), ensure_ascii=False), encoding="utf8")
        os.replace(temp, manifest)
        (dest / "Textures").mkdir()
        for name in names:
            source = folder / "Textures" / name
            os.replace(source, dest / "Textures" / name)
            meta = Path(str(source) + ".meta")
            if meta.exists():
                os.replace(meta, dest / "Textures" / meta.name)
    print(f"Originals backed up to {args.backup}", flush=True)


if __name__ == "__main__":
    main()
