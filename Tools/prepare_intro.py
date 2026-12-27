"""Prepare local game video for Android playback and a frame-based fallback.

The input must be the user's local intro video. Generated game data stays ignored.
Requires ffmpeg on PATH.
"""
import argparse
import struct
import subprocess
from pathlib import Path


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--input", required=True, type=Path)
    parser.add_argument("--project", required=True, type=Path)
    parser.add_argument("--ffmpeg", default="ffmpeg")
    args = parser.parse_args()
    video = args.project / "Assets/StreamingAssets/StanleyQuest/intro.mp4"
    frames = args.project / "Assets/ThirdPartyGameData/Resources/StoryVideo/intro-frames.bytes"
    video.parent.mkdir(parents=True, exist_ok=True)
    frames.parent.mkdir(parents=True, exist_ok=True)
    common = [args.ffmpeg, "-hide_banner", "-loglevel", "error", "-y", "-i", str(args.input),
              "-t", "52.5", "-an"]
    subprocess.run(common + ["-vf", "scale=1280:720", "-c:v", "libx264",
                             "-profile:v", "baseline", "-level", "3.1", "-pix_fmt", "yuv420p",
                             "-r", "30", "-crf", "22", "-movflags", "+faststart", str(video)], check=True)
    command = common + ["-vf", "fps=10,scale=800:450", "-c:v", "mjpeg", "-q:v", "4",
                        "-f", "image2pipe", "pipe:1"]
    process = subprocess.Popen(command, stdout=subprocess.PIPE)
    count = 0
    pending = bytearray()
    with frames.open("wb") as out:
        out.write(struct.pack("<4sIf", b"SQF1", 0, 10.0))
        while chunk := process.stdout.read(65536):
            pending.extend(chunk)
            while (end := pending.find(b"\xff\xd9")) >= 0:
                frame = pending[:end + 2]
                del pending[:end + 2]
                if not frame.startswith(b"\xff\xd8"):
                    raise ValueError("Invalid JPEG frame")
                out.write(struct.pack("<I", len(frame)))
                out.write(frame)
                count += 1
        if pending or process.wait() != 0 or count == 0:
            raise RuntimeError("Frame export failed")
        out.seek(0)
        out.write(struct.pack("<4sIf", b"SQF1", count, 10.0))
    print(f"Prepared {count} frames and {video.name}")


if __name__ == "__main__":
    main()
