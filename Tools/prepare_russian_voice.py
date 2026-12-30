"""Prepare locally supplied 2013 narrator WAVs for the matching story cues.

The audio stays in the ignored ThirdPartyGameData folder. No files are fetched.
"""
import argparse
import json
import shutil
import wave
from pathlib import Path


def prepare(source, story, output):
    audio = {p.stem.casefold(): p for p in source.glob("*.wav")}
    wanted = set()
    for path in story.glob("Map*Lines.json"):
        wanted.update(line["id"].casefold() for line in
                      json.loads(path.read_text(encoding="utf-8-sig"))["lines"])
    output.mkdir(parents=True, exist_ok=True)
    matched = {}
    for cue in sorted(wanted):
        src = audio.get(cue)
        if src is None:
            continue
        with wave.open(str(src), "rb") as wav:
            duration = wav.getnframes() / wav.getframerate()
            if wav.getnchannels() not in (1, 2) or duration <= 0:
                raise ValueError("Invalid voice file " + str(src))
        dest = output / (cue + ".wav")
        if not dest.exists() or dest.stat().st_size != src.stat().st_size:
            shutil.copyfile(src, dest)
        matched[cue] = round(duration, 4)
    print(f"Prepared {len(matched)} of {len(wanted)} cues; "
          f"{len(wanted) - len(matched)} will use the existing voice.")
    return matched


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--source", required=True, type=Path)
    parser.add_argument("--story", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    prepare(args.source, args.story, args.output)
