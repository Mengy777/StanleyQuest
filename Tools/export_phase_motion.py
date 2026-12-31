"""Export transform curves for named phase animations from a local game copy.

Only simple, single-clip Animator states are supported. Unresolved states and
bindings are reported instead of being replaced with guessed motion.
"""
import argparse
import collections
import json
import math
import struct
import zlib
from pathlib import Path

import UnityPy
from UnityPy.classes import PPtr
from export_extra_routes import LEVELS


def deref(ref, owner):
    if not ref or not ref.get("m_PathID"):
        return None
    return PPtr(m_FileID=ref["m_FileID"], m_PathID=ref["m_PathID"],
                assetsfile=owner.assets_file).deref()


def scalar_curves(clip):
    """Return scalar polynomial keys indexed by Unity's binding curve index."""
    data = clip["m_MuscleClip"]["m_Clip"]["data"]
    stream = data["m_StreamedClip"]
    raw = struct.pack("<" + "I" * len(stream["data"]), *stream["data"])
    curves = collections.defaultdict(list)
    offset = 0
    while offset < len(raw):
        time, count = struct.unpack_from("<fi", raw, offset)
        offset += 8
        if count < 0 or offset + count * 20 > len(raw):
            raise ValueError("Malformed streamed animation")
        for _ in range(count):
            index, a, b, c, d = struct.unpack_from("<i4f", raw, offset)
            offset += 20
            if 0 <= time < 1e6 and 0 <= index < stream["curveCount"]:
                curves[index].append([time, a, b, c, d])
    dense = data["m_DenseClip"]
    count = dense["m_CurveCount"]
    rate = dense["m_SampleRate"]
    samples = dense["m_SampleArray"]
    if count and rate > 0 and len(samples) >= count * dense["m_FrameCount"]:
        for index in range(count):
            keys = curves[stream["curveCount"] + index]
            for frame in range(dense["m_FrameCount"]):
                value = samples[frame * count + index]
                following = samples[min(frame + 1, dense["m_FrameCount"] - 1) * count + index]
                keys.append([dense["m_BeginTime"] + frame / rate, 0., 0., (following - value) * rate, value])
    start = stream["curveCount"] + count
    for index, value in enumerate(data["m_ConstantClip"]["data"]):
        curves[start + index].append([0., 0., 0., 0., value])
    return curves


def state_clips(controller):
    tree = controller.read_typetree(check_read=False)
    names = dict(tree["m_TOS"])
    refs = tree["m_AnimationClips"]
    result = {}
    for machine in tree["m_Controller"]["m_StateMachineArray"]:
        for entry in machine["data"]["m_StateConstantArray"]:
            state = entry["data"]
            trees = state["m_BlendTreeConstantArray"]
            if len(trees) != 1:
                continue
            nodes = trees[0]["data"]["m_NodeArray"]
            if len(nodes) != 1:
                continue
            index = nodes[0]["data"]["m_ClipID"]
            if not 0 <= index < len(refs):
                continue
            for key in ("m_NameID", "m_PathID", "m_FullPathID"):
                if names.get(state[key]):
                    result[names[state[key]].casefold()] = refs[index]
    return result


