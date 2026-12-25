"""Shared Blender (bpy 5.x) helpers for the ECHOLOT prop pipeline.
Run scripts from tools/props: `nice /opt/bl/bin/python build_x.py`."""
import bpy, bmesh, math, os, sys, subprocess, json, time
import numpy as np
from mathutils import Vector, Matrix, Euler
from scipy.spatial import cKDTree

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, '..', '..'))
OUT = os.path.join(ROOT, 'public', 'assets', 'props')
WORK = os.environ.get('PROPS_WORK', os.path.join(HERE, '.work'))
DL = os.path.join(WORK, 'dl')
TMP = os.path.join(WORK, 'out')
os.makedirs(TMP, exist_ok=True)
T0 = time.time()
def log(*a): print('[%6.1fs]' % (time.time() - T0), *a, flush=True)

# ------------------------------------------------------------------ noise
_rng = np.random.RandomState(7)
_P = _rng.permutation(256); _P = np.concatenate([_P, _P, _P, _P])
_g = _rng.normal(size=(256, 3)); _G = _g / np.linalg.norm(_g, axis=1, keepdims=True)
def perlin(p):
    p = np.asarray(p, float); i = np.floor(p).astype(np.int64); f = p - i; i &= 255
    u = f * f * f * (f * (f * 6 - 15) + 10); r = 0
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                h = _P[_P[_P[(i[:, 0] + dx) & 255] + ((i[:, 1] + dy) & 255)] + ((i[:, 2] + dz) & 255)]
                d = f - np.array([dx, dy, dz])
                w = (u[:, 0] if dx else 1 - u[:, 0]) * (u[:, 1] if dy else 1 - u[:, 1]) * (u[:, 2] if dz else 1 - u[:, 2])
                r = r + w * np.einsum('ij,ij->i', _G[h], d)
    return r * 1.6
def fbm(p, oct=5, lac=2.03, gain=0.5, ridged=False, seed=0.0):
    p = np.asarray(p, float) + seed * 17.31; a = 1.0; s = 0; n = 0
    for _ in range(oct):
        v = perlin(p)
        if ridged: v = 1 - 2 * np.abs(v)
        s = s + a * v; n += a; a *= gain; p = p * lac + 11.7
    return s / n
def worley(p, seed=0, jitter=1.0, k=2):
    """F1..Fk distances and id of the nearest cell (unit cells)."""
    p = np.asarray(p, float); lo = np.floor(p.min(0)) - 2; hi = np.ceil(p.max(0)) + 2
    g = np.stack(np.meshgrid(*[np.arange(l, h) for l, h in zip(lo, hi)], indexing='ij'), -1).reshape(-1, 3)
    r = np.random.RandomState(seed); pts = g + 0.5 + (r.rand(*g.shape) - 0.5) * jitter
    d, ix = cKDTree(pts).query(p, k=k); return d, ix, pts
def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)

# ------------------------------------------------------------------ scene / mesh
def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    s = bpy.context.scene; s.render.engine = 'CYCLES'; s.cycles.device = 'CPU'
    s.render.threads_mode = 'FIXED'; s.render.threads = int(os.environ.get('THREADS', '3'))
    s.view_settings.view_transform = 'Standard'
    return s
def link(o, parent=None):
    if o.name not in bpy.context.scene.collection.objects: bpy.context.scene.collection.objects.link(o)
    if parent: o.parent = parent
    return o
def mesh(name, v, f, mat=None, parent=None, smooth_=False, uv=None):
    m = bpy.data.meshes.new(name); m.from_pydata([tuple(map(float, x)) for x in v], [], [tuple(map(int, x)) for x in f]); m.update()
    if uv is not None:
        l = m.uv_layers.new(name='src'); l.data.foreach_set('uv', np.asarray(uv, np.float32).ravel())
    if mat: m.materials.append(mat)
    if smooth_: m.shade_smooth()
    return link(bpy.data.objects.new(name, m), parent)
def tri_mesh(name, v, f, mat=None, parent=None, smooth_=True):
    """fast triangle mesh from numpy"""
    m = bpy.data.meshes.new(name); v = np.asarray(v, np.float32); f = np.asarray(f, np.int32); n = f.shape[1]
    m.vertices.add(len(v)); m.vertices.foreach_set('co', v.ravel())
    m.loops.add(f.size); m.loops.foreach_set('vertex_index', f.ravel())
    m.polygons.add(len(f)); m.polygons.foreach_set('loop_start', np.arange(0, f.size, n, dtype=np.int32))
    m.update(calc_edges=True); m.validate()
    if smooth_: m.shade_smooth()
    if mat: m.materials.append(mat)
    return link(bpy.data.objects.new(name, m), parent)
