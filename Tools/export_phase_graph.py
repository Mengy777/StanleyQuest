"""Export a restricted, data-only set of local Unity phase events.

Unity's generated type tree does not decode nested persistent UnityEvents in
this edition. Read their serialized 2019 layout and reject malformed records.
No executable methods or console commands are imported.
"""
import argparse
import json
import struct
from collections import defaultdict
from pathlib import Path

import UnityPy
from export_extra_routes import LEVELS


class Reader:
    def __init__(self, data, offset=32):
        self.data, self.pos = data, offset

    def read(self, fmt):
        fmt = "<" + fmt
        result = struct.unpack_from(fmt, self.data, self.pos)
        self.pos += struct.calcsize(fmt)
        return result[0] if len(result) == 1 else result

    def string(self):
        n = self.read("i")
        if n < 0 or n > 100000 or self.pos + n > len(self.data):
            raise ValueError("Invalid serialized string")
        s = self.data[self.pos:self.pos+n].decode("utf8")
        self.pos = (self.pos + n + 3) & ~3
        return s

    def count(self):
        n = self.read("i")
        if not 0 <= n <= 10000:
            raise ValueError("Invalid serialized array")
        return n

    def event(self):
        calls = []
        for _ in range(self.count()):
            target = self.read("iq")
            method, mode = self.string(), self.read("i")
            obj = self.read("iq")
            self.string()  # object argument assembly name
            integer, floating = self.read("i"), self.read("f")
            string, boolean, state = self.string(), self.read("i"), self.read("i")
            if state != 0:
                calls.append((target, method, obj, integer, floating, string, boolean, mode))
        return calls

    def items(self):
        result = []
        for _ in range(self.count()):
            mode = self.read("i")
            self.string()  # editor description
            seconds = self.read("f")
            result.append((mode == 0, seconds, self.event()))
        return result


