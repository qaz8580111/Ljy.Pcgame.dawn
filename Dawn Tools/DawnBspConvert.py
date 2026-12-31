import argparse
import collections
import json
import math
from pathlib import Path, PurePosixPath
import re
import shutil
import struct
import zlib

DISPLAY_NAMES = {'cf_area13': '13\u53f7\u5730\u533a', 'cs_assault_1337': '72\u8857\u4ed3\u5e93', 'cs_italy': '\u610f\u5927\u5229\u5c0f\u9547', 'zm_assault_2014_beta': '\u751f\u5316\u4ed3\u5e93 2014', 'zm_italy_v3': '\u751f\u5316\u610f\u5927\u5229 v3', 'zm_zod_dust': 'ZOD \u6c99\u6f20'}
ATLAS = 1024
PAD = 2


def get(fmt, data, off=0):
    return struct.unpack_from('<' + fmt, data, off)


def rows(fmt, data):
    return list(struct.iter_unpack('<' + fmt, data))


def cstr(data):
    return bytes(data).split(b'\0', 1)[0].decode('latin1')


def ident(s):
    return re.sub('[^a-zA-Z0-9_.-]', '_', s) or 'unnamed'


def vec(text='0 0 0'):
    v = tuple(map(float, text.split()))
    if len(v) != 3:
        raise ValueError(text)
    return v


def add(a, b): return tuple(x+y for x, y in zip(a, b))
def sub(a, b): return tuple(x-y for x, y in zip(a, b))
def dot(a, b): return sum(x*y for x, y in zip(a, b))
def cross(a, b): return (a[1]*b[2]-a[2]*b[1], a[2]*b[0]-a[0]*b[2], a[0]*b[1]-a[1]*b[0])
def axis(p): return (p[0], p[2], p[1])
def unity(p): return tuple(round(x*.0254, 7) for x in axis(p))


def rotate(v, angles):
    p, y, r = (math.radians(a) for a in angles)
    sp, sy, sr = map(math.sin, (p, y, r))
    cp, cy, cr = map(math.cos, (p, y, r))
    return tuple(dot(row, v) for row in ((cp*cy, sp*sr*cy-cr*sy, sp*cr*cy+sr*sy),
                                          (cp*sy, sp*sr*sy+cr*cy, sp*cr*sy-sr*cy),
                                          (-sp, sr*cp, cr*cp)))


def png(path, w, h, pixels, channels):
    if len(pixels) != w*h*channels:
        raise ValueError(path)
    def chunk(kind, data):
        return struct.pack('>I', len(data)) + kind + data + struct.pack('>I', zlib.crc32(kind+data))
    stride = w*channels
    payload = b''.join(b'\0' + pixels[i:i+stride] for i in range(0, len(pixels), stride))
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, {3: 2, 4: 6}[channels], 0, 0, 0))
                     + chunk(b'IDAT', zlib.compress(payload, 6)) + chunk(b'IEND', b''))


def pal_png(path, w, h, pixels, pal, mask):
    if len(pal) != 768 or len(pixels) != w*h:
        raise ValueError(f'invalid indexed image {path}')
    if mask:
        lookup = [pal[i*3:i*3+3] + bytes((0 if i == 255 else 255,)) for i in range(256)]
        png(path, w, h, b''.join(lookup[i] for i in pixels), 4)
    else:
        lookup = [bytes(pal[i*3:i*3+3]) for i in range(256)]
        png(path, w, h, b''.join(lookup[i] for i in pixels), 3)


def wad_index(path):
    data = memoryview(path.read_bytes())
    if data[:4] != b'WAD3':
        return {}
    n, at = get('ii', data, 4)
    out = {}
    for off, sz, _, typ, compression, _, raw in rows('iiiBBH16s', data[at:at+32*n]):
        if typ == 0x43 and compression == 0:
            out[cstr(raw).lower()] = data[off:off+sz]
    return out


def mip_header(data): return get('16s6I', data)