def empty(name, loc=(0, 0, 0), rot=None, parent=None):
    o = bpy.data.objects.new(name, None); o.empty_display_size = 0.1; o.location = loc
    if rot is not None:
        if isinstance(rot, Matrix): o.rotation_mode = 'QUATERNION'; o.rotation_quaternion = rot.to_quaternion()
        else: o.rotation_euler = rot
    return link(o, parent)
def verts(o):
    a = np.empty(len(o.data.vertices) * 3, np.float32); o.data.vertices.foreach_get('co', a); return a.reshape(-1, 3).astype(float)
def set_verts(o, v):
    o.data.vertices.foreach_set('co', np.asarray(v, np.float32).ravel()); o.data.update()
def vnormals(o):
    a = np.empty(len(o.data.vertices) * 3, np.float32); o.data.vertices.foreach_get('normal', a); return a.reshape(-1, 3).astype(float)
def tris(o):
    o.data.calc_loop_triangles(); a = np.empty(len(o.data.loop_triangles) * 3, np.int32); o.data.loop_triangles.foreach_get('vertices', a); return a.reshape(-1, 3)
def ntris(o): o.data.calc_loop_triangles(); return len(o.data.loop_triangles)

def xf(o, loc=(0, 0, 0), rot=(0, 0, 0), scale=(1, 1, 1)):
    """bake a transform into mesh data"""
    M = Matrix.Translation(loc) @ (rot.to_4x4() if isinstance(rot, Matrix) else Euler(rot).to_matrix().to_4x4()) @ Matrix.Diagonal((*scale, 1))
    o.data.transform(M); o.data.update(); return o
def box(name, size, loc=(0, 0, 0), mat=None, parent=None, rot=(0, 0, 0), bevel=0, seg=1, taper=None):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1)
    for v in bm.verts:
        v.co = Vector((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2]))
        if taper and v.co.z > 0: v.co.x *= taper[0]; v.co.y *= taper[1]
    if bevel: bmesh.ops.bevel(bm, geom=bm.edges[:], offset=bevel, segments=seg, profile=0.6, affect='EDGES')
    return _bm(name, bm, mat, parent, loc, rot)
def _bm(name, bm, mat, parent, loc=(0, 0, 0), rot=(0, 0, 0), smooth_=False):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    m = bpy.data.meshes.new(name); bm.to_mesh(m); bm.free()
    if mat: m.materials.append(mat)
    o = link(bpy.data.objects.new(name, m), parent); xf(o, loc, rot)
    if smooth_: smooth_angle(o)
    return o
def smooth_angle(o, deg=35):
    m = o.data; m.shade_smooth(); 
    bm = bmesh.new(); bm.from_mesh(m); a = math.radians(deg)
    for e in bm.edges:
        e.smooth = not (len(e.link_faces) == 2 and e.calc_face_angle(0) > a)
    bm.to_mesh(m); bm.free(); return o
def frame(d, up=(0, 0, 1)):
    """rotation matrix whose local Z points along d"""
    d = Vector(d).normalized(); u = Vector(up)
    if abs(d.dot(u)) > 0.99: u = Vector((1, 0, 0))
    x = u.cross(d).normalized(); y = d.cross(x); return Matrix((x, y, d)).transposed()
def lathe(name, prof, n=24, mat=None, parent=None, loc=(0, 0, 0), axis=(0, 0, 1), arc=1.0, smooth_=True, phase=0):
    """prof: list of (r,z)"""
    v = []; f = []; prof = list(prof); full = arc >= 0.9999; nn = n if full else n + 1
    for i in range(nn):
        a = 2 * math.pi * arc * i / n + phase
        for r, z in prof: v.append((r * math.cos(a), r * math.sin(a), z))
    m = len(prof)
    for i in range(n):
        j = (i + 1) % nn
        for k in range(m - 1): f.append((i * m + k, j * m + k, j * m + k + 1, i * m + k + 1))
    bm = bmesh.new(); vs = [bm.verts.new(x) for x in v]
    for q in f:
        try: bm.faces.new([vs[i] for i in q])
        except ValueError: pass
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.dissolve_degenerate(bm, dist=1e-6, edges=bm.edges)
    return _bm(name, bm, mat, parent, loc, frame(axis), smooth_)
