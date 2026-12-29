"""Export selected local I2 subtitle terms and voice durations for Map 1.

The output contains game text and must stay in Assets/ThirdPartyGameData.
Requires UnityPy. No audio is copied or decoded.
"""
import argparse
import json
import re
import struct
import textwrap
import wave
from pathlib import Path

import UnityPy


class Reader:
    def __init__(self, data):
        self.data = data
        self.pos = 0

    def integer(self):
        if self.pos + 4 > len(self.data):
            raise ValueError("Unexpected end of localization data")
        value = struct.unpack_from("<i", self.data, self.pos)[0]
        self.pos += 4
        return value

    def string(self):
        size = self.integer()
        if size < 0 or size > 4_000_000 or self.pos + size > len(self.data):
            raise ValueError("Invalid localization string")
        result = self.data[self.pos:self.pos + size].decode("utf-8")
        self.pos = (self.pos + size + 3) & ~3
        return result


def read_terms(data, language):
    r = Reader(data)
    # Unity's MonoBehaviour header, followed by the I2 source settings.
    r.pos = 28
    if r.string() != "I2Languages":
        raise ValueError("Unexpected localization object")
    settings = [r.integer() for _ in range(3)]
    count = r.integer()
    if not 0 < count < 100_000:
        raise ValueError("Unexpected term count")
    terms = {}
    for _ in range(count):
        key, _term_type = r.string(), r.integer()
        n = r.integer()
        if not 0 <= n <= 64:
            raise ValueError("Unexpected language count")
        translations = [r.string() for _ in range(n)]
        flags = r.integer()
        if not 0 <= flags <= 64:
            raise ValueError("Unexpected flags count")
        r.pos = (r.pos + flags + 3) & ~3
        # This game edition has an empty touch translation array.
        if r.integer() != 0:
            raise ValueError("Unsupported touch translations")
        terms[key.casefold()] = translations
    r.integer()  # source flags
    r.integer()  # source version
    r.integer()  # source options
    language_count = r.integer()
    if not 0 < language_count <= 64:
        raise ValueError("Unexpected language table")
    languages = []
    for _ in range(language_count):
        languages.append((r.string(), r.string()))
        r.integer()  # language flags
    matches = [i for i, (_, code) in enumerate(languages) if code.casefold() == language.casefold()]
    if len(matches) != 1:
        raise ValueError("Language not found: " + language)
    index = matches[0]
    return {key: values[index] for key, values in terms.items() if len(values) > index and values[index]}


def find_localization(data_dir, language):
    env = UnityPy.load(str(data_dir / "resources.assets"))
    for obj in env.objects:
        if obj.type.name != "MonoBehaviour":
            continue
        try:
            name = obj.parse_monobehaviour_head().m_Name
        except (ValueError, AttributeError):
            continue
        if name == "I2Languages":
            return read_terms(obj.get_raw_data(), language)
    raise ValueError("I2Languages source could not be read")


def find_voice_durations(data_dir, wanted):
    durations = {}
    for path in sorted(data_dir.glob("sharedassets*.assets")):
        env = UnityPy.load(str(path))
        for obj in env.objects:
            if obj.type.name != "AudioClip":
                continue
            clip = obj.read()
            name = clip.m_Name.casefold()
            if name.startswith("voice_") and name[6:] in wanted and clip.m_Length > 0:
                durations[name[6:]] = float(clip.m_Length)
    return durations


def split_caption(text):
    # I2 split markers indicate when the next caption begins. A trailing
    # marker hides the caption while the rest of the clip plays.
    text = re.sub(r"<br\s*/?>", "\n", text, flags=re.I)
    parts = re.split(r"<split\s*=\s*([\d.]+)\s*>", text, flags=re.I)
    segments = []
    start = 0.0
    for i in range(0, len(parts), 2):
        clean = re.sub(r"<[^>]*>", "", parts[i]).strip()
        segments.append({"start": start, "text": clean})
        if i + 1 < len(parts):
            start = max(start, float(parts[i + 1]))
    return segments


def fit_captions(segments, seconds, max_chars=72):
    # Keep long localized lines readable on the two-line VR panel.
    result = []
    for i, segment in enumerate(segments):
        start = segment["start"]
        end = segments[i + 1]["start"] if i + 1 < len(segments) else seconds
        chunks = textwrap.wrap(segment["text"], width=max_chars, break_long_words=False) or [""]
        weight = sum(max(1, len(chunk)) for chunk in chunks)
        offset = 0
        for chunk in chunks:
            result.append({"start": start + max(0, end - start) * offset / weight, "text": chunk})
            offset += max(1, len(chunk))
    return result


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--data", type=Path, required=True)
    parser.add_argument("--story", type=Path, required=True)
    parser.add_argument("--logic", type=Path, help="Include linked Map 1 scenes")
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--language", default="ru")
    parser.add_argument("--extra", nargs="*", default=[], help="Additional narration IDs")
    parser.add_argument("--audio", type=Path, help="Decoded local narration WAV directory")
    parser.add_argument("--allow-missing-audio", action="store_true", help="Keep available captions when a source clip is absent")
    args = parser.parse_args()
    entries = json.loads(args.story.read_text(encoding="utf8"))["entries"]
    wanted = {entry["cue"].casefold() for entry in entries if entry.get("action", "start") == "start"}
    if args.logic:
        from map_logic_cues import linked_cues
        wanted.update(linked_cues(args.logic))
    wanted.update(f"intro_{part}_{i:02d}" for part in (1, 2) for i in range(7))
    wanted.update(key.casefold() for key in args.extra)
    terms = find_localization(args.data, args.language)
    if args.audio:
        durations = {}
        for key in wanted:
            path = args.audio / (key + ".wav")
            if path.is_file():
                with wave.open(str(path), "rb") as wav:
                    durations[key] = wav.getnframes() / wav.getframerate()
        if len(durations) != len(wanted) and not args.allow_missing_audio:
            raise ValueError("Decoded narration is incomplete")
    else:
        durations = find_voice_durations(args.data, wanted)
    lines = []
    for key in sorted(wanted):
        if key == "silence" and key not in terms:
            lines.append({"id": key, "seconds": durations.get(key, 0.0), "segments": []})
            continue
        if key not in terms:
            print("Missing subtitle:", key)
            continue
        segments = split_caption(terms[key])
        seconds = durations.get(key, 0.0)
        if seconds <= 0:
            seconds = max(3.0, segments[-1]["start"] + len(segments[-1]["text"]) / 14.0 + 1.0,
                          sum(len(part["text"]) for part in segments) / 14.0 + 1.0)
        lines.append({"id": key, "seconds": seconds, "segments": fit_captions(segments, seconds)})
    if len(lines) != len(wanted) and not args.allow_missing_audio:
        raise ValueError("Some requested subtitle terms are missing")
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps({"lines": lines}, ensure_ascii=False, indent=2), encoding="utf8")
    print("Exported", len(lines), "local subtitle cues,", len(durations), "voice durations")


if __name__ == "__main__":
    main()
