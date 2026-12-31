"""Export finger joint positions in the same frame as the controller hand mesh."""
import argparse
import json
import math
from pathlib import Path

from generate_controller_hands import (
    Hand, add, basis, in_basis, point, posed, scale, sub, unit,
)


def export(source, output):
    hand = Hand(source / "hand_r.gltf")
    wrist = hand.position("Wrist_R")
    axes = basis(sub(hand.position("Middle_Proximal_R"), wrist),
                 sub(hand.position("Index_Proximal_R"), hand.position("Little_Proximal_R")))
    palmar = scale(axes[2], -1)
    anchor = add(add(wrist, scale(sub(hand.position("Middle_Proximal_R"), wrist), .53)),
                 scale(palmar, .024))
    forward = (0, .35, math.sqrt(1 - .35 ** 2))
    across = (0, forward[2], -forward[1])
    inward = (-1, 0, 0)

    def convert(p):
        q = in_basis(p, anchor, (axes[0], axes[1], palmar))
        values = [round(q[0] * forward[i] + q[1] * across[i] + q[2] * inward[i], 7)
                  for i in range(3)]
        return dict(zip("xyz", values))

    base = {"Index": [20, 27, 15], "Middle": [20, 28, 17], "Ring": [23, 30, 18],
            "Little": [26, 33, 20], "Thumb": [22, 28]}
    curls = {"Index": [60, 70, 42], "Middle": [55, 68, 43], "Ring": [57, 70, 44],
             "Little": [59, 72, 46], "Thumb": [42, 52]}

    def joints(matrices, finger):
        names = ["Proximal", "Intermediate", "Tip"] if finger != "Thumb" else ["Proximal", "Distal", "Tip"]
        result = []
        for suffix in names:
            name = finger + "_" + suffix + "_R"
            node = hand.names[name]
            while node not in hand.joints and node in hand.parents:
                node = hand.parents[node]
            matrix = matrices[hand.joints.index(node)]
            result.append(convert(point(matrix, hand.position(name))))
        return result

    rest = posed(hand, base)
    fingers = []
    for finger in base:
        closed = posed(hand, {**base, finger: curls[finger]})
        fingers.append(dict(name=finger, open=joints(rest, finger), closed=joints(closed, finger)))
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(json.dumps(dict(fingers=fingers), separators=(",", ":")), encoding="utf8")


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("--source", type=Path, default=Path(__file__).parent / "HandSources")
    p.add_argument("--output", type=Path, required=True)
    args = p.parse_args()
    export(args.source, args.output)