def cyl(name, p0, p1, r, mat=None, parent=None, n=12, r2=None, cap=True):
    p0 = Vector(p0); p1 = Vector(p1); L = (p1 - p0).length; r2 = r if r2 is None else r2
    pr = [(r, 0), (r2, L)]
    if cap: pr = [(0, 0)] + pr + [(0, L)]
    return lathe(name, pr, n, mat, parent, p0, p1 - p0)
def tube(name, pts, r, mat=None, parent=None, n=8, closed=False, cap=True, sub=0):
    """round tube along a polyline (parallel transport); sub = catmull subdivisions"""
    P = [Vector(p) for p in pts]
    if sub:
        Q = []; N = len(P)
        for i in range(N - 1 + closed):
            g = lambda k: P[k % N] if closed else P[min(max(k, 0), N - 1)]
            a, b, c, d = g(i - 1), g(i), g(i + 1), g(i + 2)
            for s in range(sub):
                t = s / sub
                Q.append(0.5 * ((2 * b) + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
        if not closed: Q.append(P[-1])
        P = Q
    N = len(P); rr = r if hasattr(r, '__len__') else [r] * N
    if len(rr) != N: rr = np.interp(np.linspace(0, 1, N), np.linspace(0, 1, len(rr)), rr)
    v = []; f = []; prev = None
    for i in range(N):
        a = P[(i - 1) % N] if (closed or i) else P[0]; b = P[(i + 1) % N] if (closed or i < N - 1) else P[-1]
        t = (b - a).normalized()
        if prev is None: x = frame(t).col[0]
        else: x = (prev - t * prev.dot(t)).normalized()
        prev = x; y = t.cross(x)
        for k in range(n):
            q = 2 * math.pi * k / n; v.append(P[i] + (x * math.cos(q) + y * math.sin(q)) * rr[i])
    for i in range(N - 1 + closed):
        j = (i + 1) % N
        for k in range(n): f.append((i * n + k, i * n + (k + 1) % n, j * n + (k + 1) % n, j * n + k))
    if cap and not closed: f.append(tuple(range(n))[::-1]); f.append(tuple((N - 1) * n + k for k in range(n)))
    o = mesh(name, v, f, mat, parent); return smooth_angle(o, 50)
def join(objs, name=None):
    objs = [o for o in objs if o]
    bpy.context.view_layer.update()
    for o in list(bpy.context.view_layer.objects):
        if o: o.select_set(False)
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1: bpy.ops.object.join()
    o = objs[0]
    if name: o.name = name; o.data.name = name
    return o
def select(objs):
    bpy.context.view_layer.update()
    for o in list(bpy.context.view_layer.objects):
        if o: o.select_set(False)
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
def decimate(o, target):
    n = ntris(o)
    if n <= target: return o
    select([o]); m = o.modifiers.new('d', 'DECIMATE'); m.ratio = target / n * 0.995; m.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier='d'); return o
def dup(o, name):
    d = o.copy(); d.data = o.data.copy(); d.name = name; d.data.name = name; return link(d)
def foil(name, corners, nu, nv, mat, parent=None, amp=0.012, freq=6.0, seed=0, pin=True, pillow=0, bulge=0.0):
    """crinkled blanket patch over a quad (4 corners ccw), displaced along the normal, edges pinned"""
    c = [np.array(x, float) for x in corners]; U, V = np.meshgrid(np.linspace(0, 1, nu + 1), np.linspace(0, 1, nv + 1), indexing='ij'); u = U.ravel()[:, None]; v = V.ravel()[:, None]
    p = (c[0] * (1 - u) + c[1] * u) * (1 - v) + (c[3] * (1 - u) + c[2] * u) * v
    n = np.cross(c[1] - c[0], c[3] - c[0]); n /= np.linalg.norm(n)
    d, ix, pts = worley(p * freq + seed * 9.1, seed=seed, k=3)
    d2 = worley(p * freq * 2.3 + seed * 3.3, seed=seed + 1, k=2)[0]
    h = (d[:, 0] - 0.45) * 1.0 + 0.42 * (d2[:, 0] - .45) + 0.8 * fbm(p * freq * 0.45, 2, seed=seed + 3) + (bulge / amp * np.abs(np.sin(np.pi * v[:, 0] * pillow)) ** .7 if pillow else 0)
    e = np.minimum.reduce([u[:, 0], 1 - u[:, 0], v[:, 0], 1 - v[:, 0]]); w = smooth(0, 0.07, e) if pin else 1
    p = p + n * ((h * amp + amp * 0.9) * w)[:, None]
    q = lambda i, j: i * (nv + 1) + j
    f = [(q(i, j), q(i + 1, j), q(i + 1, j + 1), q(i, j + 1)) for i in range(nu) for j in range(nv)]
    return mesh(name, p, f, mat, parent)

# ------------------------------------------------------------------ materials
class Mat:
    """tiny node DSL; subclasses of values are node sockets or floats"""
    def __init__(s, name):
        s.m = bpy.data.materials.new(name); s.m.use_nodes = True; s.t = s.m.node_tree; s.t.nodes.clear(); s.out = {}
        s.o = s.n('OutputMaterial'); s.e = s.n('Emission')
    def n(s, t, **k):
        x = s.t.nodes.new('ShaderNode' + t)
        for a, b in k.items(): setattr(x, a, b)
        return x
    def L(s, a, sock):
        if hasattr(a, 'is_output'): s.t.links.new(a, sock)
        else:
            try: sock.default_value = a
            except Exception: sock.default_value = (*a, 1) if len(a) == 3 else a[:3]
    def math(s, op, a, b=0.0, c=0.0, clamp=False):
        x = s.n('Math', operation=op, use_clamp=clamp)
        for v, k in zip((a, b, c), x.inputs): s.L(v, k)
        return x.outputs[0]
    def add(s, a, b): return s.math('ADD', a, b)
    def mul(s, a, b): return s.math('MULTIPLY', a, b)
    def mix(s, f, a, b, blend='MIX'):
        x = s.n('Mix', data_type='RGBA', blend_type=blend, clamp_factor=True); s.L(f, x.inputs[0])
        s.L(a if hasattr(a, 'is_output') or not np.isscalar(a) else (a, a, a, 1), x.inputs[6]); s.L(b if hasattr(b, 'is_output') or not np.isscalar(b) else (b, b, b, 1), x.inputs[7]); return x.outputs[2]
    def fmix(s, f, a, b):
        x = s.n('Mix', data_type='FLOAT', clamp_factor=True); s.L(f, x.inputs[0]); s.L(a, x.inputs[2]); s.L(b, x.inputs[3]); return x.outputs[0]
    def pos(s): return s.n('NewGeometry').outputs['Position']
    def obj(s): return s.n('TexCoord').outputs['Object']
    def nz(s):
        g = s.n('NewGeometry'); x = s.n('SeparateXYZ'); s.L(g.outputs['Normal'], x.inputs[0]); return x.outputs[2]
    def xyz(s, v):
        x = s.n('SeparateXYZ'); s.L(v, x.inputs[0]); return x.outputs
    def map(s, v, scale=(1, 1, 1), loc=(0, 0, 0), rot=(0, 0, 0)):
        x = s.n('Mapping'); s.L(v, x.inputs[0]); x.inputs['Scale'].default_value = scale; x.inputs['Location'].default_value = loc; x.inputs['Rotation'].default_value = rot; return x.outputs[0]
    def noise(s, v, scale=5, detail=4, rough=0.55, dist=0.0, type='FBM'):
        x = s.n('TexNoise', noise_type=type); s.L(v, x.inputs['Vector']); x.inputs['Scale'].default_value = scale; x.inputs['Detail'].default_value = detail; x.inputs['Roughness'].default_value = rough; x.inputs['Distortion'].default_value = dist; return x.outputs[0]
    def vor(s, v, scale=5, feature='F1', rand=1.0, out=0):
        x = s.n('TexVoronoi', feature=feature); s.L(v, x.inputs['Vector']); x.inputs['Scale'].default_value = scale; x.inputs['Randomness'].default_value = rand; return x.outputs[out]
    def ramp(s, f, lo, hi, a=0.0, b=1.0):
        x = s.n('MapRange', interpolation_type='SMOOTHSTEP'); s.L(f, x.inputs[0])
        for i, v in enumerate((lo, hi, a, b)): x.inputs[i + 1].default_value = v
        return x.outputs[0]
    def ao(s, dist=0.1, inside=False, only_local=False):
        x = s.n('AmbientOcclusion', samples=5, inside=inside, only_local=only_local); x.inputs['Distance'].default_value = dist; return x.outputs['AO']
    def edge(s, r=0.006):
        """1 on convex edges (via inside-AO)"""
        a = s.ao(r, inside=True); return s.math('SUBTRACT', 1.0, a)
    def img(s, path, uv=None, scale=None, cs='sRGB', interp='Linear', box=None, ext='REPEAT'):
        x = s.n('TexImage', interpolation=interp, extension=ext); x.image = path if not isinstance(path, str) else bpy.data.images.load(path, check_existing=True); x.image.colorspace_settings.name = cs
        if box: x.projection = 'BOX'; x.projection_blend = box
        v = uv if uv is not None else s.uv()
        if scale: v = s.map(v, (scale,) * 3 if np.isscalar(scale) else scale)
        s.L(v, x.inputs[0]); return x.outputs[0]
    def uv(s, name='src'): return s.n('UVMap', uv_map=name).outputs[0]
    def attr(s, name, vec=False):
        x = s.n('Attribute', attribute_name=name); return x.outputs[0 if vec else 2]
    def bw(s, c):
        x = s.n('RGBToBW'); s.L(c, x.inputs[0]); return x.outputs[0]
    def hsv(s, c, h=0.5, sat=1.0, v=1.0):
        x = s.n('HueSaturation'); s.L(h, x.inputs[0]); s.L(sat, x.inputs[1]); s.L(v, x.inputs[2]); s.L(c, x.inputs['Color']); return x.outputs[0]
    def done(s, color, rough=0.5, metal=0.0, height=None, bump=0.01, emit=(0, 0, 0, 1), bevel=0.0, normal=None, alpha=None):
        """height in metres when bump==1"""
        nrm = None
        if bevel:
            b = s.n('Bevel', samples=4); b.inputs[0].default_value = bevel; nrm = b.outputs[0]
            if normal is not None: s.L(normal, b.inputs[1])
        elif normal is not None: nrm = normal
        if height is not None:
            b = s.n('Bump'); b.inputs['Strength'].default_value = 1.0; b.inputs['Distance'].default_value = bump; s.L(height, b.inputs['Height'])
            if nrm is not None: s.L(nrm, b.inputs['Normal'])
            nrm = b.outputs[0]
        p = s.n('BsdfPrincipled'); s.L(color, p.inputs['Base Color']); s.L(rough, p.inputs['Roughness']); s.L(metal, p.inputs['Metallic'])
        if nrm is not None: s.L(nrm, p.inputs['Normal'])
        c = s.n('CombineColor'); s.L(s.ao(0.25), c.inputs[0]); s.L(rough, c.inputs[1]); s.L(metal, c.inputs[2])
        s.p = p; s.sock = dict(EMIT_color=color, EMIT_orm=c.outputs[0], EMIT_emit=emit, bsdf=p.outputs[0]); s.L(p.outputs[0], s.o.inputs[0])
        s.L(emit, p.inputs['Emission Color']); p.inputs['Emission Strength'].default_value = 1.0
        s.m['_mat'] = 1; Mat.reg[s.m.name] = s; return s.m
    def mode(s, what):
        if what == 'bsdf': s.L(s.sock['bsdf'], s.o.inputs[0]); return
        v = s.sock['EMIT_' + what]
        if hasattr(v, 'is_output'): s.t.links.new(v, s.e.inputs[0])
        else:
            for l in list(s.e.inputs[0].links): s.t.links.remove(l)
            s.e.inputs[0].default_value = (v, v, v, 1) if np.isscalar(v) else tuple(v)[:3] + (1,)
        s.t.links.new(s.e.outputs[0], s.o.inputs[0])
Mat.reg = {}

# ------------------------------------------------------------------ uv + bake
def unwrap(objs, name='atlas', angle=50, margin=0.004, region=None, method='smart', scale_by=None, boost=None):
    for o in objs:
        if name not in o.data.uv_layers: o.data.uv_layers.new(name=name)
        o.data.uv_layers.active = o.data.uv_layers[name]
        o.data.uv_layers[name].active_render = True
    select(objs); bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(angle), island_margin=margin, area_weight=0.0, correct_aspect=False, scale_to_bounds=False)
    bpy.ops.uv.select_all(action='SELECT'); bpy.ops.uv.average_islands_scale()
    if scale_by:
        bpy.ops.object.mode_set(mode='OBJECT')
        for o in objs:
            k = scale_by.get(o.name, 1.0)
            if k != 1.0:
                l = o.data.uv_layers[name].data; a = np.empty(len(l) * 2, np.float32); l.foreach_get('uv', a); l.foreach_set('uv', a * k)
        select(objs); bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.select_all(action='SELECT')
    if boost:   # more texels for faces of given materials (labels are isolated islands)
        bpy.ops.object.mode_set(mode='OBJECT')
        for o in objs:
            l = o.data.uv_layers[name].data; a = np.empty(len(l) * 2, np.float32); l.foreach_get('uv', a); a = a.reshape(-1, 2); mi = np.empty(len(o.data.polygons), np.int32); o.data.polygons.foreach_get('material_index', mi); lt = np.empty(len(mi), np.int32); o.data.polygons.foreach_get('loop_total', lt)
            kk = np.array([boost.get(s_.material.name.split('.')[0], 1.0) for s_ in o.material_slots]); a *= np.repeat(kk[mi], lt)[:, None]; l.foreach_set('uv', a.ravel())
        select(objs); bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.select_all(action='SELECT')
    bpy.ops.uv.pack_islands(rotate=True, margin=margin, shape_method='CONCAVE' if sum(ntris(o) for o in objs) < 30000 else 'AABB', margin_method='FRACTION')
    bpy.ops.object.mode_set(mode='OBJECT')
    if True:   # normalise: pack_islands may overshoot 0..1
        x0, y0, x1, y1 = region or (0, 0, 1, 1); al = []
        for o in objs: l = o.data.uv_layers[name].data; a = np.empty(len(l) * 2, np.float32); l.foreach_get('uv', a); al.append(a.reshape(-1, 2))
        mx = np.concatenate(al).max(0); lo = np.concatenate(al).min(0); k = max(1.0, *(mx + min(margin, .004))); k = np.array([k, max(1.0, mx[1] + .002) if region else k])
        for o in objs:
            l = o.data.uv_layers[name].data; a = np.empty(len(l) * 2, np.float32); l.foreach_get('uv', a); a = a.reshape(-1, 2) / k
            a[:, 0] = x0 + a[:, 0] * (x1 - x0); a[:, 1] = y0 + a[:, 1] * (y1 - y0); l.foreach_set('uv', a.ravel())
