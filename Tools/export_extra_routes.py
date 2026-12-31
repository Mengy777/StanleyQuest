"""Export additional playable routes from a local copy of the game.

No game assets are written outside the ignored ThirdPartyGameData directory.
The level numbers are indices in the original Unity build settings.
"""
import argparse
import subprocess
import sys
from pathlib import Path

LEVELS = {6: 26, 7: 28, 8: 15, 9: 11, 10: 31, 11: 16, 12: 10,
          13: 6, 14: 12, 15: 13, 16: 23, 17: 24, 18: 25, 19: 30,
          20: 29, 21: 7, 22: 8, 23: 9, 24: 20, 25: 22, 26: 21,
          27: 27, 28: 4, 29: 19, 30: 32}


def main():
    parser = argparse.ArgumentParser()
    for name in ("data", "unity-data", "project", "logs"):
        parser.add_argument("--" + name, type=Path, required=True)
    parser.add_argument("--maps", nargs="+", type=int, default=list(LEVELS))
    args = parser.parse_args()
    tools = Path(__file__).resolve().parent
    args.logs.mkdir(parents=True, exist_ok=True)
    for number in args.maps:
        level = LEVELS[number]
        root = args.project / "Assets/ThirdPartyGameData" / f"Map{number}"
        logic = args.project / "Assets/ThirdPartyGameData/Resources/Story" / f"Map{number}Logic.json"
        root.mkdir(parents=True, exist_ok=True)
        commands = [
            [sys.executable, str(tools / "export_map1.py"), "--data", str(args.data),
             "--output", str(root), "--level", str(level), "--all-roots"],
            [sys.executable, str(tools / "export_map_logic.py"), "--data", str(args.data),
             "--unity-data", str(args.unity_data), "--map", str(root / "map.json"),
             "--output", str(logic), "--level", str(level), "--all-roots"],
        ]
        with (args.logs / f"map{number}-export.log").open("w", encoding="utf8") as log:
            for command in commands:
                print("Running", command[1], "for map", number, flush=True)
                subprocess.run(command, stdout=log, stderr=subprocess.STDOUT, check=True)


if __name__ == "__main__":
    main()
