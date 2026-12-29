"""Convert the locally obtained 2013 Stanley OBJ into the Quest avatar format.

The OBJ has no skeleton. Transfer skin weights from the matching local
stanley_ref mesh in the user's game data after verifying vertex alignment.
No game assets are stored in Git.
"""
import argparse
import json
import struct
from pathlib import Path

import numpy as np
import UnityPy


def canonical(v):
    return np.asarray([v[0], v[2], -v[1]], dtype=float)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--obj", type=Path, required=True)
    parser.add_argument("--reference-data", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    env = UnityPy.load(str(args.reference_data / "sharedassets2.assets"))
    objects = {o.path_id: o for o in env.objects}
    mesh, renderer = objects[420].read(), objects[1256].read()
    assert renderer.m_Mesh.m_PathID == 420 and len(renderer.m_Bones) == 41
    from UnityPy.helpers.MeshHelper import MeshHandler
    handler = MeshHandler(mesh)
    handler.process()
    bind = np.array([[[getattr(m, f"e{i}{j}") for j in range(4)]
                      for i in range(4)] for m in mesh.m_BindPose])
    source_bones = [np.linalg.inv(b)[:3, 3] for b in bind]
    scale = 1.75 / (max(v[2] for v in handler.m_Vertices) - min(v[2] for v in handler.m_Vertices))
    origin = canonical(source_bones[0])
    rest = np.array([(canonical(p) - origin) * scale for p in source_bones])
    reference = np.array([(canonical(v) - origin) * scale for v in handler.m_Vertices])
    normals = np.array([canonical(v) for v in handler.m_Normals])
    ref_uv = np.asarray(handler.m_UV0)
    weights = np.asarray(handler.m_BoneWeights)
    indices = np.asarray(handler.m_BoneIndices)
    names = [b.deref().read().m_GameObject.deref().read().m_Name for b in renderer.m_Bones]

    positions, texcoords, faces = [], [], []
    material = None
    for line in args.obj.read_text(encoding="utf-8-sig").splitlines():
        parts = line.split()
        if not parts:
            continue
        if parts[0] == "v":
            positions.append(list(map(float, parts[1:4])))
        elif parts[0] == "vt":
            texcoords.append(list(map(float, parts[1:3])))
        elif parts[0] == "usemtl":
            material = parts[1]
        elif parts[0] == "f":
            corners = [tuple(int(x) - 1 for x in c.split("/")[:2]) for c in parts[1:]]
            if material not in ("hostage_sheet", "aman0003-head-d"):
                raise ValueError(f"Unexpected material {material}")
            for j in range(1, len(corners) - 1):
                faces.append((material, [corners[0], corners[j + 1], corners[j]]))
    positions, texcoords = np.array(positions), np.array(texcoords)
    # OBJ is Y-up and mirrored relative to Unity. Fit its translation to the
    # reference pelvis frame. Refuse a mismatched mesh instead of guessing.
    obj_scale = 1.75 / np.ptp(positions[:, 1])
    positions = positions * [-1, 1, 1] * obj_scale
    shift = (reference.min(0) + reference.max(0) - positions.min(0) - positions.max(0)) / 2
    for _ in range(8):
        nearest = []
        for chunk in np.array_split(positions + shift, 20):
            d = ((chunk[:, None, :] - reference[None, :, :]) ** 2).sum(2)
            nearest.extend(d.argmin(1))
        shift += np.median(reference[nearest] - (positions + shift), axis=0)
    positions += shift

    # Use position and wrapped UV to distinguish vertices along texture seams.
    keys, lookup, triangles = [], {}, {"hostage_sheet": [], "aman0003-head-d": []}
    for mat, corners in faces:
        tri = []
        for vi, ti in corners:
            key = (vi, ti)
            if key not in lookup:
                lookup[key] = len(keys)
                keys.append(key)
            tri.append(lookup[key])
        triangles[mat].append(tri)
    mapped = []
    for vi, ti in keys:
        d = ((reference - positions[vi]) ** 2).sum(1)
        candidates = np.flatnonzero(d < 1e-9)
        if not len(candidates):
            raise ValueError(f"Unmatched vertex {vi}: {d.min() ** .5:.6f} m")
        uv_distance = ((ref_uv[candidates] - texcoords[ti] + .5) % 1 - .5) ** 2
        mapped.append(candidates[uv_distance.sum(1).argmin()])
    mapped = np.array(mapped)
    errors = np.linalg.norm(reference[mapped] - positions[[v for v, _ in keys]], axis=1)
    if errors.max() > .00004:
        raise ValueError(f"Reference mesh mismatch, max error {errors.max()}")

    metadata = {"bones": [{"name": n, "position": dict(zip("xyz", map(float, p)))}
                          for n, p in zip(names, rest)], "source": "Stanley 2013 OBJ", "height": 1.75}
    (args.output / "StanleyRig.json").write_text(json.dumps(metadata, separators=(",", ":")), encoding="utf-8")
    with (args.output / "StanleyMesh.bytes").open("wb") as stream:
        stream.write(b"STAV")
        stream.write(struct.pack("<II", len(keys), 2))
        for (vi, ti), ri in zip(keys, mapped):
            w = weights[ri].astype(float)
            w = w / w.sum() if w.sum() > 0 else np.array([1, 0, 0, 0])
            stream.write(struct.pack("<8f4f4i", *positions[vi], *normals[ri], *texcoords[ti], *w, *indices[ri]))
        for mat in ("hostage_sheet", "aman0003-head-d"):
            full = [i for tri in triangles[mat] for i in tri]
            first = []
            for tri in triangles[mat]:
                head_weight = sum(sum(w for w, b in zip(weights[mapped[v]], indices[mapped[v]])
                                      if b in (5, 6)) for v in tri) / 3
                if head_weight < .35:
                    first.extend(tri)
            for seq in (full, first):
                stream.write(struct.pack("<I", len(seq)))
                stream.write(struct.pack("<" + "I" * len(seq), *seq))
    for src, dst in (("hostage_sheet.png", "Body.png"), ("aman0003-head-d.png", "Face.png"),
                     ("stanley_n.png", "BodyNormal.png")):
        import shutil
        shutil.copyfile(args.obj.parent / src, args.output / dst)
    print(f"Exported {len(keys)} vertices, {sum(map(len, triangles.values()))} triangles, "
          f"max skin transfer error {errors.max():.8f} m")


if __name__ == "__main__":
    main()