def new_image(name, size, color=True, w=None):
    i = bpy.data.images.new(name, w or size, size, alpha=False, float_buffer=False); i.colorspace_settings.name = 'sRGB' if color else 'Non-Color'; return i
def _target(objs, img):
    for m in {s.material for o in objs for s in o.material_slots if s.material}:
        nt = m.node_tree; n = nt.nodes.get('_bake') or nt.nodes.new('ShaderNodeTexImage'); n.name = '_bake'; n.image = img
        for x in nt.nodes: x.select = False
        n.select = True; nt.nodes.active = n
def bake(objs, prefix, size=2048, passes=('color', 'orm', 'normal'), samples=(4, 8, 8), margin=8, clear=True, images=None, sources=None, extrusion=0.02, uv='atlas', orm_size=None, maxd=0.0):
    """bakes Mat() materials on objs (or from sources to objs) into atlas images; returns dict of images"""
    sc = bpy.context.scene; r = images or {}
    for o in objs: o.data.uv_layers.active = o.data.uv_layers[uv]; o.data.uv_layers[uv].active_render = True
    src = sources or objs
    mats = {s.material.name for o in src for s in o.material_slots if s.material}
    for p, sm in zip(passes, samples):
        if p not in r: r[p] = new_image(prefix + '_' + p, (orm_size or size) if p in ('orm',) else size, p in ('color', 'emit')); first = True
        else: first = clear and images is None
        _target(objs, r[p]); sc.cycles.samples = sm
        for n in mats:
            if n in Mat.reg: Mat.reg[n].mode('bsdf' if p == 'normal' else p)
        if sources:
            for o in bpy.context.view_layer.objects: o.select_set(False)
            for o in sources: o.select_set(True)
            objs[0].select_set(True); bpy.context.view_layer.objects.active = objs[0]
            assert len(objs) == 1
        else: select(objs)
        bpy.ops.object.bake(type='NORMAL' if p == 'normal' else 'EMIT', margin=margin, margin_type='EXTEND', use_clear=first, use_selected_to_active=bool(sources), cage_extrusion=extrusion, max_ray_distance=maxd, normal_space='TANGENT')
        log('baked', prefix, p)
    for n in mats:
        if n in Mat.reg: Mat.reg[n].mode('bsdf')
    return r
