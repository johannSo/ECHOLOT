"""rocks_*.glb, titan_cobbles.glb, ice_blocks_chaos.glb  —  python build_rocks.py <set> [size]"""
from lib import *
from scipy.spatial import ConvexHull
import glob
SET = sys.argv[1]; SIZE = int(sys.argv[2]) if len(sys.argv) > 2 else 2048
reset()
AP = lambda k: ('ap', k); PH = lambda k, i=0: ('ph', k, i)
def settle(v):
    """rotate so the most stable hull facet lies on the ground"""
    h = ConvexHull(v[np.random.RandomState(0).choice(len(v), min(len(v), 4000), replace=False)]); p = h.points; c = p[h.vertices].mean(0)
    n = np.round(h.equations[:, :3], 1); best = {}
    for i, s in enumerate(h.simplices):
        a, b, d = p[s] - c; w = 2 * math.atan2(abs(np.dot(a, np.cross(b, d))), np.linalg.norm(a) * np.linalg.norm(b) * np.linalg.norm(d) + a @ b * np.linalg.norm(d) + b @ d * np.linalg.norm(a) + a @ d * np.linalg.norm(b))
        best.setdefault(tuple(n[i]), [0, h.equations[i, :3]])[0] += w
    nn = max(best.values(), key=lambda t: t[0])[1]; R = Vector(nn).rotation_difference(Vector((0, 0, -1))).to_matrix(); return v @ np.array(R).T
