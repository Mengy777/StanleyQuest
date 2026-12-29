"""Bake CC0 Godot XR Tools hands into compact Unity controller-grip meshes.

The source glTF files and their license are in Tools/HandSources. No Blender is required.
"""
import argparse
import base64
import json
import math
import struct
from pathlib import Path
from collections import defaultdict
import zlib
import binascii


def add(a, b): return tuple(x + y for x, y in zip(a, b))
def sub(a, b): return tuple(x - y for x, y in zip(a, b))
def scale(a, s): return tuple(x * s for x in a)
def dot(a, b): return sum(x * y for x, y in zip(a, b))
def cross(a, b): return (a[1]*b[2]-a[2]*b[1], a[2]*b[0]-a[0]*b[2], a[0]*b[1]-a[1]*b[0])
def unit(a): return scale(a, 1 / math.sqrt(max(dot(a, a), 1e-20)))
def identity(): return [[float(i == j) for j in range(4)] for i in range(4)]
def mul(a, b): return [[sum(a[i][k]*b[k][j] for k in range(4)) for j in range(4)] for i in range(4)]
def point(m, p): return tuple(sum(m[i][j]*p[j] for j in range(3)) + m[i][3] for i in range(3))
def vector(m, p): return tuple(sum(m[i][j]*p[j] for j in range(3)) for i in range(3))
def translation(p):
    m = identity()
    for i in range(3): m[i][3] = p[i]
    return m
def rotation(axis, angle):
    x,y,z = unit(axis); c=math.cos(angle); s=math.sin(angle); t=1-c
    return [[t*x*x+c,t*x*y-s*z,t*x*z+s*y,0], [t*x*y+s*z,t*y*y+c,t*y*z-s*x,0],
            [t*x*z-s*y,t*y*z+s*x,t*z*z+c,0], [0,0,0,1]]
def quaternion(q):
    x,y,z,w=q
    return [[1-2*y*y-2*z*z,2*x*y-2*z*w,2*x*z+2*y*w,0],
            [2*x*y+2*z*w,1-2*x*x-2*z*z,2*y*z-2*x*w,0],
            [2*x*z-2*y*w,2*y*z+2*x*w,1-2*x*x-2*y*y,0], [0,0,0,1]]
def node_matrix(n):
    if 'matrix' in n: return [[n['matrix'][j*4+i] for j in range(4)] for i in range(4)]
    m=mul(translation(n.get('translation',(0,0,0))),quaternion(n.get('rotation',(0,0,0,1))))
    for j,s in enumerate(n.get('scale',(1,1,1))):
        for i in range(3): m[i][j]*=s
    return m
def inverse(m):
    a=[list(row)+identity()[i] for i,row in enumerate(m)]
    for i in range(4):
        p=max(range(i,4),key=lambda j:abs(a[j][i])); a[i],a[p]=a[p],a[i]
        s=a[i][i]; a[i]=[v/s for v in a[i]]
        for j in range(4):
            if j!=i:
                s=a[j][i]; a[j]=[x-s*y for x,y in zip(a[j],a[i])]
    return [row[4:] for row in a]


class Hand:
    def __init__(self, path):
        self.doc=d=json.loads(path.read_text(encoding='utf8'))
        self.buffers=[base64.b64decode(b['uri'].split(',',1)[1]) for b in d['buffers']]
        self.nodes=d['nodes']; self.parents={c:i for i,n in enumerate(self.nodes) for c in n.get('children',[])}
        self.globals={}
        def world(i):
            if i not in self.globals:
                local=node_matrix(self.nodes[i]); self.globals[i]=mul(world(self.parents[i]),local) if i in self.parents else local
            return self.globals[i]
        for i in range(len(self.nodes)): world(i)
        self.names={n.get('name',''):i for i,n in enumerate(self.nodes)}
        self.skin=d['skins'][0]; self.joints=self.skin['joints']
        self.inverse_binds=[[[a[j*4+i] for j in range(4)] for i in range(4)] for a in self.access(self.skin['inverseBindMatrices'])]
        self.primitive=d['meshes'][0]['primitives'][0]

    def access(self, i):
        a=self.doc['accessors'][i]; v=self.doc['bufferViews'][a['bufferView']]
        fmt={5121:'B',5123:'H',5125:'I',5126:'f'}[a['componentType']]
        n={'SCALAR':1,'VEC2':2,'VEC3':3,'VEC4':4,'MAT4':16}[a['type']]
        f=struct.Struct('<'+fmt*n); stride=v.get('byteStride',f.size); start=v.get('byteOffset',0)+a.get('byteOffset',0)
        return [f.unpack_from(self.buffers[v['buffer']],start+k*stride) for k in range(a['count'])]

    def position(self, name): return point(self.globals[self.names[name]],(0,0,0))