def save(img, path):
    img.filepath_raw = path; img.file_format = 'PNG'; img.save(); return path

def pbr(name, color=None, orm=None, normal=None, emit=None, uv='atlas', ouv=None, nscale=1.0, base=(1, 1, 1, 1), rough=None, metal=None, vcol=False, double=False, emit_strength=1.0, alpha=None, transmission=None, detail_uv=None):
    """final glTF material (images: bpy images or paths)"""
    m = bpy.data.materials.new(name); m.use_nodes = True; t = m.node_tree; N = t.nodes; p = N['Principled BSDF']; m.use_backface_culling = not double
    ld = lambda i, cs: (setattr(i, 'x', 0) if False else (i if not isinstance(i, str) else bpy.data.images.load(i, check_existing=True)))
    def tex(i, cs, uvn):
        x = N.new('ShaderNodeTexImage'); x.image = ld(i, cs); x.image.colorspace_settings.name = cs; u = N.new('ShaderNodeUVMap'); u.uv_map = uvn; t.links.new(u.outputs[0], x.inputs[0]); return x
    p.inputs['Base Color'].default_value = base
    if color:
        c = tex(color, 'sRGB', uv).outputs[0]; t.links.new(c, p.inputs['Base Color'])
    if rough is not None: p.inputs['Roughness'].default_value = rough
    if metal is not None: p.inputs['Metallic'].default_value = metal
    else: p.inputs['Metallic'].default_value = 0
    if orm:
        x = tex(orm, 'Non-Color', ouv or uv); s = N.new('ShaderNodeSeparateColor'); t.links.new(x.outputs[0], s.inputs[0])
        t.links.new(s.outputs[1], p.inputs['Roughness']); t.links.new(s.outputs[2], p.inputs['Metallic']); occlusion(m, s.outputs[0])
    if normal:
        x = tex(normal, 'Non-Color', uv); n = N.new('ShaderNodeNormalMap'); n.uv_map = uv; n.inputs[0].default_value = nscale; t.links.new(x.outputs[0], n.inputs[1]); t.links.new(n.outputs[0], p.inputs['Normal'])
    if emit: t.links.new(tex(emit, 'sRGB', uv).outputs[0], p.inputs['Emission Color']) if not isinstance(emit, tuple) else setattr(p.inputs['Emission Color'], 'default_value', emit); p.inputs['Emission Strength'].default_value = emit_strength
    if alpha is not None: p.inputs['Alpha'].default_value = alpha
    return m
