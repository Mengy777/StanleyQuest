"""Export selected local Map 1 geometry. No audio or game scripts are exported."""
import argparse
import array
import json
from pathlib import Path
import re
import struct
import sys
from collections import Counter

import UnityPy
from UnityPy.helpers.MeshHelper import MeshHandler

STORY_CUES = {"zaxisnar13": "office_intro", "officeAsidetrigger": "office_missing_orders"}


def vector(v, keys="xyz"):
    return {k: float(getattr(v, k)) for k in keys}


def pointer_key(obj):
    return (obj.assets_file.name, obj.path_id)


def write_array(stream, kind, values):
    data = array.array(kind, values)
    if sys.byteorder != "little":
        data.byteswap()
    data.tofile(stream)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--data", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--areas", nargs="+", type=int, default=[1, 2],
                        help="Map 1 area numbers to export, in traversal order")
    parser.add_argument("--root-names", nargs="*", default=[],
                        help="Additional exact root names, for areas sharing a number")
    parser.add_argument("--menu-pc", action="store_true", help="Export the original PC menu office background")
    parser.add_argument("--level", type=int, default=3, help="Local Unity level file number")
    parser.add_argument("--all-roots", action="store_true", help="Export all active roots of the selected level")
    parser.add_argument("--texture-size", type=int, default=2048, help="Maximum exported texture dimension")
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    textures = args.output / "Textures"
    textures.mkdir(exist_ok=True)
    lightmap_dir = args.output / "Lightmaps"
    lightmap_dir.mkdir(exist_ok=True)
    if args.menu_pc and args.all_roots:
        parser.error("--menu-pc and --all-roots cannot be combined")
    env = UnityPy.load(str(args.data / ("level2" if args.menu_pc else f"level{args.level}")))
    readers = {o.path_id: o for o in env.objects}
    transforms, objects = {}, {}
    for obj in env.objects:
        if obj.type.name in ("Transform", "RectTransform"):
            transforms[obj.path_id] = obj.read()
        elif obj.type.name == "GameObject":
            objects[obj.path_id] = obj.read()

    mesh_ids, material_ids, texture_ids = {}, {}, {}
    meshes, materials, nodes = [], [], []
    lightmaps, lightmap_ids = [], {}
    scene_lightmaps = next((o.read().m_Lightmaps for o in env.objects
                           if o.type.name == "LightmapSettings"), [])
    warnings = Counter()

    with (args.output / "meshes.bytes").open("wb") as stream:
        def builtin_mesh(path_id):
            key = ("builtin", path_id)
            if key in mesh_ids:
                return mesh_ids[key]
            # Each face uses an outward normal and two perpendicular axes.
            faces = [((0, 0, -1), (1, 0, 0), (0, -1, 0))]
            if path_id == 10209:  # Unity's 10 x 10 plane
                faces = [((0, 1, 0), (10, 0, 0), (0, 0, -10))]
            if path_id == 10202:
                faces += [((0, 0, 1), (1, 0, 0), (0, 1, 0)),
                          ((1, 0, 0), (0, 0, -1), (0, 1, 0)),
                          ((-1, 0, 0), (0, 0, 1), (0, 1, 0)),
                          ((0, 1, 0), (1, 0, 0), (0, 0, -1)),
                          ((0, -1, 0), (1, 0, 0), (0, 0, 1))]
            vertices, normals, uvs, indices = [], [], [], []
            for normal, right, up in faces:
                start = len(vertices)
                center = [n * 0.5 if path_id == 10202 else 0 for n in normal]
                for u, v in ((0, 0), (1, 0), (1, 1), (0, 1)):
                    vertices.append([center[i] + (u - 0.5) * right[i] + (v - 0.5) * up[i] for i in range(3)])
                    normals.append(normal)
                    uvs.append((u, v))
                indices.extend(start + i for i in (0, 1, 2, 0, 2, 3))
            offset = stream.tell()
            for value in vertices + normals + uvs:
                write_array(stream, "f", value)
            stream.write(struct.pack("<I", len(indices)))
            write_array(stream, "I", indices)
            index = len(meshes)
            meshes.append(dict(offset=offset, vertexCount=len(vertices),
                               subMeshCount=1, normals=True, uv=True))
            mesh_ids[key] = index
            return index

        def mesh_id(ptr):
            if not ptr or not ptr.m_PathID:
                return -1
            if ptr.m_FileID and ptr.m_PathID in (10202, 10209, 10210):
                external = ptr.assetsfile.externals[ptr.m_FileID - 1]
                if "unity default resources" in external.path.lower():
                    return builtin_mesh(ptr.m_PathID)
            try:
                reader = ptr.deref()
                key = pointer_key(reader)
                if key in mesh_ids:
                    return mesh_ids[key]
                mesh = reader.read()
                handler = MeshHandler(mesh)
                handler.process()
                vertices = handler.m_Vertices or []
                normals = handler.m_Normals or []
                uvs = handler.m_UV0 or []
                uv2 = handler.m_UV1 or []
                triangles = handler.get_triangles()
                if not vertices or not any(triangles):
                    mesh_ids[key] = -1
                    return -1
                valid = []
                for sub, tris in zip(mesh.m_SubMeshes, triangles):
                    indices = [i + sub.baseVertex for tri in tris for i in tri]
                    if any(i < 0 or i >= len(vertices) for i in indices):
                        raise ValueError("Invalid mesh indices")
                    valid.append(indices)
                offset = stream.tell()
                for v in vertices:
                    write_array(stream, "f", v[:3])
                has_normals = len(normals) == len(vertices)
                has_uv = len(uvs) == len(vertices)
                if has_normals:
                    for n in normals:
                        write_array(stream, "f", n[:3])
                if has_uv:
                    for uv in uvs:
                        write_array(stream, "f", uv[:2])
                has_uv2 = len(uv2) == len(vertices)
                if has_uv2:
                    for uv in uv2:
                        write_array(stream, "f", uv[:2])
                for indices in valid:
                    stream.write(struct.pack("<I", len(indices)))
                    write_array(stream, "I", indices)
                index = len(meshes)
                meshes.append(dict(offset=offset, vertexCount=len(vertices),
                                   subMeshCount=len(valid), normals=has_normals, uv=has_uv, uv2=has_uv2))
                mesh_ids[key] = index
                return index
            except Exception as exc:
                warnings["mesh: " + type(exc).__name__] += 1
                return -1

        def texture_id(ptr):
            if not ptr or not ptr.m_PathID:
                return ""
            try:
                reader = ptr.deref()
                key = pointer_key(reader)
                if key in texture_ids:
                    return texture_ids[key]
                image = reader.read().image
                if image is None:
                    return ""
                image.thumbnail((args.texture_size, args.texture_size))
                name = "texture_%04d.png" % len(texture_ids)
                image.save(textures / name)
                texture_ids[key] = name
                return name
            except Exception as exc:
                warnings["texture: " + type(exc).__name__] += 1
                return ""

        def lightmap_id(source_index):
            if source_index in lightmap_ids:
                return lightmap_ids[source_index]
            if not 0 <= source_index < len(scene_lightmaps):
                return -1
            try:
                image = scene_lightmaps[source_index].m_Lightmap.deref().read().image
                if image is None:
                    return -1
                name = "lightmap_%03d.png" % source_index
                image.save(lightmap_dir / name)
                index = len(lightmaps)
                lightmaps.append(name)
                lightmap_ids[source_index] = index
                return index
            except Exception as exc:
                warnings["lightmap: " + type(exc).__name__] += 1
                lightmap_ids[source_index] = -1
                return -1

        def material_id(ptr):
            if not ptr or not ptr.m_PathID:
                return -1
            try:
                reader = ptr.deref()
                key = pointer_key(reader)
                if key in material_ids:
                    return material_ids[key]
                mat = reader.read()
                props = mat.m_SavedProperties
                colors = dict(props.m_Colors or [])
                texs = dict(props.m_TexEnvs or [])
                floats = dict(props.m_Floats or [])
                color = colors.get("_Color") or colors.get("_BaseColor")
                rgba = [float(getattr(color, c)) for c in "rgba"] if color else [1, 1, 1, 1]
                tex = texs.get("_MainTex") or texs.get("_BaseMap")
                image = texture_id(tex.m_Texture) if tex else ""
                scale = vector(tex.m_Scale, "xy") if tex else dict(x=1, y=1)
                offset = vector(tex.m_Offset, "xy") if tex else dict(x=0, y=0)
                index = len(materials)
                materials.append(dict(name=mat.m_Name, color=dict(zip("rgba", rgba)),
                                      texture=image, scale=scale, offset=offset,
                                      mode=int(floats.get("_Mode", 0)),
                                      cutoff=float(floats.get("_Cutoff", 0.5))))
                material_ids[key] = index
                return index
            except Exception as exc:
                warnings["material: " + type(exc).__name__] += 1
                return -1

        def visit(transform_id, parent, force_active=False):
            t = transforms[transform_id]
            go = objects[t.m_GameObject.m_PathID]
            if not go.m_IsActive and not force_active:
                return
            index = len(nodes)
            q = t.m_LocalRotation
            node = dict(name=go.m_Name, parent=parent,
                        position=vector(t.m_LocalPosition),
                        rotation=vector(q, "xyzw"), scale=vector(t.m_LocalScale),
                        mesh=-1, materials=[], colliders=[], light=None, door=False,
                        storyCue="", cueCenter=dict(x=0, y=0, z=0), cueSize=dict(x=0, y=0, z=0),
                        lightmap=-1, lightmapST=dict(x=1, y=1, z=0, w=0))
            nodes.append(node)
            components = []
            for pair in go.m_Component:
                ptr = getattr(pair, "component", pair)
                if ptr.m_FileID == 0 and ptr.m_PathID in readers:
                    components.append(readers[ptr.m_PathID])
            filters = [o for o in components if o.type.name == "MeshFilter"]
            renderers = [o for o in components if o.type.name == "MeshRenderer"]
            if filters and renderers:
                renderer = renderers[0].read()
                if renderer.m_Enabled:
                    node["mesh"] = mesh_id(filters[0].read().m_Mesh)
                    node["materials"] = [material_id(p) for p in renderer.m_Materials]
                    if node["mesh"] >= 0 and meshes[node["mesh"]].get("uv2"):
                        node["lightmap"] = lightmap_id(renderer.m_LightmapIndex)
                        node["lightmapST"] = vector(renderer.m_LightmapTilingOffset, "xyzw")
            for component in components:
                kind = component.type.name
                if kind not in ("BoxCollider", "SphereCollider", "CapsuleCollider", "MeshCollider", "Light"):
                    continue
                c = component.read()
                if not getattr(c, "m_Enabled", True):
                    continue
                if kind == "Light":
                    node["light"] = dict(type=int(c.m_Type), color=dict(
                        r=c.m_Color.r, g=c.m_Color.g, b=c.m_Color.b, a=c.m_Color.a),
                        intensity=float(c.m_Intensity), range=float(c.m_Range),
                        spotAngle=float(c.m_SpotAngle))
                    continue
                if getattr(c, "m_IsTrigger", False):
                    if go.m_Name in STORY_CUES:
                        if kind == "BoxCollider":
                            center, size = vector(c.m_Center), vector(c.m_Size)
                        elif kind == "MeshCollider":
                            bounds = c.m_Mesh.deref().read().m_LocalAABB
                            center = vector(bounds.m_Center)
                            size = {k: 2 * v for k, v in vector(bounds.m_Extent).items()}
                        else:
                            continue
                        node.update(storyCue=STORY_CUES[go.m_Name], cueCenter=center, cueSize=size)
                    continue
                collider = dict(kind=kind, mesh=-1, center=dict(x=0, y=0, z=0),
                                size=dict(x=1, y=1, z=1), radius=0.5, height=2, direction=1)
                if kind == "MeshCollider":
                    collider["mesh"] = mesh_id(c.m_Mesh)
                    if collider["mesh"] < 0:
                        continue
                else:
                    collider["center"] = vector(c.m_Center)
                    if kind == "BoxCollider":
                        collider["size"] = vector(c.m_Size)
                    else:
                        collider["radius"] = float(c.m_Radius)
                    if kind == "CapsuleCollider":
                        collider["height"] = float(c.m_Height)
                        collider["direction"] = int(c.m_Direction)
                node["colliders"].append(collider)
            door_name = go.m_Name.lower()
            hinged_name = (door_name in ("427door", "428door", "rotating_door", "officeldoor1b", "officeldoor2")
                           or bool(re.fullmatch(r"rotating_door \(\d+\)", door_name)))
            node["door"] = (node["mesh"] >= 0 and
                            any(c["kind"] == "BoxCollider" for c in node["colliders"]) and
                            hinged_name)
            for child in t.m_Children:
                if child.m_FileID == 0 and child.m_PathID in transforms:
                    visit(child.m_PathID, index)

        if args.all_roots:
            roots = [(objects[t.m_GameObject.m_PathID].m_Name, tid) for tid, t in transforms.items()
                     if not t.m_Father.m_PathID and objects[t.m_GameObject.m_PathID].m_IsActive]
            for _, tid in sorted(roots):
                visit(tid, -1)
        elif args.menu_pc:
            names = ("Menu_StanleysOffice_DYNAMIC", "Menu_StanleysOffice_STATIC")
            roots = {objects[t.m_GameObject.m_PathID].m_Name: tid for tid, t in transforms.items()
                     if objects[t.m_GameObject.m_PathID].m_Name in names}
            if set(roots) != set(names):
                raise RuntimeError("Original PC menu office groups were not found")
            for name in names:
                visit(roots[name], -1, force_active=True)
        else:
            roots = {}
            for tid, t in transforms.items():
                name = objects[t.m_GameObject.m_PathID].m_Name
                match = re.match(r"Area_(\d+)_", name)
                if match and int(match.group(1)) in args.areas and not t.m_Father.m_PathID:
                    area = int(match.group(1))
                    if area in roots:
                        raise RuntimeError(f"Ambiguous Map 1 area {area}")
                    roots[area] = tid
            if set(roots) != set(args.areas) or len(set(args.areas)) != len(args.areas):
                raise RuntimeError("Requested Map 1 areas were missing or duplicated")
            for area in args.areas:
                visit(roots[area], -1)
            for name in args.root_names:
                candidates = [tid for tid, t in transforms.items() if not t.m_Father.m_PathID
                              and objects[t.m_GameObject.m_PathID].m_Name == name]
                if len(candidates) != 1 or candidates[0] in roots.values():
                    raise ValueError(f"Missing, ambiguous or duplicate root: {name}")
                visit(candidates[0], -1)

    result = dict(nodes=nodes, meshes=meshes, materials=materials, lightmaps=lightmaps)
    (args.output / "map.json").write_text(json.dumps(result, ensure_ascii=False), encoding="utf-8")
    print("Nodes:", len(nodes), "meshes:", len(meshes), "materials:", len(materials),
          "textures:", len(texture_ids), "warnings:", dict(warnings))


if __name__ == "__main__":
    main()
