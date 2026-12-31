"""Fill missing captions without replacing existing locally authored timings."""
import argparse
import json
import re
from pathlib import Path

from export_story_lines import find_localization, fit_captions, split_caption


def normalized(key):
    return re.sub(r"[_-]", "", key.casefold())


def unique_terms(terms):
    groups = {}
    for key, text in terms.items():
        groups.setdefault(normalized(key), []).append(text)
    return {key: values[0] for key, values in groups.items() if len(values) == 1}


def main():
    parser = argparse.ArgumentParser()
    for name in ("data", "story", "voice-index"):
        parser.add_argument("--" + name, required=True, type=Path)
    args = parser.parse_args()
    ru, en = (find_localization(args.data, lang) for lang in ("ru", "en"))
    rn, en_normal = unique_terms(ru), unique_terms(en)
    bank = json.loads(args.voice_index.read_text(encoding="utf8"))
    durations = {e["key"].casefold(): e["samples"] / bank["rate"] for e in bank["entries"]}
    for number in range(1, 31):
        logic = json.loads((args.story / f"Map{number}Logic.json").read_text(encoding="utf8"))
        path = args.story / f"Map{number}Lines.json"
        catalog = json.loads(path.read_text(encoding="utf8"))
        known = {line["id"].casefold() for line in catalog["lines"]}
        wanted = {cue.casefold() for e in logic["entities"] if e["kind"] == "scene" for cue in e.get("cues", [])}
        added = 0
        for cue in sorted(wanted - known):
            text = ru.get(cue) or rn.get(normalized(cue)) or en.get(cue) or en_normal.get(normalized(cue))
            if not text:
                continue
            parts = split_caption(text)
            seconds = durations.get("ru:" + cue) or durations.get("en:" + cue)
            if not seconds:
                seconds = max(3., parts[-1]["start"] + len(parts[-1]["text"]) / 14 + 1,
                              sum(len(part["text"]) for part in parts) / 14 + 1)
            catalog["lines"].append(dict(id=cue, seconds=seconds, segments=fit_captions(parts, seconds)))
            added += 1
        if added:
            path.write_text(json.dumps(catalog, ensure_ascii=False, indent=2), encoding="utf8")
        print(f"Map {number}: added {added}, unresolved {len(wanted - known) - added}")


if __name__ == "__main__":
    main()