def occlusion(m, sock):
    g = bpy.data.node_groups.get('glTF Material Output')
    if not g:
        g = bpy.data.node_groups.new('glTF Material Output', 'ShaderNodeTree'); g.interface.new_socket('Occlusion', in_out='INPUT', socket_type='NodeSocketFloat')
    n = m.node_tree.nodes.new('ShaderNodeGroup'); n.node_tree = g; m.node_tree.links.new(sock, n.inputs[0])
def occ_tex(m, img, uv):
    """add occlusion texture on another uv set"""
    t = m.node_tree; x = t.nodes.new('ShaderNodeTexImage'); x.image = img if not isinstance(img, str) else bpy.data.images.load(img, check_existing=True); x.image.colorspace_settings.name = 'Non-Color'
    u = t.nodes.new('ShaderNodeUVMap'); u.uv_map = uv; t.links.new(u.outputs[0], x.inputs[0]); s = t.nodes.new('ShaderNodeSeparateColor'); t.links.new(x.outputs[0], s.inputs[0]); occlusion(m, s.outputs[0])
def assign(objs, m):
    for o in objs: o.data.materials.clear(); o.data.materials.append(m); o.data.polygons.foreach_set('material_index', np.zeros(len(o.data.polygons), np.int32))
def drop_uv(objs, keep=('atlas',)):
    for o in objs:
        for n in [l.name for l in o.data.uv_layers if l.name not in keep]: o.data.uv_layers.remove(o.data.uv_layers[n])