def export(data, project, number, level, output):
    story = project / "Assets/ThirdPartyGameData/Resources/Story"
    graph = json.loads((story / f"Map{number}Phases.json").read_text(encoding="utf8"))
    targets = graph["targets"]
    wanted = collections.defaultdict(set)
    for phase in graph["phases"]:
        for item in phase["enter"] + phase["leave"]:
            for call in item["calls"]:
                if call["method"] in ("Input_SetAnimation", "Play"):
                    wanted[call["target"]].add(call["text"])
    for nest in graph["nests"]:
        for call in nest["calls"] + nest["offCalls"]:
            if call["method"] in ("Input_SetAnimation", "Play"):
                wanted[call["target"]].add(call["text"])
    env = UnityPy.load(str(data / f"level{level}"))
    objects = {o.path_id: o for o in env.objects}
    transforms = {o.path_id: o.read() for o in env.objects if o.type.name in ("Transform", "RectTransform")}
    games = {o.path_id: o.read() for o in env.objects if o.type.name == "GameObject"}
    paths, by_game = {}, {}

    def visit(tid, path):
        t = transforms[tid]
        game = t.m_GameObject.m_PathID
        if not games[game].m_IsActive:
            return False
        paths[path] = tid
        by_game[game] = path
        child_index = 0
        for child in t.m_Children:
            if child.m_FileID == 0 and child.m_PathID in transforms and visit(child.m_PathID, path + "/" + str(child_index)):
                child_index += 1
        return True

    roots = sorted((games[t.m_GameObject.m_PathID].m_Name, tid) for tid, t in transforms.items()
                   if not t.m_Father.m_PathID and games[t.m_GameObject.m_PathID].m_IsActive)
    for index, (_, tid) in enumerate(roots):
        visit(tid, str(index))

    result, skipped, cache = [], [], {}
    for target, names in wanted.items():
        spec = targets[target]
        tid = paths.get(spec["path"])
        if tid is None or spec["kind"] not in ("PropDynamic", "Animator"):
            continue
        game = games[transforms[tid].m_GameObject.m_PathID]
        components = [objects.get(getattr(c, "component", c).m_PathID) for c in game.m_Component]
        animator = next((o for o in components if o and o.type.name == "Animator"), None)
        if animator is None:
            skipped.extend((target, name) for name in names)
            continue
        try:
            controller = animator.read().m_Controller.deref()
            states = state_clips(controller)
            relative = {}

            def hashes(node, name):
                game_id = transforms[node].m_GameObject.m_PathID
                if game_id in by_game:
                    relative[zlib.crc32(name.encode("utf8")) & 0xffffffff] = by_game[game_id]
                for child in transforms[node].m_Children:
                    if child.m_FileID or child.m_PathID not in transforms:
                        continue
                    child_game = transforms[child.m_PathID].m_GameObject.m_PathID
                    if child_game in by_game:
                        child_name = games[child_game].m_Name
                        hashes(child.m_PathID, name + "/" + child_name if name else child_name)

            hashes(tid, "")
            for name in names:
                ref = states.get(name.casefold())
                if not ref:
                    skipped.append((target, name))
                    continue
                obj = deref(ref, controller)
                key = (obj.assets_file.name, obj.path_id)
                if key not in cache:
                    cache[key] = obj.read_typetree(check_read=False)
                clip = cache[key]
                curves = scalar_curves(clip)
                bindings = clip["m_ClipBindingConstant"]["genericBindings"]
                tracks, index = [], 0
                for binding in bindings:
                    attr = binding["attribute"]
                    size = {1: 3, 2: 4, 3: 3, 4: 3}.get(attr, 1) if binding["typeID"] == 4 else 1
                    path = relative.get(binding["path"])
                    if binding["typeID"] == 4 and attr in (1, 2, 3, 4) and path is not None:
                        channels = [curves.get(index + i, []) for i in range(size)]
                        if all(channels):
                            encoded = [dict(keys=[dict(t=k[0], a=k[1], b=k[2], c=k[3], d=k[4])
                                                  for k in channel]) for channel in channels]
                            tracks.append(dict(path=path, attribute=attr, channels=encoded))
                    index += size
                if tracks:
                    result.append(dict(target=target, name=name, seconds=max(0., clip["m_MuscleClip"]["m_StopTime"]), tracks=tracks))
                else:
                    skipped.append((target, name))
        except (ValueError, AttributeError, KeyError, OSError, struct.error) as exc:
            print(f"Map {number} target {target}: {exc}", flush=True)
            skipped.extend((target, name) for name in names)
    output.mkdir(parents=True, exist_ok=True)
    (output / f"Map{number}Motion.json").write_text(json.dumps(dict(clips=result), separators=(",", ":"), allow_nan=False), encoding="utf8")
    print(f"Map {number}: {len(result)} clips, {len(skipped)} unresolved", flush=True)


def main():
    parser = argparse.ArgumentParser()
    for name in ("data", "project", "output"):
        parser.add_argument("--" + name, type=Path, required=True)
    parser.add_argument("--maps", type=int, nargs="+", default=list(LEVELS))
    args = parser.parse_args()
    for number in args.maps:
        export(args.data, args.project, number, LEVELS[number], args.output)


if __name__ == "__main__":
    main()