def read_base(path):
    vertices=[]; uvs=[]; groups=defaultdict(list); group=''
    for line in path.open(encoding='utf8'):
        fields=line.split()
        if not fields: continue
        if fields[0]=='v': vertices.append(tuple(map(float,fields[1:4])))
        elif fields[0]=='vt': uvs.append(tuple(map(float,fields[1:3])))
        elif fields[0]=='g': group=fields[1]
        elif fields[0]=='f' and (group=='body' or group.startswith('joint-r-')):
            groups[group].append([tuple(int(v)-1 for v in item.split('/')[:2]) for item in fields[1:]])
    return vertices,uvs,groups

def centroid(points): return tuple(sum(p[i] for p in points)/len(points) for i in range(len(points[0])))
def basis(forward, across):
    f=unit(forward); a=unit(sub(across,scale(f,dot(across,f))))
    return f,a,unit(cross(f,a))
def in_basis(p, origin, axes): return tuple(dot(sub(p,origin),a) for a in axes)
def from_basis(p, origin, axes): return tuple(origin[i]+sum(p[j]*axes[j][i] for j in range(3)) for i in range(3))

def closest_triangle(p,a,b,c):
    # Barycentric coordinates of the closest point on a triangle.
    ab=sub(b,a); ac=sub(c,a); ap=sub(p,a); d1=dot(ab,ap); d2=dot(ac,ap)
    if d1<=0 and d2<=0: return (1,0,0)
    bp=sub(p,b); d3=dot(ab,bp); d4=dot(ac,bp)
    if d3>=0 and d4<=d3: return (0,1,0)
    vc=d1*d4-d3*d2
    if vc<=0 and d1>=0 and d3<=0:
        v=d1/(d1-d3); return (1-v,v,0)
    cp=sub(p,c); d5=dot(ab,cp); d6=dot(ac,cp)
    if d6>=0 and d5<=d6: return (0,0,1)
    vb=d5*d2-d1*d6
    if vb<=0 and d2>=0 and d6<=0:
        w=d2/(d2-d6); return (1-w,0,w)
    va=d3*d6-d5*d4
    if va<=0 and d4-d3>=0 and d5-d6>=0:
        w=(d4-d3)/((d4-d3)+(d5-d6)); return (0,1-w,w)
    den=va+vb+vc
    if abs(den)<1e-20: return (1,0,0)
    v=vb/den; w=vc/den; return (1-v-w,v,w)

def weighted(points,w): return tuple(sum(p[i]*v for p,v in zip(points,w)) for i in range(len(points[0])))