def export(name, tex=2048, anim=False, vcol=False, q=88, extra=(), only=None, nq=92, simplify=False, sizes=None, attrs=False, trim=None):
    raw = os.path.join(TMP, name + '_raw.glb'); dst = os.path.join(OUT, name + '.glb')
    if only: 
        for o in bpy.context.view_layer.objects: o.select_set(o in only)
    bpy.ops.export_scene.gltf(filepath=raw, export_format='GLB', use_selection=bool(only), export_yup=True, export_apply=False, export_texcoords=True, export_normals=True, export_tangents=False,
        export_materials='EXPORT', export_image_format='AUTO', export_vertex_color='ACTIVE' if vcol else 'NONE', export_all_vertex_colors=False, export_animations=anim, export_animation_mode='NLA_TRACKS' if anim else 'ACTIVE_ACTIONS', export_extras=True, export_cameras=False, export_lights=False, export_attributes=attrs)
    compress(raw, dst, tex, q, nq, sizes, trim); log('exported', name, '%.2f MB' % (os.path.getsize(dst) / 1e6)); return dst
def compress(raw, dst, tex=2048, q=88, nq=92, sizes=None, simplify=None):
    with open(raw + '.json', 'w') as h: json.dump(dict(max=tex, q=q, nq=nq, sizes=sizes or {}, simplify=simplify or {}), h)   # lets `node pack.mjs raw out "$(cat raw.json)"` repack without Blender
    subprocess.run(['node', os.path.join(HERE, 'pack.mjs'), raw, dst, json.dumps(dict(max=tex, q=q, nq=nq, sizes=sizes or {}, simplify=simplify or {}))], check=True)

