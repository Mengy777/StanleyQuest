"""Generate local subtitle timing for the imported story scenes."""
import argparse
import json
import re
import wave
from pathlib import Path

from export_story_lines import find_localization, fit_captions, split_caption


def main():
    parser = argparse.ArgumentParser()
    for name in ("data", "story", "audio"):
        parser.add_argument("--" + name, required=True, type=Path)
    parser.add_argument("--first", type=int, default=6)
    parser.add_argument("--last", type=int, default=30)
    args = parser.parse_args()
    russian = find_localization(args.data, "ru")
    english = find_localization(args.data, "en")
    def normalized(terms):
        groups = {}
        for key, text in terms.items():
            groups.setdefault(re.sub(r"[_-]", "", key), []).append(text)
        return {key: values[0] for key, values in groups.items() if len(values) == 1}
    ru_normal, en_normal = normalized(russian), normalized(english)
    missing = set()
    for number in range(args.first, args.last + 1):
        logic = json.loads((args.story / f"Map{number}Logic.json").read_text(encoding="utf8"))
        cues = {cue.casefold() for entity in logic["entities"] if entity["kind"] == "scene"
                for cue in entity["cues"]}
        lines = []
        for cue in sorted(cues):
            if cue == "silence":
                lines.append(dict(id=cue, seconds=.5, segments=[]))
                continue
            key = re.sub(r"[_-]", "", cue)
            text = russian.get(cue) or ru_normal.get(key) or english.get(cue) or en_normal.get(key)
            if not text:
                missing.add(cue)
                continue
            segments = split_caption(text)
            seconds = 0
            path = args.audio / (cue + ".wav")
            if path.is_file():
                with wave.open(str(path), "rb") as wav:
                    seconds = wav.getnframes() / wav.getframerate()
            if seconds <= 0:
                seconds = max(3, segments[-1]["start"] + len(segments[-1]["text"]) / 14 + 1,
                              sum(len(s["text"]) for s in segments) / 14 + 1)
            lines.append(dict(id=cue, seconds=seconds, segments=fit_captions(segments, seconds)))
        (args.story / f"Map{number}Lines.json").write_text(
            json.dumps(dict(lines=lines), ensure_ascii=False, indent=2), encoding="utf8")
        print(f"Map {number}: {len(lines)}/{len(cues)} subtitle cues")
    if missing:
        print("Missing localization:", ", ".join(sorted(missing)))


if __name__ == "__main__":
    main()