def finish(o, sit=True, sink=0.05, rot=None, scale=(1, 1, 1)):
    v = verts(o); v = v - (v.max(0) + v.min(0)) / 2; v = v / (v.max(0) - v.min(0)).max()
    if sit: v = settle(v)
    if rot: v = v @ np.array(Euler(rot).to_matrix()).T
    v = v * np.array(scale); v = v / (v.max(0) - v.min(0)).max(); lo = v.min(0); hi = v.max(0)
    v = v - np.array([(lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, lo[2] + sink * (hi[2] - lo[2])]); set_verts(o, v); return o
def snap(b, hi):
    v = verts(b); h = verts(hi); d, ix = cKDTree(h).query(v); set_verts(b, h[ix])
def load(s):
    if s[0] == 'ap':
        p = glob.glob(f'{DL}/apollo/{s[1]}/*.obj')[0]; bpy.ops.wm.obj_import(filepath=p); o = bpy.context.selected_objects[0]
        img = glob.glob(f'{DL}/apollo/{s[1]}/*.jpg')[0]; nrm = None
    else:
        d = f'{DL}/ph/{s[1]}'; bpy.ops.import_scene.gltf(filepath=f'{d}/{s[1]}.gltf'); os_ = [o for o in bpy.context.selected_objects if o.type == 'MESH']; o = join(os_)
        g = json.load(open(f'{d}/{s[1]}.gltf')); m = g['materials'][0]; ti = lambda i: d + '/' + g['images'][g['textures'][i].get('source', 0)]['uri']
        img = ti(m['pbrMetallicRoughness']['baseColorTexture']['index']); nrm = ti(m['normalTexture']['index'])
    M = o.matrix_world.copy(); o.parent = None; o.matrix_world = Matrix(); o.data.transform(M)
    o.data.uv_layers[0].name = 'src'; return o, img, nrm
def meanlum(path):
    from PIL import Image
    a = np.asarray(Image.open(path).convert('RGB').resize((256, 256)), float) / 255; a = a ** 2.2; l = a @ [0.2126, 0.7152, 0.0722]; l = l[l > 0.004]; return float(np.median(l))
def rockmat(name, kind, img, nrm, seed):
    m = Mat(name); P = m.obj(); lum = m.bw(m.img(img)) if img else m.ramp(m.noise(P, 6, 8, 0.65), 0.2, 0.8, 0.5, 1.5)
    k = m.math('DIVIDE', lum, meanlum(img)) if img else lum
    k = m.math('MINIMUM', k, 2.6); fine = m.noise(P, 60, 6, 0.7); big = m.noise(P, 2.3, 4, 0.6); nz = m.nz(); cav = m.ao(0.12); edge = m.edge(0.03)
    N = None
    if nrm: x = m.n('NormalMap', uv_map='src'); m.L(m.img(nrm, cs='Non-Color'), x.inputs[1]); N = x.outputs[0]
    up = m.ramp(m.add(m.add(nz, m.mul(m.math('SUBTRACT', fine, 0.5), 0.9)), m.mul(m.math('SUBTRACT', big, 0.5), 1.2)), 0.45, 0.95)
    if kind == 'lunar':
        # albedo 0.10-0.18, micrometeorite-gardened coating, fine dust caught on top and in cavities
        t = m.math('POWER', k, 0.55); a = m.mix(big, (0.105, 0.100, 0.092), (0.165, 0.158, 0.146)); c = m.mix(1.0, a, _g(m, t), 'MULTIPLY')
        dust = m.math('MAXIMUM', m.mul(up, 0.75), m.ramp(cav, 0.75, 0.35, 0, 0.7)); c = m.mix(dust, c, (0.118, 0.112, 0.103)); c = m.mix(m.mul(edge, 0.5), c, (0.21, 0.205, 0.195))
        r = 0.96; h = m.add(m.mul(k, 0.4), m.mul(fine, 0.6)); b = 0.006
        zap = m.vor(P, 26); h = m.math('SUBTRACT', h, m.mul(m.ramp(zap, 0.22, 0.05), 0.9))
    elif kind == 'basalt':
        t = m.math('POWER', k, 0.7); a = m.mix(big, (0.034, 0.033, 0.034), (0.070, 0.064, 0.060)); c = m.mix(1.0, a, _g(m, t), 'MULTIPLY')
        c = m.mix(m.mul(up, 0.30), c, (0.10, 0.093, 0.085)); c = m.mix(m.mul(edge, 0.35), c, (0.12, 0.115, 0.11)); r = m.fmix(up, 0.72, 0.95); h = m.add(m.mul(k, 0.5), m.mul(fine, 0.5)); b = 0.006
    elif kind == 'mars':
        # fresh faces brown-grey, oxidised rind rust, bright tan airfall dust on top + cavities; iron-varnish on some
        t = m.math('POWER', k, 0.8); dk = (seed % 3 == 0); a = m.mix(m.ramp(big, 0.35, 0.65), (0.072, 0.056, 0.047) if dk else (0.105, 0.066, 0.046), (0.125, 0.085, 0.062) if dk else (0.200, 0.105, 0.060)); c = m.mix(1.0, a, _g(m, t), 'MULTIPLY')
        s = m.xyz(P); lay = m.noise(m.map(P, (1.2, 1.2, 16)), 1.0, 5, 0.6); c = m.mix(m.ramp(lay, 0.5, 0.72, 0, 0.45), c, (0.24, 0.145, 0.088))
        c = m.mix(m.ramp(m.noise(P, 14, 4), 0.62, 0.72, 0, 0.5), c, (0.075, 0.056, 0.048)); c = m.mix(m.mul(edge, 0.35), c, (0.30, 0.20, 0.13))
        da = (.9, .45, .75, .30, .85, .55, .25, .5)[seed % 8]; dust = m.math('MAXIMUM', m.mul(up, da), m.ramp(cav, 0.7, 0.3, 0, 0.6 * da + .1)); c = m.mix(dust, c, (0.335, 0.170, 0.083)); r = m.fmix(dust, 0.82, 0.98); h = m.add(m.mul(k, 0.45), m.mul(fine, 0.5)); b = 0.007
        h = m.add(h, m.mul(lay, 0.8))
    elif kind == 'ice':
        t = m.math('POWER', k, 0.35); a = m.mix(m.ramp(big, 0.35, 0.65), (0.36, 0.48, 0.57), (0.64, 0.72, 0.77)); c = m.mix(1.0, a, _g(m, t), 'MULTIPLY')
        cr = m.vor(m.add_v(P, 0.25), 3.2, 'DISTANCE_TO_EDGE'); c = m.mix(m.ramp(cr, 0.035, 0.0, 0, 0.55), c, (0.86, 0.90, 0.93)); c = m.mix(m.ramp(cav, 0.8, 0.3, 0, 0.55), c, (0.23, 0.40, 0.52))
        c = m.mix(m.mul(up, 0.9), c, (0.86, 0.885, 0.90)); c = m.mix(m.mul(edge, 0.6), c, (0.88, 0.92, 0.94)); r = m.fmix(up, m.ramp(fine, 0.3, 0.7, 0.22, 0.55), 0.92); h = m.add(m.mul(k, 0.25), m.mul(fine, 0.4)); b = 0.006
    elif kind == 'chaos':
        # Europa chaos raft: bright water-ice face, blue depth, reddish-brown salt/sulphate stain creeping up from the base and along bands
        z = m.xyz(P)[2]; band = m.noise(m.map(P, (0.7, 0.7, 9)), 1.0, 5, 0.6); a = m.mix(m.ramp(big, 0.35, 0.65), (0.34, 0.45, 0.52), (0.60, 0.67, 0.70)); a = m.mix(m.ramp(band, 0.50, 0.62, 0, 0.6), a, (0.27, 0.38, 0.46))
        cr = m.vor(m.add_v(P, 0.3), 2.6, 'DISTANCE_TO_EDGE'); a = m.mix(m.ramp(cr, 0.03, 0.0, 0, 0.6), a, (0.88, 0.91, 0.93))
        st = m.add(m.math('SUBTRACT', 0.30, z), m.mul(m.math('SUBTRACT', big, 0.5), 0.9)); a = m.mix(m.ramp(st, 0.0, 0.40, 0, 0.8), a, (0.30, 0.175, 0.105)); a = m.mix(m.ramp(cav, 0.75, 0.3, 0, 0.5), a, (0.25, 0.27, 0.28))
        c = m.mix(m.mul(up, 0.7), a, (0.74, 0.74, 0.72)); c = m.mix(m.mul(edge, 0.5), c, (0.9, 0.92, 0.93)); r = m.fmix(up, m.ramp(fine, 0.3, 0.7, 0.25, 0.6), 0.9); h = m.add(m.mul(band, 0.8), m.mul(fine, 0.35)); b = 0.007
    else:  # titan: water-ice cobble under orange tholin film, darker damp foot, pale rubbed top
        z = m.xyz(P)[2]; a = m.mix(m.ramp(big, 0.3, 0.7), (0.205, 0.130, 0.070), (0.330, 0.225, 0.130)); a = m.mix(m.ramp(fine, 0.4, 0.75, 0, 0.35), a, (0.42, 0.31, 0.20))
        sp = m.ramp(m.noise(P, 22, 5), 0.6, 0.72, 0, 0.5); a = m.mix(sp, a, (0.13, 0.080, 0.045)); c = m.mix(m.mul(up, 0.45), a, (0.40, 0.28, 0.165))
        c = m.mix(m.ramp(z, 0.13, 0.02, 0, 0.75), c, (0.095, 0.056, 0.030)); r = m.fmix(m.ramp(z, 0.16, 0.03), m.ramp(fine, 0.3, 0.7, 0.62, 0.85), 0.35); h = m.add(m.mul(fine, 0.4), m.mul(m.noise(P, 9, 5), 0.8)); b = 0.006
    return m.done(c, r, 0.0, height=h, bump=b, normal=N)
def _g(m, f): x = m.n('CombineColor'); [m.L(f, i) for i in x.inputs]; return x.outputs[0]
def _av(m, P, amt):  # warp coordinates for irregular cracks
    n = m.n('TexNoise'); m.L(P, n.inputs['Vector']); n.inputs['Scale'].default_value = 2.5; n.inputs['Detail'].default_value = 5; x = m.n('Mix', data_type='VECTOR'); x.inputs[0].default_value = amt; m.L(P, x.inputs[4]); m.L(n.outputs[1], x.inputs[5]); return x.outputs[1]
Mat.add_v = _av
from gens import *
SETS = dict(
    lunar=('rocks_lunar', [(AP('12019-0'), {}), (AP('14316-0'), {}), (AP('14321-1404'), {}), (AP('67016-2'), {}), (PH('moon_rock_02'), {}), (PH('moon_rock_07'), {}), (PH('moon_rock_06'), {}), (AP('60639-0'), {})]),
    basalt=('rocks_basalt', [(AP('15016-0'), {}), (AP('15556-0'), {}), (AP('70017-8'), {}), (AP('70175-0'), {}), (AP('12019-0'), dict(rot=(0.5, 0, 1))), (PH('namaqualand_boulder_05'), {}), (PH('boulder_01'), {})]),
    mars=('rocks_mars', [(PH('boulder_01'), dict(sit=False)), (PH('namaqualand_boulder_03'), dict(sit=False)), (PH('namaqualand_boulder_05'), dict(sit=False)), (PH('namaqualand_boulder_06'), dict(sit=False)), (PH('moon_rock_01'), dict(scale=(1, 1, .8))), (PH('namaqualand_boulder_04'), dict(scale=(1, 1, .55))), (AP('70017-8'), {}), (PH('rock_07'), {})]),
    ice=('rocks_ice', [(AP('14321-1404'), {}), (AP('60639-0'), {}), (AP('67016-2'), dict(rot=(.4, 0, 0))), (PH('boulder_01'), {}), (PH('moon_rock_05'), {}), (PH('moon_rock_03'), {}), (PH('namaqualand_boulder_06'), {})]),
    titan=('titan_cobbles', [(('gen', cobble, 11 + i), {}) for i in range(8)]),
    chaos=('ice_blocks_chaos', [(('gen', lambda s: chaos_block(s, SL[s - 40]), 40 + i), dict(sit=False)) for i in range(7)]))
SL = [.42, .3, .55, .24, .7, .38, .2]
name, items = SETS[SET]; hi = []; l0 = []; l1 = []
for i, (s, k) in enumerate(items):
    if s[0] == 'gen': o = s[1](s[2]); img = nrm = None
    else: o, img, nrm = load(s)
    o = finish(o, **k, sink={'titan': .12, 'chaos': .1}.get(SET, .05))
    mt = rockmat('hi%d' % i, SET, img, nrm, i); o.data.materials.clear(); o.data.materials.append(mt); o.data.polygons.foreach_set('material_index', np.zeros(len(o.data.polygons), np.int32)); o.name = 'hi%d' % i
    a = dup(o, 'rock_%d' % i); drop_uv([a], ())
    bm = bmesh.new(); bm.from_mesh(a.data); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=2e-4); bm.to_mesh(a.data); bm.free()
    src_ = dup(a, 'src_'); decimate(a, 1490)
    if ntris(a) > 1500:   # scans made of many loose shells do not collapse: close them with a voxel skin first
        bpy.data.objects.remove(a); a = src_; select([a]); a.data.remesh_voxel_size = .022; bpy.ops.object.voxel_remesh(); decimate(a, 1490); snap(a, o); a.name = 'rock_%d' % i
    else: bpy.data.objects.remove(src_)
    b = dup(a, 'rock_%d_lod1' % i)
    if SET != 'x':   # watertight voxel shell first, otherwise collapse stalls on scan borders
        select([b]); b.data.remesh_voxel_size = .045; bpy.ops.object.voxel_remesh(); decimate(b, 148); snap(b, o)
    for x in (a, b): x.data.shade_smooth()
    hi.append(o); l0.append(a); l1.append(b); log(i, s[1] if s[0] != 'gen' else 'gen', ntris(o), ntris(a), ntris(b))
unwrap(l0, angle=66, margin=0.006, region=(0, .15, 1, 1)); [unwrap([b], angle=75, margin=0.03, region=(i / len(l1) + .004, .006, (i + 1) / len(l1) - .004, .142)) for i, b in enumerate(l1)]; im = None
for group, ext in ((l0, .05), (l1, .12)):
    for a, h in zip(group, hi):
        for o in hi + l0 + l1: o.hide_render = o not in (a, h)
        im = bake([a], name, SIZE, samples=(3, 3, 5), images=im or dict(color=new_image(name + '_color', SIZE), orm=new_image(name + '_orm', SIZE // 2, False), normal=new_image(name + '_normal', SIZE, False)), clear=False, sources=[h], extrusion=ext, maxd=ext * 2.5, margin=6)
for k, v in im.items(): save(v, f'{TMP}/{name}_{k}.png')
fin = pbr(name, im['color'], im['orm'], im['normal']); assign(l0 + l1, fin)
for h in hi: bpy.data.objects.remove(h)
for o in l0 + l1: o.hide_render = False
export(name, q=82, nq=85)