# ------------------------------------------------------------------ preview render (Cycles)
def render(path, cam, look, fov=45, sun=(1, 0.5, 0.6), sun_e=5.0, world=(0, 0, 0), size=(960, 540), spp=32, exposure=0.0):
    sc = bpy.context.scene; w = sc.world or bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True
    b = w.node_tree.nodes.get('Background') or w.node_tree.nodes.new('ShaderNodeBackground'); b.inputs[0].default_value = (*world, 1)
    c = bpy.data.cameras.new('c'); co = bpy.data.objects.new('c', c); link(co); c.angle = math.radians(fov); co.location = cam
    co.rotation_euler = (Vector(look) - Vector(cam)).to_track_quat('-Z', 'Y').to_euler(); sc.camera = co; c.clip_start = 0.01
    l = bpy.data.lights.new('s', 'SUN'); l.energy = sun_e; l.angle = 0.009; lo = bpy.data.objects.new('s', l); link(lo); lo.rotation_euler = Vector(sun).to_track_quat('Z', 'Y').to_euler()
    sc.render.resolution_x, sc.render.resolution_y = size; sc.cycles.samples = spp; sc.cycles.use_denoising = True; sc.render.filepath = path; sc.view_settings.view_transform = 'AgX'; sc.view_settings.exposure = exposure
    bpy.ops.render.render(write_still=True); sc.view_settings.view_transform = 'Standard'; sc.view_settings.exposure = 0
    bpy.data.objects.remove(co); bpy.data.objects.remove(lo); log('render', path)
def simplify_regions(o, regions, name=None):
    """regions: list of (bool mask per face, target tris). Shared borders stay locked, so the pieces weld back without cracks."""
    v = verts(o).astype(np.float32); f = tris(o); out = []
    for m, t in regions:
        g = f[m]; u, inv = np.unique(g.ravel(), return_inverse=True); a, b = os.path.join(TMP, 'sin_%d.bin' % os.getpid()), os.path.join(TMP, 'sout_%d.bin' % os.getpid())
        with open(a, 'wb') as h: h.write(np.array([len(u), len(g)], np.uint32).tobytes() + v[u].tobytes() + inv.astype(np.uint32).tobytes())
        subprocess.run(['node', os.path.join(HERE, 'simp.mjs'), a, b, str(int(t)), 'lock'], check=True); out.append(u[np.fromfile(b, np.uint32)].reshape(-1, 3)); os.remove(a); os.remove(b)
    f = np.concatenate(out); u, inv = np.unique(f.ravel(), return_inverse=True); n = name or o.name; bpy.data.objects.remove(o); return tri_mesh(n, v[u], inv.reshape(-1, 3))
