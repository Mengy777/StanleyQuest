"""Decode only locally supplied, explicitly selected narration clips for Map 1.

Requires UnityPy and vgmstream-cli. Generated WAV files are local game data and
must remain under the Git-ignored ThirdPartyGameData directory.
"""
import argparse
import gc
import json
import re
import subprocess
import wave
from pathlib import Path

import UnityPy
from UnityPy.helpers.ResourceReader import get_resource_data


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--data", type=Path, required=True)
    parser.add_argument("--bundle", type=Path, help="Local StreamingAssets/voice.default bundle")
    parser.add_argument("--search-other-assets", action="store_true", help="Search local assets for clips absent from the bundle")
    parser.add_argument("--story", type=Path, required=True)
    parser.add_argument("--logic", type=Path, help="Include linked Map 1 scenes")
    parser.add_argument("--route-logic", type=Path, help="Directory containing imported route logic")
    parser.add_argument("--allow-missing", action="store_true")
    parser.add_argument("--decoder", type=Path, required=True)
    parser.add_argument("--work", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    wanted = {e["cue"].casefold() for e in json.loads(args.story.read_text(encoding="utf8"))["entries"]
              if e.get("action", "start") == "start"}
    if args.logic:
        from map_logic_cues import linked_cues
        wanted.update(linked_cues(args.logic))
    if args.route_logic:
        for path in args.route_logic.glob("Map*Logic.json"):
            logic = json.loads(path.read_text(encoding="utf-8-sig"))
            wanted.update(cue.casefold() for entity in logic["entities"] if entity["kind"] == "scene"
                          for cue in entity["cues"] if cue.casefold() != "silence")
    wanted.update(f"intro_{part}_{i:02d}" for part in (1, 2) for i in range(7))
    wanted.add("two_doors_right_00")
    if any(not re.fullmatch(r"[a-z0-9_-]+", name) for name in wanted):
        raise ValueError("Invalid narration identifier")
    args.work.mkdir(parents=True, exist_ok=True)
    args.output.mkdir(parents=True, exist_ok=True)
    raw = args.work / "narration.fsb"
    found = set()
    for cue in wanted:
        output = args.output / (cue + ".wav")
        if output.is_file():
            with wave.open(str(output), "rb") as wav:
                if wav.getnframes() > 0 and wav.getnchannels() in (1, 2):
                    found.add(cue)
    assets = ([args.bundle] if args.bundle else
              list(args.data.glob("sharedassets*.assets")) + list(args.data.glob("level*"))
              + [args.data / "resources.assets"])
    if args.bundle and args.search_other_assets:
        assets += sorted(args.data.glob("sharedassets*.assets")) + sorted(args.data.glob("level*"))
    # Level files have no extension, while shared asset files do.
    for asset in dict.fromkeys(p for p in assets if p.is_file() and
                               (p == args.bundle or not p.suffix or p.name.endswith(".assets"))):
        env = UnityPy.load(str(asset))
        for obj in env.objects:
            if obj.type.name != "AudioClip":
                continue
            clip = obj.read()
            name = clip.m_Name.casefold()
            if not name.startswith("voice_") or name[6:] not in wanted:
                continue
            cue = name[6:]
            if cue in found:
                continue
            output = args.output / (cue + ".wav")
            if output.is_file():
                with wave.open(str(output), "rb") as wav:
                    if wav.getnframes() > 0 and wav.getnchannels() in (1, 2):
                        found.add(cue)
                        continue
            resource = clip.m_Resource
            if clip.m_AudioData:
                data = bytes(clip.m_AudioData)
            elif resource and (resource.m_Source.startswith("archive:/") or
                               (args.data / Path(resource.m_Source).name).is_file()):
                data = get_resource_data(resource.m_Source, obj.assets_file,
                                         resource.m_Offset, resource.m_Size)
            else:
                raise FileNotFoundError(f"Missing resource for {cue}: {resource}")
            if not data.startswith((b"FSB5", b"RIFF", b"OggS")):
                raise ValueError(f"Unexpected audio container for {cue}")
            raw.write_bytes(data)
            subprocess.run([str(args.decoder), "-i", "-o", str(output), str(raw)],
                           check=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
            with wave.open(str(output), "rb") as wav:
                if wav.getnframes() <= 0 or wav.getnchannels() not in (1, 2):
                    raise ValueError(f"Invalid narration WAV: {cue}")
            found.add(cue)
        if len(found) == len(wanted):
            break
        del env
        gc.collect()
    missing = sorted(wanted - found)
    print(f"Decoded {len(found)}/{len(wanted)} narration clips", flush=True)
    if missing and not args.allow_missing:
        raise ValueError("Missing narration: " + ", ".join(missing))
    if missing:
        print("Missing narration:", ", ".join(missing), flush=True)


if __name__ == "__main__":
    main()