def project_skin(hand, positions, base_path):
    verts,uvs,groups=read_base(base_path)
    def joint(n):
        ids={v for face in groups[n] for v,_ in face}
        return centroid([verts[i] for i in ids])
    bw=joint('joint-r-hand'); bm=joint('joint-r-finger-3-1')
    bi=joint('joint-r-finger-2-1'); bl=joint('joint-r-finger-5-1')
    hw=hand.position('Wrist_R'); hm=hand.position('Middle_Proximal_R')
    hi=hand.position('Index_Proximal_R'); hl=hand.position('Little_Proximal_R')
    hb=basis(sub(hm,hw),sub(hi,hl)); bb=basis(sub(bm,bw),sub(bi,bl))
    factor=math.sqrt(dot(sub(bm,bw),sub(bm,bw))/dot(sub(hm,hw),sub(hm,hw)))
    mapped=[from_basis(scale(in_basis(p,hw,hb),factor),bw,bb) for p in positions]
    radius=max(math.sqrt(dot(sub(p,bw),sub(p,bw))) for p in mapped)+.25
    faces=[]
    for face in groups['body']:
        for k in range(1,len(face)-1):
            corners=(face[0],face[k],face[k+1]); xyz=[verts[i] for i,_ in corners]
            c=centroid(xyz)
            if dot(sub(c,bw),sub(c,bw))<radius*radius:
                faces.append((xyz,[uvs[i] for _,i in corners],c))
    def nearest(p, near_uv=None):
        best=None; score=float('inf')
        for xyz,uv,c in faces:
            if near_uv is not None and dot(sub(centroid(uv),near_uv),sub(centroid(uv),near_uv))>.025: continue
            w=closest_triangle(p,*xyz); q=weighted(xyz,w); d=dot(sub(p,q),sub(p,q))
            if d<score: score=d; best=weighted(uv,w)
        return best,score
    result=[]; errors=[]
    for p in mapped:
        uv,dist=nearest(p); result.append(uv); errors.append(dist)
    print('skin projection',len(faces),'faces, mean distance',sum(errors)/len(errors),flush=True)
    return result, mapped, nearest

def posed(hand, angles):
    suffix='_R'; local={}
    palmar=(-1,0,0)
    for finger in ('Index','Middle','Ring','Little','Thumb'):
        chain=['Metacarpal','Proximal','Intermediate','Distal','Tip'] if finger!='Thumb' else ['Metacarpal','Proximal','Distal','Tip']
        for j,angle in enumerate(angles.get(finger,[])):
            n=finger+'_'+chain[j+1]+suffix; child=finger+'_'+chain[j+2]+suffix
            pivot=hand.position(n); direction=unit(sub(hand.position(child),pivot))
            target=palmar
            if finger=='Thumb':
                target=unit(sub(hand.position('Little_Proximal_R'),pivot))
            axis=unit(cross(direction,target))
            local[hand.names[n]]=mul(translation(pivot),mul(rotation(axis,math.radians(angle)),translation(scale(pivot,-1))))
    cache={}
    def deform(i):
        if i not in cache:
            m=local.get(i,identity())
            cache[i]=mul(deform(hand.parents[i]),m) if i in hand.parents else m
        return cache[i]
    return [deform(j) for j in hand.joints]

def skin(hand, matrices):
    attrs=hand.primitive['attributes']; positions=hand.access(attrs['POSITION']); normals=hand.access(attrs['NORMAL'])
    joints=hand.access(attrs['JOINTS_0']); weights=hand.access(attrs['WEIGHTS_0']); out=[]; norm=[]
    for p,n,js,ws in zip(positions,normals,joints,weights):
        out.append(weighted([point(matrices[j],p) for j in js],ws))
        norm.append(unit(weighted([vector(matrices[j],n) for j in js],ws)))
    return out,norm

