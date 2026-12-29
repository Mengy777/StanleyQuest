"""Refine a remeshed Stanley avatar without changing its rig or UV layout.

Run after remaster_stanley.py. The input is the remastered STAV mesh.
Face tessellation and shallow anatomical surface adjustments are kept separate
from the source mesh so the process can be repeated from a fresh export.
"""
import argparse
import math
import struct
from pathlib import Path
import numpy as np


def unit(v):
    return v / max(float(np.linalg.norm(v)), 1e-10)


def refine(source, destination):
    with source.open('rb') as f:
        if f.read(4) != b'STAV':
            raise ValueError('Expected STAV')
        count, submeshes = struct.unpack('<II', f.read(8))
        vertices = []
        for _ in range(count):
            a = struct.unpack('<8f4f4i', f.read(64))
            weights = {}
            for w, bone in zip(a[8:12], a[12:16]):
                if w > 0:
                    weights[bone] = weights.get(bone, 0) + w
            vertices.append([np.array(a[:3]), np.array(a[3:6]), np.array(a[6:8]), weights])
        groups = []
        for _ in range(submeshes):
            pair = []
            for _ in range(2):
                n, = struct.unpack('<I', f.read(4))
                pair.append(np.frombuffer(f.read(n*4), dtype='<u4').reshape(-1, 3).tolist())
            groups.append(pair)
    if submeshes != 2:
        raise ValueError('Expected body and face materials')
    edges = {}

    def midpoint(a, b):
        key = tuple(sorted((a, b)))
        if key in edges:
            return edges[key]
        pa, na, ua, wa = vertices[a]
        pb, nb, ub, wb = vertices[b]
        weights = {}
        for w in (wa, wb):
            for bone, value in w.items():
                weights[bone] = weights.get(bone, 0) + value * .5
        weights = dict(sorted(weights.items(), key=lambda item: -item[1])[:4])
        total = sum(weights.values())
        weights = {bone: w/total for bone, w in weights.items()}
        edges[key] = len(vertices)
        vertices.append([(pa+pb)*.5, unit(na+nb), (ua+ub)*.5, weights])
        return edges[key]

    def split(triangles):
        out = []
        for a, b, c in triangles:
            ab, bc, ca = midpoint(a,b), midpoint(b,c), midpoint(c,a)
            out.extend(((a,ab,ca), (ab,b,bc), (ca,bc,c), (ab,bc,ca)))
        return out

    groups[1] = [split(triangles) for triangles in groups[1]]
    face_ids = set(i for triangles in groups[1] for tri in triangles for i in tri)

    # Shallow sculpt layers in metres, restricted to the front of the face.
    # Paired brow ridges, eye sockets, cheekbones, lips and chin follow the
    # source head's landmarks. Numerical derivatives update the surface normals.
    def gaussian(x, y, cx, cy, sx, sy):
        return math.exp(-((x-cx)/sx)**2 - ((y-cy)/sy)**2)

    def sculpt(x, y):
        g = lambda cx, cy, sx, sy: gaussian(x, y, cx, cy, sx, sy)
        result = .0018*g(0,.680,.012,.032) + .0010*g(0,.604,.026,.013)
        result += .0010*g(0,.630,.022,.004) + .0008*g(0,.622,.020,.004)
        result -= .0008*g(0,.626,.021,.0028)
        for side in (-1, 1):
            result += .0018*g(side*.033,.679,.020,.014)
            result -= .0015*g(side*.030,.708,.018,.009)
            result += .0017*g(side*.030,.724,.022,.006)
        return result

    for i in face_ids:
        p, n, uv, w = vertices[i]
        x, y, z = p
        if y < .585 or y > .77 or z < .035:
            continue
        front = min(1., max(0., (z-.035)/.035))
        eps = .0001
        d = sculpt(x,y)
        dx = (sculpt(x+eps,y)-sculpt(x-eps,y))/(2*eps)
        dy = (sculpt(x,y+eps)-sculpt(x,y-eps))/(2*eps)
        vertices[i][0] = p + np.array([0,0,d*front])
        vertices[i][1] = unit(n + np.array([-dx*n[2]*front,-dy*n[2]*front,0]))

    if len(vertices) > 65535:
        raise ValueError('Mesh exceeds the mobile 16-bit index limit')
    with destination.open('wb') as f:
        f.write(b'STAV' + struct.pack('<II', len(vertices), submeshes))
        for p,n,uv,w in vertices:
            items = sorted(w.items(), key=lambda item: -item[1])[:4]
            items += [(0,0)]*(4-len(items))
            f.write(struct.pack('<8f4f4i', *p,*n,*uv,*(v for b,v in items),*(b for b,v in items)))
        for pair in groups:
            for triangles in pair:
                indices = [i for tri in triangles for i in tri]
                f.write(struct.pack('<I',len(indices)))
                f.write(struct.pack('<'+'I'*len(indices),*indices))
    print('Refined avatar:',len(vertices),'vertices,',len(groups[1][0]),'face triangles')


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--input', type=Path, required=True)
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args()
    if args.input.resolve() == args.output.resolve():
        parser.error('Use a separate output path')
    refine(args.input, args.output)
