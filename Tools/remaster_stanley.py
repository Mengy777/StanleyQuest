"""Remesh and enhance the locally exported 2013 Stanley avatar.

Run export_stanley_2013.py into a fresh directory first. This adds two
Phong subdivision levels with interpolated skin weights and creates 4K
texture maps. Source game assets remain outside Git.
"""
import argparse
import math
import struct
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter


def unit(v):
    return v / max(float(np.linalg.norm(v)), 1e-10)


def remesh(folder, levels):
    raw = (folder / "StanleyMesh.bytes").read_bytes()
    if raw[:4] != b"STAV":
        raise ValueError("Not a Stanley avatar")
    count, subs = struct.unpack_from("<II", raw, 4)
    offset = 12
    verts = []
    for _ in range(count):
        data = struct.unpack_from("<8f4f4i", raw, offset)
        offset += struct.calcsize("<8f4f4i")
        weights = {}
        for w, b in zip(data[8:12], data[12:16]):
            if w > 0:
                weights[b] = weights.get(b, 0) + w
        verts.append([np.array(data[:3]), unit(np.array(data[3:6])),
                      np.array(data[6:8]), weights])
    groups = []
    for _ in range(subs):
        pair = []
        for _ in range(2):
            n, = struct.unpack_from("<I", raw, offset)
            offset += 4
            seq = struct.unpack_from("<" + "I" * n, raw, offset)
            offset += n * 4
            pair.append([tuple(seq[i:i+3]) for i in range(0, n, 3)])
        groups.append(pair)
    for _ in range(levels):
        cache = {}
        # Share geometric normals across UV seams for matching edge positions.
        normals = {}
        for pos, normal, _, _ in verts:
            key = tuple(np.round(pos, 6))
            normals[key] = normals.get(key, np.zeros(3)) + normal
        normals = {k: unit(n) for k, n in normals.items()}
        def midpoint(a, b):
            key = (min(a, b), max(a, b))
            if key in cache:
                return cache[key]
            pa, na, ua, wa = verts[a]
            pb, nb, ub, wb = verts[b]
            ga = normals[tuple(np.round(pa, 6))]
            gb = normals[tuple(np.round(pb, 6))]
            m = (pa + pb) * .5
            projected = ((m - np.dot(m-pa, ga)*ga) + (m - np.dot(m-pb, gb)*gb)) * .5
            pos = m * .35 + projected * .65
            weights = {}
            for source in (wa, wb):
                for bone, weight in source.items():
                    weights[bone] = weights.get(bone, 0) + weight * .5
            weights = dict(sorted(weights.items(), key=lambda item: -item[1])[:4])
            total = sum(weights.values())
            weights = {bone: w/total for bone, w in weights.items()}
            result = len(verts)
            verts.append([pos, unit(na+nb), (ua+ub)*.5, weights])
            cache[key] = result
            return result
        def split(tris):
            result = []
            for a, b, c in tris:
                ab, bc, ca = midpoint(a,b), midpoint(b,c), midpoint(c,a)
                result.extend(((a,ab,ca),(ab,b,bc),(ca,bc,c),(ab,bc,ca)))
            return result
        groups = [[split(tris) for tris in pair] for pair in groups]
    with (folder / "StanleyMesh.bytes").open("wb") as out:
        out.write(b"STAV" + struct.pack("<II", len(verts), subs))
        for pos, normal, uv, weights in verts:
            items = sorted(weights.items(), key=lambda item: -item[1])[:4]
            items += [(0, 0)] * (4-len(items))
            out.write(struct.pack("<8f4f4i", *pos, *normal, *uv,
                                  *(w for b,w in items), *(b for b,w in items)))
        for pair in groups:
            for tris in pair:
                seq = [i for tri in tris for i in tri]
                out.write(struct.pack("<I", len(seq)))
                out.write(struct.pack("<" + "I"*len(seq), *seq))
    print(f"Remeshed {len(verts)} vertices, {sum(len(p[0]) for p in groups)} triangles")