def make_mesh(source, output):
    hand=Hand(source/'hand_r.gltf'); attrs=hand.primitive['attributes']
    rest=hand.access(attrs['POSITION']); uv=hand.access(attrs['TEXCOORD_0'])
    indices=[x[0] for x in hand.access(hand.primitive['indices'])]
    cache=source/'right_skin_projection.json'
    if cache.exists():
        baked=json.loads(cache.read_text(encoding='utf8')); skin_uv=baked['vertices']; triangle_uv=baked['triangles']
    else:
        skin_uv,mapped,nearest=project_skin(hand,rest,source/'makehuman-base.obj')
        triangle_uv=[]
        for k in range(0,len(indices),3):
            ids=indices[k:k+3]; uv3=[skin_uv[i] for i in ids]
            if max(dot(sub(a,b),sub(a,b)) for a in uv3 for b in uv3)>.015:
                center=centroid([mapped[i] for i in ids]); chart,_=nearest(center)
                uv3=[nearest(mapped[i],chart)[0] or skin_uv[i] for i in ids]
            triangle_uv.append(uv3)
        cache.write_text(json.dumps({'vertices':skin_uv,'triangles':triangle_uv},separators=(',',':')),encoding='utf8')
    base={'Index':[20,27,15],'Middle':[20,28,17],'Ring':[23,30,18],'Little':[26,33,20],'Thumb':[22,28]}
    curls={'Index':[60,70,42],'Middle':[55,68,43],'Ring':[57,70,44],
           'Little':[59,72,46],'Thumb':[42,52]}
    shapes=[base]+[{**base, finger:angles} for finger,angles in curls.items()]
    poses=[skin(hand,posed(hand,a)) for a in shapes]
    hw=hand.position('Wrist_R'); hm=hand.position('Middle_Proximal_R')
    hb=basis(sub(hm,hw),sub(hand.position('Index_Proximal_R'),hand.position('Little_Proximal_R')))
    palmar=scale(hb[2],-1)
    anchor=add(add(hw,scale(sub(hm,hw),.53)),scale(palmar,.024))
    # The wrist sits below and behind the grip. Index knuckles are above the
    # little finger, and the right palm faces inward around the controller.
    forward=(0,.35,math.sqrt(1-.35**2))
    across=(0,forward[2],-forward[1])
    inward=(-1,0,0)
    # Source and target bases have opposite handedness, so reverse winding.
    def convert(p,normal=False):
        q=in_basis(p,(0,0,0) if normal else anchor,(hb[0],hb[1],palmar))
        return tuple(q[0]*forward[i]+q[1]*across[i]+q[2]*inward[i] for i in range(3))
    converted=[([convert(p) for p in ps],[unit(convert(n,True)) for n in ns]) for ps,ns in poses]
    # Project separate nail plates onto the source surface. Barycentric
    # coordinates carry the plates through each independent finger pose.
    original_indices=indices[:]
    indices=[x for i in range(0,len(indices),3) for x in (indices[i],indices[i+2],indices[i+1])]
    nail_indices=[]
    all_uv=list(uv)
    dorsal=scale(palmar,-1)
    def hit_surface(q, normal):
        origin=add(q,scale(normal,.035)); ray=scale(normal,-1)
        best=None; best_t=.065
        for k in range(0,len(original_indices),3):
            ids=original_indices[k:k+3]; a,b,c=(rest[j] for j in ids)
            e1=sub(b,a); e2=sub(c,a); h=cross(ray,e2); det=dot(e1,h)
            if abs(det)<1e-10: continue
            inv=1/det; s=sub(origin,a); u=inv*dot(s,h)
            if u<0 or u>1: continue
            v=inv*dot(ray,cross(s,e1))
            if v<0 or u+v>1: continue
            t=inv*dot(e2,cross(s,e1))
            if 0<t<best_t: best_t=t; best=(ids,(1-u-v,u,v))
        return best
    for finger in ('Index','Middle','Ring','Little','Thumb'):
        distal=hand.position(finger+'_Distal_R'); tip=hand.position(finger+'_Tip_R')
        direction=unit(sub(tip,distal))
        normal=dorsal if finger!='Thumb' else unit(add(scale(dorsal,.65),scale(hb[1],.75)))
        across=unit(cross(direction,normal))
        normal=unit(cross(across,direction))
        if dot(normal,dorsal)<0: normal=scale(normal,-1)
        center=add(distal,scale(sub(tip,distal),.56))
        width={'Index':.0038,'Middle':.0040,'Ring':.0037,'Little':.0030,'Thumb':.0045}[finger]
        length={'Index':.0060,'Middle':.0062,'Ring':.0058,'Little':.0048,'Thumb':.0065}[finger]
        hits=[]
        for row in range(7):
            v=-1+row/3
            for col in range(5):
                u=-1+col/2
                q=add(center,add(scale(direction,v*length),scale(across,u*width*math.sqrt(1-.82*v*v))))
                hits.append(hit_surface(q,normal))
        if any(hit is None for hit in hits):
            print('Skipped nail projection:',finger); continue
        start=len(all_uv)
        for j,(ids,weights) in enumerate(hits):
            row,col=divmod(j,5); u=-1+col/2; v=-1+row/3
            lift=.00045+.00045*(1-u*u)*(1-v*v)
            for ps,ns in converted:
                p=weighted([ps[i] for i in ids],weights)
                n=unit(weighted([ns[i] for i in ids],weights))
                ps.append(add(p,scale(n,lift))); ns.append(n)
            all_uv.append((col/4,row/6))
        for row in range(6):
            for col in range(4):
                a=start+row*5+col
                for tri in ((a,a+1,a+5),(a+1,a+6,a+5)):
                    ps,ns=converted[0]
                    x,y,z=tri
                    if dot(cross(sub(ps[y],ps[x]),sub(ps[z],ps[x])),ns[x])<0: tri=(x,z,y)
                    nail_indices.extend(tri)
    print('Nail triangles',len(nail_indices)//3)
    output.mkdir(parents=True,exist_ok=True)
    with (output/'RightGrip.bytes').open('wb') as f:
        f.write(struct.pack('<4sIII',b'SHN2',len(all_uv),len(indices),len(nail_indices)))
        for i in range(len(all_uv)):
            for ps,ns in converted: f.write(struct.pack('<6f',*ps[i],*ns[i]))
            f.write(struct.pack('<2f',all_uv[i][0],1-all_uv[i][1]))
        combined=indices+nail_indices
        f.write(struct.pack('<'+'I'*len(combined),*combined))
    return uv,triangle_uv,[x[0] for x in hand.access(hand.primitive['indices'])]

def read_png(path):
    data=path.read_bytes(); offset=8; chunks=[]
    while offset<len(data):
        n=struct.unpack_from('>I',data,offset)[0]; tag=data[offset+4:offset+8]; payload=data[offset+8:offset+8+n]; offset+=n+12
        if tag==b'IHDR':
            width,height,depth,kind,_,_,interlace=struct.unpack('>IIBBBBB',payload)
            if depth!=8 or kind not in (2,6) or interlace: raise ValueError('Expected 8-bit RGB/RGBA PNG')
        elif tag==b'IDAT': chunks.append(payload)
        elif tag==b'IEND': break
    channels=3 if kind==2 else 4; stride=width*channels; raw=zlib.decompress(b''.join(chunks)); rows=[]; prev=bytearray(stride); pos=0
    for _ in range(height):
        filt=raw[pos]; row=bytearray(raw[pos+1:pos+1+stride]); pos+=stride+1
        for i in range(stride):
            a=row[i-channels] if i>=channels else 0; b=prev[i]; c=prev[i-channels] if i>=channels else 0
            if filt==1: pred=a
            elif filt==2: pred=b
            elif filt==3: pred=(a+b)//2
            elif filt==4:
                q=a+b-c; pa=abs(q-a); pb=abs(q-b); pc=abs(q-c)
                pred=a if pa<=pb and pa<=pc else b if pb<=pc else c
            else: pred=0
            row[i]=(row[i]+pred)&255
        rows.append(row); prev=row
    return width,height,channels,rows

def write_png(path,size,rows):
    def chunk(f,tag,data):
        f.write(struct.pack('>I',len(data))); f.write(tag); f.write(data); f.write(struct.pack('>I',binascii.crc32(tag+data)&0xffffffff))
    with path.open('wb') as f:
        f.write(b'\x89PNG\r\n\x1a\n'); chunk(f,b'IHDR',struct.pack('>IIBBBBB',size,size,8,2,0,0,0))
        compressor=zlib.compressobj(6)
        for row in rows:
            block=compressor.compress(b'\0'+row)
            if block: chunk(f,b'IDAT',block)
        chunk(f,b'IDAT',compressor.flush()); chunk(f,b'IEND',b'')

def bake_textures(source,output,uv,triangle_uv,indices,size=4096):
    sw,sh,ch,rows=read_png(source/'young_lightskinned_male_diffuse.png')
    color=bytearray(bytes((183,132,106))*(size*size))
    normal=bytearray(bytes((128,128,255))*(size*size))
    for tri,source_uv in enumerate(triangle_uv):
        ids=indices[tri*3:tri*3+3]; xy=[(uv[i][0]*size,uv[i][1]*size) for i in ids]
        (ax,ay),(bx,by),(cx,cy)=xy
        den=(by-cy)*(ax-cx)+(cx-bx)*(ay-cy)
        if abs(den)<1e-8: continue
        # Extend the UV islands by three pixels for mip filtering.
        ta=3*math.hypot(bx-cx,by-cy)/abs(den); tb=3*math.hypot(ax-cx,ay-cy)/abs(den); tc=3*math.hypot(ax-bx,ay-by)/abs(den)
        x0=max(0,int(min(ax,bx,cx))-3); x1=min(size-1,int(max(ax,bx,cx))+3)
        y0=max(0,int(min(ay,by,cy))-3); y1=min(size-1,int(max(ay,by,cy))+3)
        for y in range(y0,y1+1):
            for x in range(x0,x1+1):
                wa=((by-cy)*(x+.5-cx)+(cx-bx)*(y+.5-cy))/den
                wb=((cy-ay)*(x+.5-cx)+(ax-cx)*(y+.5-cy))/den; wc=1-wa-wb
                if wa < -ta or wb < -tb or wc < -tc: continue
                wa=max(0,wa); wb=max(0,wb); wc=max(0,wc); total=wa+wb+wc
                u=(source_uv[0][0]*wa+source_uv[1][0]*wb+source_uv[2][0]*wc)/total
                v=(source_uv[0][1]*wa+source_uv[1][1]*wb+source_uv[2][1]*wc)/total
                sx=max(0,min(sw-1.001,u*(sw-1))); sy=max(0,min(sh-1.001,(1-v)*(sh-1)))
                ix=int(sx); iy=int(sy); fx=sx-ix; fy=sy-iy; off=ix*ch; dest=(y*size+x)*3
                r0=rows[iy]; r1=rows[iy+1]
                # Fine, low-amplitude skin grain is generated at the atlas resolution.
                h=((x*73856093)^(y*19349663))&255; grain=(h-127)/128
                for c in range(3):
                    value=(r0[off+c]*(1-fx)+r0[off+ch+c]*fx)*(1-fy)+(r1[off+c]*(1-fx)+r1[off+ch+c]*fx)*fy
                    color[dest+c]=max(0,min(255,round(value+grain*1.4)))
                h2=(((x+71)*83492791)^((y+113)*2971215073))&255
                normal[dest]=128+int(grain*7); normal[dest+1]=128+int((h2-127)/128*7); normal[dest+2]=255
    def scan(buf):
        width=size*3
        for y in range(size): yield bytes(buf[y*width:(y+1)*width])
    write_png(output/'GripColor.png',size,scan(color)); write_png(output/'GripNormal.png',size,scan(normal))
    print('Baked',size,'pixel color and normal atlases',flush=True)

if __name__=='__main__':
    p=argparse.ArgumentParser()
    p.add_argument('--source',type=Path,default=Path(__file__).parent/'HandSources')
    p.add_argument('--output',type=Path,default=Path(__file__).resolve().parents[1]/'Assets/Resources/Hands')
    p.add_argument('--textures',action='store_true',help='Also bake the 4096px color and normal atlases')
    args=p.parse_args(); uv,tri,indices=make_mesh(args.source,args.output)
    if args.textures: bake_textures(args.source,args.output,uv,tri,indices)
