"""Export the supported local Map 1 entity graph. Game data stays outside Git."""
import argparse
import json
from fnmatch import fnmatchcase
from collections import Counter, defaultdict
from pathlib import Path

import UnityPy
from UnityPy.helpers.TypeTreeGenerator import TypeTreeGenerator

KINDS = {
    "RotatingDoor": "door", "TriggerMultiple": "trigger", "LogicRelay": "relay",
    "FuncButton": "button", "ChoreographedScene": "scene", "EasyPortal": "portal",
    "LogicCase": "case", "MathCounter": "counter",
    "FuncBrush": "brush", "MoveLinear": "linear",
    "TriggerChangelevel": "level", "TriggerTeleport": "teleport",
    "TeleportDestination": "destination", "Tracktrain": "train", "PathTrack": "path",
}


def xyz(v):
    return {k: float(v[k]) for k in "xyz"}


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--data", type=Path, required=True)
    p.add_argument("--unity-data", type=Path, required=True)
    p.add_argument("--map", type=Path, required=True)
    p.add_argument("--output", type=Path, required=True)
    p.add_argument("--level", type=int, default=3)
    p.add_argument("--all-roots", action="store_true")
    args = p.parse_args()
    mono = args.unity_data / "MonoBleedingEdge/lib/mono/4.5"
    gen = TypeTreeGenerator("2019.4.33f1")
    for f in [mono/"mscorlib.dll", mono/"System.dll", mono/"System.Core.dll",
              mono/"Facades/netstandard.dll", *(args.unity_data/"Managed/UnityEngine").glob("*.dll")]:
        gen.load_dll(f.read_bytes())
    gen.load_local_dll_folder(str(args.data/"Managed"))
    env = UnityPy.load(str(args.data/f"level{args.level}"))
    env.typetree_generator = gen
    objs = {o.path_id: o for o in env.objects}
    transforms = {o.path_id: o.read() for o in env.objects if o.type.name in ("Transform", "RectTransform")}
    games = {o.path_id: o.read() for o in env.objects if o.type.name == "GameObject"}
    script_names = {}

    def script(o):
        if o.type.name != "MonoBehaviour":
            return ""
        try:
            ptr = o.parse_monobehaviour_head().m_Script
            key = (ptr.m_FileID, ptr.m_PathID)
            if key not in script_names:
                script_names[key] = ptr.deref_parse_as_object().m_ClassName
            return script_names[key]
        except Exception:
            return ""

    def parts(go):
        for pair in go.m_Component:
            ptr = getattr(pair, "component", pair)
            if ptr.m_FileID == 0 and ptr.m_PathID in objs:
                yield objs[ptr.m_PathID]

    nodes = json.loads(args.map.read_text(encoding="utf8"))["nodes"]
    roots = defaultdict(list)
    for tid, t in transforms.items():
        if not t.m_Father.m_PathID:
            roots[games[t.m_GameObject.m_PathID].m_Name].append(tid)
    ordered = []

    def visit(tid, parent):
        t = transforms[tid]
        go = games[t.m_GameObject.m_PathID]
        if not go.m_IsActive:
            return
        i = len(ordered)
        if i >= len(nodes) or nodes[i]["name"] != go.m_Name or nodes[i]["parent"] != parent:
            raise ValueError(f"Map differs from source at {i}: {go.m_Name}")
        ordered.append(t.m_GameObject.m_PathID)
        for child in t.m_Children:
            if child.m_FileID == 0 and child.m_PathID in transforms:
                visit(child.m_PathID, i)

    if args.all_roots:
        for name, tid in sorted((name, tid) for name, ids in roots.items() for tid in ids
                                if games[transforms[tid].m_GameObject.m_PathID].m_IsActive):
            visit(tid, -1)
    else:
        for n in nodes:
            if n["parent"] == -1:
                candidates = roots[n["name"]]
                if len(candidates) != 1:
                    raise ValueError("Ambiguous area " + n["name"])
                visit(candidates[0], -1)
    if len(ordered) != len(nodes):
        raise ValueError("Map and source node counts differ")
    index = {g: i for i, g in enumerate(ordered)}
    paths, counts = [], Counter()
    for n in nodes:
        parent = n["parent"]
        paths.append((paths[parent] + "/" if parent >= 0 else "") + str(counts[parent]))
        counts[parent] += 1
    def resolve_ref(ref):
        obj = objs.get(ref.get("m_PathID")) if ref.get("m_FileID") == 0 else None
        if obj is None:
            return -1
        if obj.type.name == "GameObject":
            return index.get(obj.path_id, -1)
        try:
            go = (obj.parse_monobehaviour_head().m_GameObject if obj.type.name == "MonoBehaviour"
                  else obj.read().m_GameObject)
            return index.get(go.m_PathID, -1)
        except Exception:
            return -1

    components = {g: list(parts(games[g])) for g in ordered}
    entities, trees, by_go = [], {}, {}
    next_node = len(nodes)
    errors = Counter()
    for g in ordered:
        for o in components[g]:
            cls = script(o)
            if cls not in KINDS:
                continue
            try:
                t = o.read_typetree(check_read=False)
            except Exception:
                errors[cls] += 1
                continue
            i, kind = index[g], KINDS[cls]
            e = dict(node=i, sourceComponent=o.path_id, path=paths[i], name=nodes[i]["name"], kind=kind,
                     enabled=bool(t.get("isEnabled", not t.get("disabled", False))),
                     once=bool(t.get("onceOnly", False)), locked=bool(t.get("isLocked", t.get("locked", False))),
                     usable=bool(t.get("usable", True)), drawing=bool(t.get("isDrawing", True)),
                     spawnAngle=0., openAngle=90., speed=120., axis=dict(x=0., y=1., z=0.),
                     auto=bool(t.get("auto", False)), resetDelay=float(t.get("delayBeforeReset", -1)),
                     shapes=[], cues=[], links=[], target=-1,
                     moveDir=dict(x=0., y=0., z=0.), distance=0., startPos=0., lip=0., worldToLocal=False,
                     minimum=float(t.get("min", 0)), maximum=float(t.get("max", 0)),
                     value=float(t.get("startValue", 0)))
            if kind == "door":
                sign = (-1 if t.get("brushAxisFixup") else 1) * (-1 if t.get("reverseDirection") else 1)
                e["spawnAngle"] = float(t.get("spawnAngle", 0)) * sign
                e["openAngle"] = float(t.get("maxAngle", 90)) * sign * (-1 if t.get("directions") == 2 else 1)
                e["speed"] = max(1., float(t.get("speed", 120)))
                e["axis"] = xyz(t.get("axis", e["axis"]))
            elif kind == "linear":
                e["moveDir"] = xyz(t["moveDir"])
                e["distance"] = float(t.get("moveDistance", 0))
                e["startPos"] = float(t.get("startPos", 0))
                e["lip"] = float(t.get("lip", 0))
                e["speed"] = float(t.get("speed", 0))
                e["locked"] = bool(t.get("startLocked", False))
                e["worldToLocal"] = bool(t.get("multiplyMoveDirectionWithTransformWorldToLocalMatrix", False))
            elif kind in ("trigger", "level", "teleport"):
                # A compound trigger can place its colliders on child objects.
                descendants = [j for j, path in enumerate(paths) if path.startswith(paths[i] + "/")]
                for j in [i, *descendants]:
                    for c in components[ordered[j]]:
                        if c.type.name not in ("BoxCollider", "MeshCollider", "SphereCollider", "CapsuleCollider"):
                            continue
                        col = c.read()
                        if not getattr(col, "m_Enabled", True) or not getattr(col, "m_IsTrigger", False):
                            continue
                        if c.type.name == "MeshCollider":
                            try:
                                bounds = col.m_Mesh.deref().read().m_LocalAABB
                                center = {k: float(getattr(bounds.m_Center, k)) for k in "xyz"}
                                size = {k: 2 * float(getattr(bounds.m_Extent, k)) for k in "xyz"}
                            except Exception:
                                continue
                        else:
                            center = {k: float(getattr(col.m_Center, k)) for k in "xyz"}
                            if c.type.name == "BoxCollider":
                                size = {k: float(getattr(col.m_Size, k)) for k in "xyz"}
                            else:
                                r = float(col.m_Radius)
                                size = {k: r * 2 for k in "xyz"}
                                if c.type.name == "CapsuleCollider":
                                    size["xyz"[col.m_Direction]] = float(col.m_Height)
                        relative = paths[j][len(paths[i]) + 1:] if j != i else ""
                        e["shapes"].append(dict(path=relative, center=center, size=size))
            if kind == "level":
                e["destination"] = str(t.get("destination", ""))
            if kind == "teleport":
                e["target"] = resolve_ref(t.get("targetObj", {}))
                e["orientationTarget"] = resolve_ref(t.get("orientationObj", {}))
                e["useOrientation"] = bool(t.get("useOrientationAngles", False))
            if kind == "train":
                e["target"] = resolve_ref(t.get("firstTargetObject", {}))
                e["speed"] = float(t.get("maxSpeed", 0))
                e["initialSpeed"] = float(t.get("initialSpeed", 0))
                e["velocityType"] = int(t.get("velocityType", 0))
            elif kind == "path":
                e["target"] = resolve_ref(t.get("nextPathTrack", {}))
                e["speed"] = float(t.get("newSpeed", 0))
            if kind == "scene":
                for event in t.get("choreoEvents", []):
                    ref = event.get("Clip", {})
                    try:
                        from UnityPy.classes import PPtr
                        ptr = PPtr(m_FileID=ref["m_FileID"], m_PathID=ref["m_PathID"], assetsfile=o.assets_file)
                        name = ptr.deref_parse_as_object().m_Name
                        if name.startswith("narration."):
                            e["cues"].append(name[len("narration."):])
                    except Exception:
                        pass
            elif kind == "portal":
                ref = t.get("linkedPortal", {})
                target = objs.get(ref.get("m_PathID")) if ref.get("m_FileID") == 0 else None
                try:
                    target_go = target.parse_monobehaviour_head().m_GameObject.m_PathID
                    e["target"] = index.get(target_go, -1)
                except Exception:
                    pass
                if e["target"] == i:
                    e["target"] = -1
            if i in by_go:
                # Multiple scene components can share one GameObject. Keep
                # separate logic IDs while retaining the same transform path.
                e["node"] = next_node
                next_node += 1
            else:
                by_go[i] = e
            trees[e["node"]] = t
            entities.append(e)

    names = defaultdict(list)
    for node, entity in by_go.items():
        names[entity["name"].casefold()].append(node)
    for e in entities:
        i = e["node"]
        for c in trees[i].get("expandedConnections", []):
            ref = c.get("recipientObject", {})
            target = index.get(ref.get("m_PathID"), -1) if ref.get("m_FileID") == 0 else -1
            recipient = str(c.get("recipient") or "").casefold()
            if recipient == "!self":
                targets = [i]
            elif target in by_go:
                targets = [target]
            elif recipient and not recipient.startswith("!"):
                # Source-style connections often store only a recipient name.
                # Wildcards address every matching door or brush in a group.
                if "*" in recipient or "?" in recipient:
                    targets = [node for name, nodes_for_name in names.items()
                               if fnmatchcase(name, recipient) for node in nodes_for_name]
                else:
                    targets = names.get(recipient, [])
            else:
                targets = []
            for target in targets:
                e["links"].append(dict(output=int(c.get("output", 0)), input=int(c.get("input", 0)),
                                       target=target, delay=max(0., float(c.get("delay", 0))),
                                       once=bool(c.get("onceOnly", False)), parameter=str(c.get("parameter", ""))))
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(dict(entities=entities), ensure_ascii=False, indent=2), encoding="utf8")
    print("Entities", Counter(e["kind"] for e in entities))
    print("Links", sum(len(e["links"]) for e in entities), "errors", errors)
    print("Auto relays", [(e["node"], e["name"]) for e in entities if e["kind"] == "relay" and e["auto"]])
    print("Portals", [(e["name"], by_go.get(e["target"], {}).get("name", "unavailable")) for e in entities if e["kind"] == "portal"])


if __name__ == "__main__":
    main()