def export(data, project, number, generator, output=None):
    env = UnityPy.load(str(data / f"level{LEVELS[number]}"))
    env.typetree_generator = generator
    objects = {o.path_id: o for o in env.objects}
    transforms = {o.path_id: o.read() for o in env.objects
                  if o.type.name in ("Transform", "RectTransform")}
    games = {o.path_id: o.read() for o in env.objects if o.type.name == "GameObject"}
    classes = {}

    def cls(o):
        if o.path_id not in classes:
            try:
                classes[o.path_id] = (o.parse_monobehaviour_head().m_Script.deref_parse_as_object().m_ClassName
                                      if o.type.name == "MonoBehaviour" else o.type.name)
            except (ValueError, AttributeError):
                classes[o.path_id] = ""
        return classes[o.path_id]

    # Match export_map1.py's active hierarchy and sibling order.
    go_index, paths, parents = {}, {}, {}
    def visit(tid, path, parent):
        t = transforms[tid]
        go = t.m_GameObject.m_PathID
        if not games[go].m_IsActive:
            return False
        go_index[go], paths[go], parents[go] = len(go_index), path, parent
        child_index = 0
        for child in t.m_Children:
            if child.m_FileID == 0 and child.m_PathID in transforms:
                if visit(child.m_PathID, path + "/" + str(child_index), go):
                    child_index += 1
        return True

    roots = sorted((games[t.m_GameObject.m_PathID].m_Name, tid)
                   for tid, t in transforms.items() if not t.m_Father.m_PathID
                   and games[t.m_GameObject.m_PathID].m_IsActive)
    for i, (_, tid) in enumerate(roots):
        visit(tid, str(i), None)
    story = project / "Assets/ThirdPartyGameData/Resources/Story"
    logic = json.loads((story / f"Map{number}Logic.json").read_text(encoding="utf8"))
    nodes = {e["node"] for e in logic["entities"]}
    source_nodes = {idx: go for go, idx in go_index.items()}
    component_nodes = {e["sourceComponent"]: e["node"] for e in logic["entities"] if "sourceComponent" in e}
    for component, node in component_nodes.items():
        if node not in source_nodes and component in objects:
            source_nodes[node] = objects[component].parse_monobehaviour_head().m_GameObject.m_PathID
    for e in logic["entities"]:
        go = source_nodes.get(e["node"])
        if go is None or games[go].m_Name != e["name"]:
            raise ValueError(f"Hierarchy mismatch in map {number}: {e['name']}")

    def game_of(o):
        if o.type.name == "GameObject":
            return o.path_id
        try:
            return (o.parse_monobehaviour_head().m_GameObject.m_PathID if o.type.name == "MonoBehaviour"
                    else o.read().m_GameObject.m_PathID)
        except (AttributeError, ValueError):
            return 0

    targets, target_ids, phases, managers, nests, links = [], {}, [], [], [], []
    todo = []
    def target(ptr):
        file_id, pid = ptr
        if file_id != 0 or not pid or pid not in objects:
            return -1
        if pid in target_ids:
            return target_ids[pid]
        o = objects[pid]
        go = game_of(o)
        if go not in go_index:
            return -1
        idx = len(targets)
        target_ids[pid] = idx
        node = component_nodes.get(pid, go_index[go] if go_index[go] in nodes else -1)
        record = dict(id=idx, node=node, path=paths[go], kind=cls(o),
                      enabled=bool(o.get_raw_data()[12]) if o.type.name == "MonoBehaviour" else True)
        if o.type.name == "Light":
            light = o.read()
            color = light.m_Color
            record.update(lightType=int(light.m_Type), intensity=float(light.m_Intensity),
                          range=float(light.m_Range), spotAngle=float(light.m_SpotAngle),
                          lightColor={k: float(getattr(color, k)) for k in "rgba"},
                          enabled=bool(light.m_Enabled))
        targets.append(record)
        todo.append(o)
        return idx

    def calls(raw, owner, dynamic_string=None, dynamic_float=None):
        result = []
        for ptr, method, obj, integer, floating, string, boolean, mode in raw:
            dest = target(ptr)
            if dest < 0:
                continue
            arg = target(obj) if mode == 2 else -1
            asset_name = ""
            if method == "set_material" and obj[1]:
                try:
                    from UnityPy.classes import PPtr
                    asset = PPtr(m_FileID=obj[0], m_PathID=obj[1], assetsfile=owner.assets_file).deref()
                    if asset.type.name == "Material":
                        asset_name = asset.read().m_Name
                except (ValueError, AttributeError, OSError):
                    pass
            if mode == 0 and dynamic_string is not None:
                string = dynamic_string
            if mode == 0 and dynamic_float is not None:
                floating = dynamic_float
                string = str(dynamic_float)
            result.append(dict(target=dest, method=method, objectArg=arg, integer=integer,
                               floating=floating, text=string, boolean=bool(boolean), mode=mode,
                               assetName=asset_name))
        return result

    def nest_record(o, tid):
        r = Reader(o.get_raw_data())
        event_type = r.read("i")
        r.read("f"); r.read("f")  # off/on values
        first, second, value = r.event(), r.event(), r.event()
        parameter_float = r.read("f")
        string_event = r.event()
        parameter_string = r.string()
        fire_once = bool(r.read("B"))
        if event_type == 4:
            first, second = value, []
        elif event_type == 32:
            first, second = string_event, []
        return dict(target=tid, eventType=event_type, fireOnce=fire_once,
                    calls=calls(first, o, parameter_string if event_type == 32 else None,
                                parameter_float if event_type == 4 else None),
                    offCalls=calls(second, o) if event_type in (2, 16) else [])

    # Register managers and phases first. Nested targets are discovered below.
    for o in env.objects:
        if o.type.name == "MonoBehaviour" and cls(o) in ("Phase", "PhaseManager"):
            target((0, o.path_id))
    cursor = 0
    while cursor < len(todo):
        o = todo[cursor]
        cursor += 1
        tid, kind = target_ids[o.path_id], cls(o)
        if kind == "Phase":
            r = Reader(o.get_raw_data())
            enter, leave = r.items(), r.items()
            def items(seq):
                return [dict(enabled=en, seconds=max(0, sec), calls=calls(ev, o)) for en, sec, ev in seq]
            phases.append(dict(target=tid, enter=items(enter), leave=items(leave)))
        elif kind == "PhaseManager":
            go = game_of(o)
            prefix = paths[go] + "/"
            children = [(go_index[g], g) for g in go_index if paths[g].startswith(prefix)]
            children.sort()
            ids = []
            for _, child_go in children:
                for pair in games[child_go].m_Component:
                    ptr = getattr(pair, "component", pair)
                    child = objects.get(ptr.m_PathID) if ptr.m_FileID == 0 else None
                    if child and cls(child) == "Phase":
                        ids.append(target((0, child.path_id)))
            managers.append(dict(target=tid, auto=bool(o.get_raw_data()[32]), phases=ids))
        elif kind == "NestInput":
            nests.append(nest_record(o, tid))

    # Retain source outputs whose recipients are phase managers or NestInputs.
    # The regular entity exporter handles the other recipients.
    for e in logic["entities"]:
        go = source_nodes[e["node"]]
        for pair in games[go].m_Component:
            ptr = getattr(pair, "component", pair)
            o = objects.get(ptr.m_PathID) if ptr.m_FileID == 0 else None
            if "sourceComponent" in e and o and o.path_id != e["sourceComponent"]:
                continue
            if not o or o.type.name != "MonoBehaviour" or cls(o) not in {
                "RotatingDoor", "TriggerMultiple", "LogicRelay", "FuncButton", "ChoreographedScene",
                "LogicCase", "MathCounter", "FuncBrush", "MoveLinear", "TriggerChangelevel",
                "TriggerTeleport", "Tracktrain", "PathTrack"}:
                continue
            try:
                tree = o.read_typetree(check_read=False)
            except (ValueError, EOFError, AttributeError):
                continue
            for c in tree.get("expandedConnections", []):
                nest = c.get("nestInput", {})
                if nest.get("m_FileID") == 0 and nest.get("m_PathID"):
                    dest = target((0, nest["m_PathID"]))
                    if dest >= 0:
                        links.append(dict(source=e["node"], output=int(c.get("output", 0)),
                                          target=dest, delay=max(0., float(c.get("delay", 0))),
                                          once=bool(c.get("onceOnly", False))))
                    continue
                ref = c.get("recipientObject", {})
                obj = objects.get(ref.get("m_PathID")) if ref.get("m_FileID") == 0 else None
                if not obj:
                    continue
                target_go = game_of(obj)
                if target_go not in go_index or go_index[target_go] in nodes:
                    continue
                for pair2 in games[target_go].m_Component:
                    p2 = getattr(pair2, "component", pair2)
                    o2 = objects.get(p2.m_PathID) if p2.m_FileID == 0 else None
                    if o2 and cls(o2) in ("NestInput", "PhaseManager"):
                        dest = target((0, o2.path_id))
                        if dest >= 0:
                            links.append(dict(source=e["node"], output=int(c.get("output", 0)),
                                              target=dest, delay=max(0., float(c.get("delay", 0))),
                                              once=bool(c.get("onceOnly", False))))
                        break
            break
    # Resolve any NestInputs discovered by output links.
    while cursor < len(todo):
        o = todo[cursor]; cursor += 1
        if cls(o) == "NestInput":
            nests.append(nest_record(o, target_ids[o.path_id]))
    out = (output or story) / f"Map{number}Phases.json"
    out.write_text(json.dumps(dict(targets=targets, phases=phases, managers=managers,
                                   nests=nests, links=links), separators=(",", ":")), encoding="utf8")
    print(f"Map {number}: {len(phases)} phases, {len(managers)} managers, {len(nests)} inputs, {len(links)} links", flush=True)


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--data", required=True, type=Path)
    p.add_argument("--unity-data", required=True, type=Path)
    p.add_argument("--project", required=True, type=Path)
    p.add_argument("--output", type=Path)
    p.add_argument("--maps", type=int, nargs="+", default=list(LEVELS))
    args = p.parse_args()
    from UnityPy.helpers.TypeTreeGenerator import TypeTreeGenerator
    gen = TypeTreeGenerator("2019.4.33f1")
    mono = args.unity_data / "MonoBleedingEdge/lib/mono/4.5"
    for f in [mono/"mscorlib.dll", mono/"System.dll", mono/"System.Core.dll",
              mono/"Facades/netstandard.dll", *(args.unity_data/"Managed/UnityEngine").glob("*.dll")]:
        gen.load_dll(f.read_bytes())
    gen.load_local_dll_folder(str(args.data/"Managed"))
    if args.output:
        args.output.mkdir(parents=True, exist_ok=True)
    for number in args.maps:
        export(args.data, args.project, number, gen, args.output)


if __name__ == "__main__":
    main()