def pad_atlas(image, steps=8):
    # Extend the edge colors into the black atlas gutter before mipmapping.
    # This prevents black seams along the UV islands of the clothing.
    pixels = np.asarray(image.convert("RGB")).copy()
    valid = pixels.max(axis=2) > 18
    for _ in range(steps):
        previous = valid.copy()
        for dst, src in ((np.s_[1:, :], np.s_[:-1, :]), (np.s_[:-1, :], np.s_[1:, :]),
                         (np.s_[:, 1:], np.s_[:, :-1]), (np.s_[:, :-1], np.s_[:, 1:])):
            fill = ~valid[dst] & previous[src]
            pixels[dst][fill] = pixels[src][fill]
            valid[dst][fill] = True
    return Image.fromarray(pixels)


def textures(source, output, size):
    output.mkdir(parents=True, exist_ok=True)
    resampling = Image.Resampling.LANCZOS
    body = pad_atlas(Image.open(source/"hostage_sheet.png"))
    for src, dest in (("hostage_sheet.png", "Body.png"), ("aman0003-head-d.png", "Face.png")):
        image = (body if dest == "Body.png" else Image.open(source/src).convert("RGB")).resize((size,size), resampling)
        image = image.filter(ImageFilter.UnsharpMask(radius=2, percent=45, threshold=3))
        if dest == "Body.png":
            pixels = np.asarray(image).copy()
            x = np.arange(size)[None,:]
            for start in range(0,size,128):
                y = np.arange(start,min(start+128,size))[:,None]
                # Restrict weave to the light fabric islands of the source atlas.
                cloth = ((x < size*.46) & (y > size*.63)) | (
                    (x >= size*.46) & (x < size*.82) & (y > size*.74))
                block = pixels[start:start+len(y)]
                light = np.clip((block.astype(float).mean(2)-60)/100,0,1)
                weave = (np.cos(x*math.pi/2)*np.cos(y*math.pi/2))*2.5
                block[:] = np.clip(block.astype(float)+(cloth*light*weave)[:,:,None],0,255)
            image = Image.fromarray(pixels)
        image.save(output/dest, compress_level=4)
        print("Wrote", dest)
    # The supplied normal map is the face atlas.
    face = Image.open(source/"stanley_n.png").convert("RGB").resize((size,size),resampling)
    pix = np.asarray(face).copy()
    for start in range(0,size,128):
        block = pix[start:start+128]
        n = block.astype(np.float32)/127.5-1
        n /= np.maximum(np.linalg.norm(n,axis=2,keepdims=True),1e-6)
        block[:] = np.clip((n+1)*127.5,0,255).astype(np.uint8)
    Image.fromarray(pix).save(output/"FaceNormal.png",compress_level=4)
    del pix, face
    # Derive restrained fabric relief from the original diffuse atlas.
    gray = np.asarray(body.convert("L"),dtype=np.float32)/255
    dy, dx = np.gradient(gray)
    def resize_channel(channel):
        return np.asarray(Image.fromarray(channel.astype(np.float32),mode="F").resize((size,size),resampling))
    dx, dy = resize_channel(dx), resize_channel(dy)
    result = np.empty((size,size,3),dtype=np.uint8)
    x = np.arange(size)[None,:]
    for start in range(0,size,128):
        end = min(start+128,size)
        y = np.arange(start,end)[:,None]
        cloth = ((x<size*.46)&(y>size*.63)) | ((x>=size*.46)&(x<size*.82)&(y>size*.74))
        nx = -dx[start:end]*.55 + cloth*.035*np.sin(x*math.pi/2)*np.cos(y*math.pi/2)
        ny = dy[start:end]*.55 + cloth*.035*np.cos(x*math.pi/2)*np.sin(y*math.pi/2)
        norm = np.sqrt(nx*nx+ny*ny+1)
        result[start:end,:,0] = np.clip((nx/norm+1)*127.5,0,255)
        result[start:end,:,1] = np.clip((ny/norm+1)*127.5,0,255)
        result[start:end,:,2] = np.clip((1/norm+1)*127.5,0,255)
    Image.fromarray(result).save(output/"BodyNormal.png",compress_level=4)
    print("Wrote normal maps")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--avatar",type=Path,required=True)
    parser.add_argument("--source",type=Path,required=True)
    parser.add_argument("--levels",type=int,default=2,choices=range(0,3))
    parser.add_argument("--size",type=int,default=4096,choices=(1024,2048,4096))
    args=parser.parse_args()
    remesh(args.avatar,args.levels)
    textures(args.source,args.avatar,args.size)
