"""Extract the original menu display font from a local game installation."""

import argparse
from pathlib import Path

import UnityPy


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--data", type=Path, required=True, help="Game *_Data directory")
    parser.add_argument("--output", type=Path, required=True, help="Local Resources/Fonts directory")
    args = parser.parse_args()
    env = UnityPy.load(str(args.data / "sharedassets1.assets"))
    for obj in env.objects:
        if obj.type.name != "Font":
            continue
        font = obj.read()
        if font.m_Name == "LeagueGothic-Regular" and font.m_FontData:
            args.output.mkdir(parents=True, exist_ok=True)
            path = args.output / "LeagueGothic-Regular.ttf"
            path.write_bytes(bytes(font.m_FontData))
            print(path)
            return
    raise RuntimeError("The original menu font was not found")


if __name__ == "__main__":
    main()
