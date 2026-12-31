"""Pack locally supplied narration into a compact IMA ADPCM bank.

Requires Python 3.10 (audioop). The bank and original WAVs stay local.
"""
import argparse
import audioop
import json
import wave
from pathlib import Path

RATE = 22050


def encode(path):
    with wave.open(str(path), "rb") as wav:
        channels, width, rate = wav.getnchannels(), wav.getsampwidth(), wav.getframerate()
        if wav.getcomptype() != "NONE" or channels not in (1, 2):
            raise ValueError(f"Unsupported WAV: {path}")
        pcm = wav.readframes(wav.getnframes())
    if width == 1:
        pcm = audioop.bias(pcm, 1, -128)
    if width != 2:
        pcm = audioop.lin2lin(pcm, width, 2)
    if channels == 2:
        pcm = audioop.tomono(pcm, 2, .5, .5)
    if rate != RATE:
        pcm, _ = audioop.ratecv(pcm, 2, 1, rate, RATE, None)
    samples = len(pcm) // 2
    if not samples:
        raise ValueError(f"Empty WAV: {path}")
    if samples & 1:
        pcm += pcm[-2:]
    encoded, _ = audioop.lin2adpcm(pcm, 2, None)
    return encoded, samples


def pack(english, russian, output, chunk_mb=8):
    output.mkdir(parents=True, exist_ok=True)
    entries = []
    bank, chunk = None, 0
    try:
        for language, folder in (("en", english), ("ru", russian)):
            for path in sorted(folder.glob("*.wav")):
                encoded, samples = encode(path)
                if bank is None or (chunk_mb > 0 and bank.tell() and bank.tell() + len(encoded) > chunk_mb * 1024 * 1024):
                    if bank is not None:
                        bank.close()
                        chunk += 1
                    bank = (output / f"Bank{chunk:03d}.bytes").open("wb")
                entries.append(dict(key=language + ":" + path.stem.casefold(),
                                    bank=chunk, offset=bank.tell(), samples=samples))
                bank.write(encoded)
    finally:
        if bank is not None:
            bank.close()
    if not entries:
        raise ValueError("No narration files found")
    (output / "Index.json").write_text(
        json.dumps(dict(rate=RATE, entries=entries), separators=(",", ":")), encoding="utf-8")
    print(f"Packed {len(entries)} clips at {RATE} Hz")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    for name in ("english", "russian", "output"):
        parser.add_argument("--" + name, type=Path, required=True)
    parser.add_argument("--chunk-mb", type=int, default=8)
    args = parser.parse_args()
    pack(args.english, args.russian, args.output, args.chunk_mb)