def mip_png(data, target):
    raw, w, h, mip0, _, _, mip3 = mip_header(data)
    pal_at = mip3 + (w//8)*(h//8)
    n, = get('H', data, pal_at)
    if not mip0 or n != 256:
        raise ValueError(target)
    pal_png(target, w, h, data[mip0:mip0+w*h], bytes(data[pal_at+2:pal_at+770]), cstr(raw).startswith('{'))
    return w, h


class Atlases:
    def __init__(self):
        self.pages = []
        self.x = self.y = self.row = 0

    def put(self, w, h, samples):
        ww, hh = w + 2*PAD, h + 2*PAD
        if max(ww, hh) > ATLAS:
            raise ValueError('oversized lightmap face')
        if self.x + ww > ATLAS:
            self.x = 0
            self.y += self.row
            self.row = 0
        if not self.pages or self.y + hh > ATLAS:
            self.pages.append(bytearray(ATLAS*ATLAS*3))
            self.x = self.y = self.row = 0
        x, y = self.x, self.y
        self.x += ww
        self.row = max(self.row, hh)
        page = self.pages[-1]
        for yy in range(hh):
            sy = min(max(yy-PAD, 0), h-1)
            line = bytes(samples[sy*w*3:(sy+1)*w*3])
            start = ((y+yy)*ATLAS+x)*3
            page[start:start+ww*3] = line[:3]*PAD + line + line[-3:]*PAD
        return f'lightmaps/lm_{len(self.pages)-1:02}.png', x+PAD, y+PAD

    def save(self, root):
        for i, page in enumerate(self.pages):
            png(root / f'lightmaps/lm_{i:02}.png', ATLAS, ATLAS, page, 3)


def earclip(pts, normal):
    def area(a, b, c):
        return dot(cross(sub(pts[b],pts[a]),sub(pts[c],pts[a])),normal)
    ring = list(range(len(pts)))
    if sum(area(0,i,i+1) for i in range(1,len(pts)-1)) < 0:
        ring.reverse()
    output = []
    while len(ring) > 3:
        for j,b in enumerate(ring):
            a,c = ring[j-1],ring[(j+1)%len(ring)]
            if area(a,b,c) <= 1e-11:
                continue
            if any(k not in (a,b,c) and min(area(a,b,k),area(b,c,k),area(c,a,k)) > 1e-11 for k in ring):
                continue
            output.append((a,b,c))
            ring.pop(j)
            break
        else:
            if abs(sum(area(ring[0],ring[i],ring[i+1]) for i in range(1,len(ring)-1))) > 1e-8:
                raise ValueError('could not triangulate BSP face')
            return output
    if area(*ring) > 1e-11:
        output.append(tuple(ring))
    return output


def mesh(name, texture, coll, render, lightmap=''):
    m = dict(name=name, texture=texture, vertices=[], uv=[], triangles=[], collider=coll, render=render)
    if lightmap:
        m.update(lightmap=lightmap, uv2=[])
    return m


def put_poly(m, points, uv, triangles, lm_uv=()):
    base = len(m['vertices'])//3
    m['vertices'].extend(c for v in points for c in v)
    m['uv'].extend(round(c, 8) for pair in uv for c in pair)
    m['triangles'].extend(base+i for tri in triangles for i in tri)
    if lm_uv:
        m['uv2'].extend(round(c, 8) for pair in lm_uv for c in pair)


def asset(roots, rel):
    parts = PurePosixPath(rel.replace('\\', '/')).parts
    if not parts or any(p in ('..', '/') or ':' in p for p in parts):
        raise ValueError(rel)
    for root in roots:
        p = root.joinpath(*(part.lower() for part in parts))
        if p.is_file():
            return p
    return None


def entity_angles(e):
    return vec(e['angles']) if 'angles' in e else (0., float(e.get('angle', 0)), 0.)


def studio(path, dest, e, idx, stats):
    b = path.read_bytes()
    if get('4si', b) != (b'IDST', 10):
        raise ValueError('not Studio MDL v10')
    nb, bo = get('2i', b, 140)
    nt, to, _, nr, nf, so, np, po = get('8i', b, 180)
    if not nt:
        raise ValueError('external texture MDL not supported')
    bones = []
    for i in range(nb):
        _, parent, _, *vals = get('32sii6i12f', b, bo+i*112)
        bones.append((parent, vals[6:9], tuple(math.degrees(v) for v in (vals[10], vals[11], vals[9]))))
    def pose(v, bone, point):
        while bone != -1:
            bone, p, a = bones[bone]
            v = rotate(v, a)
            if point:
                v = add(v, p)
        return v
    skin = int(e.get('skin', 0))
    if not 0 <= skin < nf:
        skin = 0  # some entities also use skin for gameplay state
    skins = get(f'{nr}h', b, so+skin*nr*2)
    origin, angles = vec(e.get('origin', '0 0 0')), entity_angles(e)
    stem = ident(path.stem.lower())
    result = []
    for part in range(np):
        _, nm, base, mo = get('64s3i', b, po+part*76)
        variant = (int(e.get('body', 0))//base) % nm
        (_, _, _, nmesh, meshoff, nv, vbone, vo, nn, nbone, no, _, _) = get('64sif10i', b, mo+variant*112)
        verts = [unity(add(rotate(pose(get('3f', b, vo+12*j), b[vbone+j], True), angles), origin)) for j in range(nv)]
        norms = [axis(rotate(pose(get('3f', b, no+12*j), b[nbone+j], False), angles)) for j in range(nn)]
        for k in range(nmesh):
            _, cmds, sk, _, _ = get('5i', b, meshoff+k*20)
            ti = skins[sk]
            _, flags, w, h, pixels = get('64s4i', b, to+ti*80)
            tex = f'models/{stem}_{ti:02}.png'
            if not (dest/tex).is_file():
                pal_png(dest/tex, w, h, b[pixels:pixels+w*h], b[pixels+w*h:pixels+w*h+768], bool(flags & 0x40))
            m = mesh(f'mdl_{idx}_{stem}_{part}_{k}', tex, False, True)
            while True:
                n, = get('h', b, cmds)
                cmds += 2
                if not n:
                    break
                chain = rows('4h', b[cmds:cmds+abs(n)*8])
                cmds += abs(n)*8
                points = [verts[v] for v, _, _, _ in chain]
                uv = [(s/w, 1-t/h) for _, _, s, t in chain]
                tris = []
                for j in range(2, abs(n)):
                    a, c, d = (0, j-1, j) if n < 0 else ((j-2, j-1, j) if j % 2 == 0 else (j-1, j-2, j))
                    normal = cross(sub(points[c], points[a]), sub(points[d], points[a]))
                    if dot(normal, normal) < 1e-18:
                        continue
                    ref = add(add(norms[chain[a][1]], norms[chain[c][1]]), norms[chain[d][1]])
                    tris.append((a, d, c) if dot(normal, ref) < 0 else (a, c, d))
                if tris:
                    put_poly(m, points, uv, tris)
            if m['triangles']:
                result.append(m)
    if result:
        stats['studio_instances'] += 1
    return result


def convert(bsp, out, roots, wad_cache):
    mid = bsp.stem
    out.mkdir(parents=True, exist_ok=True)
    b = memoryview(bsp.read_bytes())
    assert get('i', b) == (30,)
    lumps = []
    for off, n in rows('ii', b[4:124]):
        assert 0 <= off <= off+n <= len(b)
        lumps.append(b[off:off+n])
    ents = [dict(re.findall(r'"([^"\r\n]*)"\s*"([^"\r\n]*)"', block)) for block in re.findall(r'\{([^}]*)\}', cstr(lumps[0]))]
    world = ents[0]
    bymodel = {int(e['model'][1:]): e for e in ents if re.fullmatch(r'\*\d+', e.get('model', ''))}
    models = rows('9f7i', lumps[14])
    planes = rows('4fi', lumps[1])
    nodes = rows('i2h6h2H', lumps[5])
    leaves = rows('ii6h2H4B', lumps[10])

    def contents(node, point):
        while node >= 0:
            p, front, back, *_ = nodes[node]
            nx,ny,nz,dist,_ = planes[p]
            node = front if nx*point[0] + ny*point[1] + nz*point[2] >= dist else back
        return leaves[-1-node][0]
    verts = rows('3f', lumps[3])
    edges = rows('2H', lumps[12])
    surf = [i for i, in rows('i', lumps[13])]
    infos = rows('8fii', lumps[6])
    faces = rows('Hhihh4Bi', lumps[7])
    lighting = lumps[8]
    texdata = lumps[2]
    ntab, = get('i', texdata)
    texoffs = get(f'{ntab}i', texdata, 4)
    wadfiles = []
    for w in world.get('wad', '').split(';'):
        parts = w.replace('\\', '/').lower().split('/')
        if not parts[-1]:
            continue
        for root in [roots[0]] + ([r for r in roots[1:] if r.name.lower() == parts[-2]] if len(parts)>1 else []) + roots[1:]:
            p = root/parts[-1]
            if p.is_file():
                wadfiles.append(p)
                break
    wadfiles = list(dict.fromkeys(wadfiles + [p for root in roots for p in sorted(root.glob('*.wad'))]))
    wad_lookup = {}
    for p in wadfiles:
        if p not in wad_cache:
            wad_cache[p] = wad_index(p)
        for name, data in wad_cache[p].items():
            wad_lookup.setdefault(name, (p, data))
    textures = {}
    stats = collections.Counter()
    missing = []
    notes = [
        'Static snapshot: no general entity logic, animation or trigger volumes; cs_assault_1337 has one ladder pilot.',
        'Only dedicated collider_* meshes may be used for collision; never assign a merged render mesh to a MeshCollider.',
        'Colliders approximate solid brush surfaces; clipnodes/player hulls are not reconstructed. World sky is a hidden solid boundary.',
        'Atlas PNGs preserve raw RGB light samples from each face first style (no gamma conversion); animated/additional styles are not applied.',
        'Unity consumer must bind UV2 and the lightmap PNG explicitly, use repeat for base textures / clamp for lightmaps, and honor masked texture alpha.',
        'Render modes, decals, sprite effects and animated texture switching are not reproduced; start-on/off and looping of audio are not encoded.',
        'Studio models use the bind pose, initial body/skin and entity transform; they have no collision and do not take BSP lightmaps.'
    ]
    used = {infos[f[4]][8] for f in faces}
    for ti in sorted(used):
        off = texoffs[ti]
        if off < 0:
            missing.append(f'unnamed texture index {ti}')
            textures[ti] = ('', 1, 1, '')
            continue
        data = texdata[off:]
        raw, w, h, mip0, *_ = mip_header(data)
        name = cstr(raw).lower()
        rel = f'textures/{ti:03}_{ident(name)}.png'
        if mip0:
            stats['embedded_textures'] += 1
        elif name in wad_lookup:
            source, data = wad_lookup[name]
            stats['wad_textures'] += 1
        else:
            missing.append(name)
            textures[ti] = (name, w, h, '')
            continue
        tw, th = mip_png(data, out/rel)
        assert (tw, th) == (w, h), (mid, name, (tw, th), (w, h))
        textures[ti] = (name, w, h, rel)
    if missing:
        raise ValueError(f'{mid}: missing face textures: {missing}')
    sky = []
    for suffix in ('rt','lf','up','dn','ft','bk'):
        filename = f'{world.get("skyname", "desert").lower()}{suffix}.tga'
        path = asset(roots, 'gfx/env/'+filename)
        if path is None:
            raise FileNotFoundError(filename)
        rel = 'sky/' + filename
        (out/rel).parent.mkdir(exist_ok=True)
        shutil.copyfile(path, out/rel)
        sky.append(rel)
    grouped = {}
    atlas = Atlases()
    covered = set()
    non_solid = {'func_illusionary', 'func_water', 'func_conveyor_nonsolid'}
    logic_brush = {'func_buyzone','func_bomb_target','func_hostage_rescue','func_escapezone','func_vip_safetyzone',
                   'func_ladder','func_friction','func_monsterclip','func_pushable_trigger','func_areaportal'}
    for mi, model in enumerate(models):
        first, count = model[-2:]
        indices = set(range(first, first+count))
        assert not (covered & indices)
        covered |= indices
        e = world if not mi else bymodel[mi]
        cls = e['classname']
        if cls.startswith('trigger_') or cls in logic_brush:
            stats['omitted_logic_faces'] += count
            continue
        org = vec(e['origin']) if mi and 'origin' in e else model[6:9] if mi else (0.,0.,0.)
        ang = entity_angles(e) if mi and 'angles' in e and cls not in {'func_door','func_train','func_conveyor'} else (0.,0.,0.)
        # BSP submodel vertices are already relative to the compile-time origin where one was used.
        if mi and 'origin' in e:
            for axis_i in range(3):
                orig_coords = [verts[edges[abs(surf[j])][surf[j]<0]][axis_i] for f in faces[first:first+count]
                               for j in range(f[2], f[2]+f[3])]
                if orig_coords:
                    assert min(orig_coords) >= model[axis_i]-2 and max(orig_coords) <= model[axis_i+3]+2, (mi, org, model[:6])
            stats['explicit_brush_origins'] += 1
        mode = int(e.get('rendermode', 0))
        invisible = mode in {1,2,3,5} and float(e.get('renderamt',0)) == 0
        solid = cls not in non_solid and not (cls == 'func_train' and int(e.get('spawnflags',0)) & 8)
        if cls == 'func_train':
            notes.append('Train camera mover is not simulated; the non-solid invisible camera brush is omitted.')
        if cls in {'func_door', 'func_door_rotating', 'func_breakable'}:
            stats['frozen_solid_brushes'] += 1
        for fi in range(first, first+count):
            pn, side, fe, n, ii, s0,s1,s2,s3, lo = faces[fi]
            assert n >= 3
            info = infos[ii]
            name,w,h,rel = textures[info[8]]
            tool = name in {'clip','playerclip','null','nodraw','hint','skip','origin','aaatrigger','bevel','solidhint'}
            render = not invisible and not tool and not name.startswith('sky')
            coll = solid and name not in {'hint','skip','origin','aaatrigger','bevel','solidhint'} and not name.startswith('!')
            if not (render or coll):
                stats['omitted_surface_faces'] += 1
                continue
            signed = surf[fe:fe+n]
            oriented = [edges[se] if se >= 0 else edges[-se][::-1] for se in signed]
            assert all(pair[1] == oriented[(j+1)%n][0] for j,pair in enumerate(oriented))
            local = [verts[pair[0]] for pair in oriented]
            normal = tuple(v*(-1 if side else 1) for v in planes[pn][:3])
            assert all(abs(dot(v, planes[pn][:3])-planes[pn][3]) < .2 for v in local), (mid, fi)
            pnvec, pdist = planes[pn][:3], planes[pn][3]
            # Remove small off-plane quantization before triangulating T-junctions.
            snapped = [sub(v, tuple(k*(dot(v,pnvec)-pdist)/dot(pnvec,pnvec) for k in pnvec)) for v in local]
            pts = [unity(add(rotate(v,ang),org)) for v in snapped]
            expected = axis(rotate(normal,ang))
            tris, signs = [], set()
            for j in range(1,n-1):
                a, b2, c = pts[0], pts[j], pts[j+1]
                ab, ac, bc = sub(b2,a), sub(c,a), sub(c,b2)
                cr = cross(ab, ac)
                mag = math.sqrt(dot(cr,cr))
                longest = math.sqrt(max(dot(ab,ab),dot(ac,ac),dot(bc,bc)))
                if mag <= longest * 2e-5:  # ignore thin T-junction roundoff slivers
                    stats['degenerate_fan_triangles'] += 1
                    continue
                facing = dot(cr,expected)/mag
                assert abs(facing) > .995, (mid, fi, j, facing)
                signs.add(facing>0)
                tris.append((0,j,j+1) if facing > 0 else (0,j+1,j))
            if len(signs) > 1:
                tris = earclip(pts,expected)
                stats['ear_clipped_faces'] += 1
            for a,b2,c in tris:
                cr = cross(sub(pts[b2],pts[a]), sub(pts[c],pts[a]))
                assert dot(cr,expected) > .995*math.sqrt(dot(cr,cr)), (mid,fi,a,b2,c)
            if not tris:
                stats['degenerate_faces'] += 1
                continue
            stats['validated_bsp_triangles'] += len(tris)
            st = [(dot(v,info[:3])+info[3], dot(v,info[4:7])+info[7]) for v in local]
            lm_uv, lm = (), ''
            if render and lo >= 0 and not (info[9] & 1) and s0 != 255:
                xmin,ymin = (math.floor(min(v[k] for v in st)/16) for k in range(2))
                xmax,ymax = (math.ceil(max(v[k] for v in st)/16) for k in range(2))
                lw,lh = xmax-xmin+1,ymax-ymin+1
                styles = sum(v != 255 for v in (s0,s1,s2,s3))
                assert lo + lw*lh*3*styles <= len(lighting), (mid, fi, lo, lw, lh, styles)
                lm,x,y = atlas.put(lw,lh,lighting[lo:lo+lw*lh*3])
                lm_uv = [((x+.5+s/16-xmin)/ATLAS, 1-(y+.5+t/16-ymin)/ATLAS) for s,t in st]
                stats['lightmapped_faces'] += 1
                if styles > 1: stats['extra_lightstyle_faces'] += 1
            collision_tris = []
            if coll:
                for tri in tris:
                    center = tuple(sum(snapped[k][j] for k in tri)/3 for j in range(3))
                    for step in (.25, 1.):
                        delta = tuple(x*step for x in normal)
                        if contents(model[9],sub(center,delta)) == -2 and contents(model[9],add(center,delta)) != -2:
                            collision_tris.append(tri)
                            break
                stats['collision_rejected_triangles'] += len(tris)-len(collision_tris)
            stats['render_faces'] += render
            stats['collision_faces'] += bool(collision_tris)
            if render:
                key = mi, rel, lm
                if key not in grouped:
                    grouped[key] = mesh(f'bsp_{mi:03}_{ident(cls)}_{len(grouped):04}',rel,False,True,lm)
                put_poly(grouped[key], pts, [(s/w,1-t/h) for s,t in st], tris, lm_uv)
            if collision_tris:
                key = ('collider',mi)
                if key not in grouped:
                    grouped[key] = mesh(f'collider_{mi:03}_{ident(cls)}','',True,False)
                put_poly(grouped[key], pts, [(0.,0.)]*n, collision_tris)
    assert covered == set(range(len(faces))), (mid, len(covered), len(faces))
    atlas.save(out)
    stats['atlases'] = len(atlas.pages)
    meshes = list(grouped.values())
    spawns, audio = [], []
    for idx,e in enumerate(ents):
        cls = e.get('classname','')
        org = unity(vec(e.get('origin','0 0 0')))
        xyz = dict(zip('xyz',org))
        if cls in {'info_player_start','info_player_deathmatch'}:
            yaw = (90-entity_angles(e)[1])%360  # Unity +Z at yaw zero; GoldSrc +X at yaw zero.
            spawns.append(dict(name=f'{cls}_{idx}', **xyz, yaw=yaw))
        if cls == 'ambient_generic':
            rel = 'audio/' + e['message'].replace('\\','/').lower()
            source = asset(roots,'sound/'+e['message'])
            if source:
                (out/rel).parent.mkdir(parents=True, exist_ok=True)
                shutil.copyfile(source, out/rel)
                audio.append(dict(name=e.get('targetname') or f'{cls}_{idx}',file=rel,**xyz))
            else:
                notes.append('Missing audio: '+e['message'])
        modelpath = e.get('model','')
        if modelpath.lower().endswith('.mdl'):
            source = asset(roots,modelpath)
            if not source:
                notes.append('Missing Studio model: '+modelpath)
                continue
            try:
                meshes.extend(studio(source,out,e,idx,stats))
            except (ValueError, IndexError, struct.error) as exc:
                notes.append(f'Studio model skipped: {modelpath} ({exc})')
    ladders = []
    if mid == 'cs_assault_1337':
        # Pilot: *37 is the invisible brush for the adjacent +X-facing *36 ladder surface.
        brush, face = models[37], models[36]
        assert bymodel[37] == {'model': '*37', 'classname': 'func_ladder'}
        assert bymodel[36]['classname'] == 'func_illusionary' and not bymodel[36].get('origin')
        assert brush[6:9] == face[6:9] == (0., 0., 0.)
        assert brush[1:3] == face[1:3] and brush[4:6] == face[4:6]
        assert face[0] < brush[0] < face[3] < brush[3] and brush[3] - face[3] == 5
        assert any(textures[infos[f[4]][8]][0] == '{ladder2' for f in faces[face[-2]:sum(face[-2:])])
        ladders.append(dict(model=37, center=unity(tuple((a+b)*.5 for a,b in zip(brush[:3],brush[3:6]))),
                            size=unity(sub(brush[3:6], brush[:3]))))
    report = dict(id=mid, displayName=DISPLAY_NAMES.get(mid.lower(), mid), sky=sky, meshes=meshes, spawns=spawns, audio=audio, notes=notes)
    if ladders:
        report['ladders'] = ladders
    path = out/'map.json'
    with path.open('w',encoding='utf-8') as f:
        json.dump(report,f,ensure_ascii=False,separators=(',',':'),allow_nan=False)
    validate(path)
    stats.update(meshes=len(meshes), vertices=sum(len(m['vertices'])//3 for m in meshes),
                 triangles=sum(len(m['triangles'])//3 for m in meshes), spawns=len(spawns), audio=len(audio))
    print(mid, json.dumps(dict(stats),sort_keys=True), flush=True)
    print('  bounds(m):', [(min(m['vertices'][j] for m in meshes if m['vertices'] and m['collider'] for j in range(k,len(m['vertices']),3)),
                           max(m['vertices'][j] for m in meshes if m['vertices'] and m['collider'] for j in range(k,len(m['vertices']),3))) for k in range(3)], flush=True)


def validate(path):
    data = json.loads(path.read_text(encoding='utf-8'))
    assert set(data) == {'id','displayName','sky','meshes','spawns','audio','notes'} | ({'ladders'} if data['id'] == 'cs_assault_1337' else set())
    assert data['id'] == path.parent.name
    assert len(data['sky']) == 6 and data['meshes'] and data['spawns']
    files = set(data['sky']) | {e['file'] for e in data['audio']}
    names = set()
    for m in data['meshes']:
        n, rem = divmod(len(m['vertices']),3)
        assert not rem and n and len(m['uv'])==n*2 and len(m['triangles'])%3==0
        assert len(m['triangles']) and all(type(i) is int and 0<=i<n for i in m['triangles'])
        assert all(math.isfinite(x) for x in m['vertices']+m['uv'])
        assert m['name'] not in names and m['render'] != m['collider']
        if m['collider']:
            assert m['name'].startswith('collider_') and not m['texture'] and 'lightmap' not in m
        names.add(m['name'])
        if m['render']:
            assert m['texture']
            files.add(m['texture'])
        if 'lightmap' in m:
            assert len(m['uv2'])==n*2 and all(0<=x<=1 for x in m['uv2'])
            files.add(m['lightmap'])
    for rel in files:
        fp = path.parent/rel
        assert fp.is_file() and fp.resolve().is_relative_to(path.parent.resolve()), rel
        if fp.suffix == '.png':
            assert fp.read_bytes()[:8] == b'\x89PNG\r\n\x1a\n'
        elif fp.suffix == '.tga':
            head = fp.read_bytes()[:18]
            assert len(head)==18 and head[2] in {1,2,3,9,10,11} and all(get('2H',head,12))
        elif fp.suffix == '.wav':
            assert fp.read_bytes()[:4] == b'RIFF'


def main():
    parser = argparse.ArgumentParser(description='Convert GoldSrc BSP maps to Dawn stage assets.')
    parser.add_argument('--maps', type=Path, required=True, metavar='DIR',
                        help='input root containing MAP_ID/maps/MAP_ID.bsp for each map')
    parser.add_argument('--game', type=Path, metavar='DIR',
                        help='optional GoldSrc installation root for shared assets (cstrike, valve, cstrike_downloads, cstrike_hd)')
    parser.add_argument('--out', type=Path, required=True, metavar='DIR',
                        help='output root; each map is written to DIR/MAP_ID')
    parser.add_argument('map_ids', nargs='*', metavar='MAP_ID',
                        help='map folder IDs to convert; omit to discover all matching immediate subfolders')
    a = parser.parse_args()
    if not a.maps.is_dir():
        parser.error(f'--maps is not a directory: {a.maps}')
    if a.game is not None and not a.game.is_dir():
        parser.error(f'--game is not a directory: {a.game}')

    if a.map_ids:
        for mid in a.map_ids:
            if mid in ('', '.', '..') or any(c in mid for c in '/\\:'):
                parser.error(f'MAP_ID must be a single folder name: {mid!r}')
        sources = [a.maps/mid for mid in dict.fromkeys(a.map_ids)]
    else:
        sources = sorted(p for p in a.maps.iterdir() if p.is_dir() and (p/'maps'/f'{p.name}.bsp').is_file())
        if not sources:
            parser.error(f'no MAP_ID/maps/MAP_ID.bsp found under {a.maps}')

    bsps = [source/'maps'/f'{source.name}.bsp' for source in sources]
    for bsp in bsps:
        if not bsp.is_file():
            parser.error(f'BSP not found: {bsp}')
    shared_roots = [] if a.game is None else [a.game/p for p in ('cstrike','valve','cstrike_downloads','cstrike_hd')]
    cache = {}
    for source, bsp in zip(sources, bsps):
        convert(bsp, a.out/source.name, [source] + shared_roots, cache)


if __name__ == '__main__':
    main()
