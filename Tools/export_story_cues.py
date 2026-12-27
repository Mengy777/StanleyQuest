"""Export local scene trigger links without copying game code or audio into Git.

Requires UnityPy and TypeTreeGeneratorAPI. Point --unity-data at the Editor/Data
folder of the installed Unity editor. Output belongs beside the local map.json.
"""
import argparse
import json
from pathlib import Path
from collections import Counter
import UnityPy
from UnityPy.helpers.TypeTreeGenerator import TypeTreeGenerator


def vec(v):
    return {k: float(getattr(v, k)) for k in "xyz"}


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--data", type=Path, required=True)
    p.add_argument("--unity-data", type=Path, required=True)
    p.add_argument("--map", type=Path, required=True)
    p.add_argument("--output", type=Path, required=True)
    p.add_argument("--report", type=Path, help="Optional local list of scene names and narration IDs")
    args = p.parse_args()
    mono = args.unity_data / "MonoBleedingEdge/lib/mono/4.5"
    gen = TypeTreeGenerator("2019.4.33f1")
    for f in [mono/"mscorlib.dll", mono/"System.dll", mono/"System.Core.dll",
              mono/"Facades/netstandard.dll", *(args.unity_data/"Managed/UnityEngine").glob("*.dll")]:
        gen.load_dll(f.read_bytes())
    gen.load_local_dll_folder(str(args.data/"Managed"))
    env = UnityPy.load(str(args.data/"level3"))
    env.typetree_generator = gen
    objects = {o.path_id: o for o in env.objects}
    transforms, games = {}, {}
    for o in env.objects:
        if o.type.name in ("Transform", "RectTransform"):
            transforms[o.path_id] = o.read()
        elif o.type.name == "GameObject":
            games[o.path_id] = o.read()
    script_names = {}
    def script_name(o):
        if o.type.name != "MonoBehaviour":
            return ""
        try:
            head = o.parse_monobehaviour_head()
            ptr = head.m_Script
            key = (ptr.m_FileID, ptr.m_PathID)
            if key not in script_names:
                script_names[key] = ptr.deref_parse_as_object().m_ClassName
            return script_names[key]
        except Exception:
            return ""
    def parts(go):
        for pair in go.m_Component:
            ptr = getattr(pair, "component", pair)
            if ptr.m_FileID == 0 and ptr.m_PathID in objects:
                yield objects[ptr.m_PathID]

    map_nodes = json.loads(args.map.read_text(encoding="utf8"))["nodes"]
    roots = {}
    for tid, t in transforms.items():
        if not t.m_Father.m_PathID:
            roots.setdefault(games[t.m_GameObject.m_PathID].m_Name, []).append(tid)
    root_names = [n["name"] for n in map_nodes if n["parent"] == -1]
    ordered = []
    def visit(tid, parent):
        t = transforms[tid]; go = games[t.m_GameObject.m_PathID]
        if not go.m_IsActive:
            return
        i = len(ordered)
        if i >= len(map_nodes) or map_nodes[i]["name"] != go.m_Name or map_nodes[i]["parent"] != parent:
            raise ValueError(f"Map and source differ at node {i}: {go.m_Name}")
        ordered.append(t.m_GameObject.m_PathID)
        for child in t.m_Children:
            if child.m_FileID == 0 and child.m_PathID in transforms:
                visit(child.m_PathID, i)
    for name in root_names:
        candidates = roots.get(name, [])
        if len(candidates) != 1:
            raise ValueError(f"Ambiguous root {name}")
        visit(candidates[0], -1)
    if len(ordered) != len(map_nodes):
        raise ValueError("Map and source have different node counts")
    child_counts, paths = {}, []
    for i, n in enumerate(map_nodes):
        parent = n["parent"]
        sibling = child_counts.get(parent, 0)
        child_counts[parent] = sibling + 1
        paths.append((paths[parent] + "/" if parent >= 0 else "") + str(sibling))

    clip_cache = {}
    def clip_name(ptr):
        key = (ptr.m_FileID, ptr.m_PathID)
        if key not in clip_cache:
            try:
                clip_cache[key] = ptr.deref_parse_as_object().m_Name
            except Exception:
                clip_cache[key] = ""
        return clip_cache[key]
    scenes, scene_report = {}, []
    for gid in ordered:
        for o in parts(games[gid]):
            if script_name(o) == "ChoreographedScene":
                try:
                    tree = o.read_typetree(check_read=False)
                    clips = []
                    for event in tree.get("choreoEvents", []):
                        ref = event.get("Clip", {})
                        fid, pid = ref.get("m_FileID", 0), ref.get("m_PathID", 0)
                        if fid and pid:
                            from UnityPy.classes import PPtr
                            ptr = PPtr(m_FileID=fid, m_PathID=pid, assetsfile=o.assets_file)
                            name = clip_name(ptr)
                            if name.startswith("narration."):
                                clips.append(name[len("narration."):])
                    if clips:
                        scenes[gid] = clips
                        scene_report.append(dict(name=games[gid].m_Name, clips=clips))
                except Exception:
                    pass

    entries = []
    for i, gid in enumerate(ordered):
        components = list(parts(games[gid]))
        triggers = [o for o in components if script_name(o) == "TriggerMultiple"]
        if not triggers:
            continue
        shapes = []
        for o in components:
            if o.type.name not in ("BoxCollider", "MeshCollider", "SphereCollider", "CapsuleCollider"):
                continue
            c = o.read()
            if not c.m_IsTrigger or not c.m_Enabled:
                continue
            if o.type.name == "BoxCollider":
                shapes.append((vec(c.m_Center), vec(c.m_Size)))
            elif o.type.name == "MeshCollider":
                try:
                    b = c.m_Mesh.deref().read().m_LocalAABB
                    shapes.append((vec(b.m_Center), {k: 2*v for k, v in vec(b.m_Extent).items()}))
                except Exception:
                    pass
        if not shapes:
            continue
        for o in triggers:
            try:
                tree = o.read_typetree(check_read=False)
                for connection in tree.get("expandedConnections", []):
                    target = connection.get("recipientObject", {})
                    gid_target = target.get("m_PathID", 0) if target.get("m_FileID", 0) == 0 else 0
                    if gid_target not in scenes:
                        continue
                    # A connection can stop a scene instead of starting it.
                    # Resolve the serialized input so Kill/Enable do not play dialogue.
                    input_ref = connection.get("nestInput", {})
                    input_obj = objects.get(input_ref.get("m_PathID", 0)) if input_ref.get("m_FileID", 0) == 0 else None
                    if input_obj is None:
                        continue
                    input_tree = input_obj.read_typetree(check_read=False)
                    calls = input_tree.get("_event", {}).get("m_PersistentCalls", {}).get("m_Calls", [])
                    actions = {call.get("m_TargetAssemblyTypeName") for call in calls}
                    action = "start" if "Input_Start" in actions else "kill" if "Input_Kill" in actions else None
                    if action is None:
                        continue
                    for cue in scenes[gid_target]:
                        for center, size in shapes:
                            entries.append(dict(nodeIndex=i, path=paths[i], name=map_nodes[i]["name"],
                                                cue=cue, action=action, center=center, size=size,
                                                delay=max(0., float(connection.get("delay", 0))),
                                                once=bool(tree.get("onceOnly", 0))))
            except Exception as exc:
                print("Trigger skipped", i, type(exc).__name__, flush=True)
    if not entries:
        raise ValueError("No direct narration start triggers found")
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps({"entries": entries}, ensure_ascii=False, indent=2), encoding="utf8")
    if args.report:
        args.report.parent.mkdir(parents=True, exist_ok=True)
        args.report.write_text(json.dumps(scene_report, ensure_ascii=False, indent=2), encoding="utf8")
    print("Narration triggers", len(entries), "unique clips", len({e["cue"] for e in entries}),
          Counter(e["cue"] for e in entries).most_common(12))


if __name__ == "__main__":
    main()
