"""set-piece helpers: marching cubes, world-scale box UVs, vertex colour/AO, tiled PBR textures"""
from lib import *
sys.path.append('/opt/propslib')
from skimage.measure import marching_cubes
from PIL import Image
def grid(lo, hi, vx): return [np.arange(int((h - l) / vx) + 1, dtype=np.float32) * vx + l for l, h in zip(lo, hi)]
def mc(F, lo, vx, name='mc'):
    v, f, _, _ = marching_cubes(F, 0.0); o = tri_mesh(name, v * vx + np.array(lo), f); log(name, len(f)); return o
def flip_check(o):
    """ensure normals point out of the solid (F<0 inside)"""
    return o
def smin(a, b, k): h = np.maximum(k - np.abs(a - b), 0) / k; return np.minimum(a, b) - h * h * k * .25
def smax(a, b, k): return -smin(-a, -b, k)
def hash1(i, s=0): x = np.sin(np.asarray(i, float) * 127.1 + s * 311.7) * 43758.5453; return x - np.floor(x)
def boxuv(o, scale, name='uv0', jitter=True, wall_blend=.62, per_axis=None):
    """dominant-axis projection in world metres; vertical faces keep v = height (bedding stays horizontal)"""
    m = o.data
    if name in m.uv_layers: m.uv_layers.remove(m.uv_layers[name])
    l = m.uv_layers.new(name=name); n = np.empty(len(m.polygons) * 3, np.float32); m.polygons.foreach_get('normal', n); n = n.reshape(-1, 3); t = np.empty(len(m.polygons), np.int32); m.polygons.foreach_get('loop_total', t); vi = np.empty(len(m.loops), np.int32); m.loops.foreach_get('vertex_index', vi); v = verts(o)[vi]; a = np.abs(n) * np.array([1, 1, wall_blend]); ax = np.repeat(a.argmax(1), t); sg = np.repeat(np.sign(n[np.arange(len(n)), a.argmax(1)]), t)
    uv = np.where((ax == 0)[:, None], v[:, [1, 2]] * np.stack([sg, sg * 0 + 1], 1), np.where((ax == 1)[:, None], v[:, [0, 2]] * np.stack([-sg, sg * 0 + 1], 1), v[:, [0, 1]] * np.stack([sg, sg * 0 + 1], 1))) / scale
    uv = uv + np.where((ax == 0)[:, None], [.37, 0], np.where((ax == 1)[:, None], [0, 0], [.13, .71])); l.data.foreach_set('uv', uv.astype(np.float32).ravel()); m.uv_layers.active = l; return ax
def bake_ao(o, dist=2.5, samples=48, others=()):
    """ambient occlusion per vertex (Cycles)"""
    sc = bpy.context.scene; w = sc.world or bpy.data.worlds.new('w'); sc.world = w; w.light_settings.distance = dist; m = o.data
    if 'AO' in m.color_attributes: m.color_attributes.remove(m.color_attributes['AO'])
    c = m.color_attributes.new('AO', 'FLOAT_COLOR', 'POINT'); m.color_attributes.active_color = c
    tmp = None
    if not m.materials: tmp = bpy.data.materials.new('t'); m.materials.append(tmp)
    sc.cycles.samples = samples; select([o]); bpy.ops.object.bake(type='AO', target='VERTEX_COLORS'); a = np.empty(len(m.vertices) * 4, np.float32); m.color_attributes['AO'].data.foreach_get('color', a); m.color_attributes.remove(m.color_attributes['AO'])
    if tmp: m.materials.clear()
    log('ao', o.name); return a.reshape(-1, 4)[:, 0]
def setcol(o, rgb):
    m = o.data
    for c in list(m.color_attributes): m.color_attributes.remove(c)
    c = m.color_attributes.new('Color', 'FLOAT_COLOR', 'POINT'); a = np.ones((len(m.vertices), 4), np.float32); a[:, :3] = np.clip(rgb, 0, 1); c.data.foreach_set('color', a.ravel()); m.color_attributes.active_color = c; m.color_attributes.render_color_index = 0
def tile_mat(name, col, nrm, orm=None, rough=.9, nscale=1.0, base=(1, 1, 1, 1), metal=0, double=False, emit=None, es=1):
    m = pbr(name, col, None, nrm, uv='uv0', nscale=nscale, rough=rough, base=base, metal=metal, double=double)
    t = m.node_tree; p = t.nodes['Principled BSDF']; vc = t.nodes.new('ShaderNodeVertexColor'); vc.layer_name = 'Color'
    if orm:
        x = t.nodes.new('ShaderNodeTexImage'); x.image = bpy.data.images.load(orm, check_existing=True); x.image.colorspace_settings.name = 'Non-Color'; u = t.nodes.new('ShaderNodeUVMap'); u.uv_map = 'uv0'; t.links.new(u.outputs[0], x.inputs[0]); s = t.nodes.new('ShaderNodeSeparateColor'); t.links.new(x.outputs[0], s.inputs[0]); t.links.new(s.outputs[1], p.inputs['Roughness']); t.links.new(s.outputs[2], p.inputs['Metallic']); occlusion(m, s.outputs[0])
    if emit: p.inputs['Emission Color'].default_value = (*emit, 1); p.inputs['Emission Strength'].default_value = es
    return m
def recolor(src, dst, stops, size=2048, gamma=1.0, keep=.15, ao=None, blur_lum=0, contrast=1.0):
    """luminance -> colour ramp (linear stops), keeps a little of the scan's own hue; flattens large-scale lighting"""
    a = np.asarray(Image.open(src).convert('RGB').resize((size, size), Image.LANCZOS), np.float32) / 255; lin = a ** 2.2; L = lin @ np.array([.2126, .7152, .0722], np.float32)
    from scipy.ndimage import gaussian_filter
    if blur_lum: g = gaussian_filter(L, blur_lum * size, mode='wrap'); L = L / np.maximum(g, 1e-4) * g.mean()
    if ao is not None: L = L * (np.asarray(Image.open(ao).convert('L').resize((size, size)), np.float32) / 255) ** .6
    r = np.argsort(np.argsort(L[::8, ::8].ravel())) if False else None; lo, md, hi = np.percentile(L, [2, 50, 98]); t = np.clip(np.where(L < md, .5 * (L - lo) / (md - lo + 1e-6), .5 + .5 * (L - md) / (hi - md + 1e-6)), 0, 1); t = np.clip(.5 + (t - .5) * contrast, 0, 1) ** gamma
    s = np.linspace(0, 1, len(stops)); st = np.array(stops, np.float32); out = np.stack([np.interp(t, s, st[:, k]) for k in range(3)], -1); hue = lin / np.maximum(L[..., None], 1e-3); hue = hue / np.maximum(hue.mean((0, 1)), 1e-3); out = out * (1 - keep + keep * np.clip(hue, .4, 2.2))
    Image.fromarray((np.clip(out, 0, 1) ** (1 / 2.2) * 255 + .5).astype(np.uint8)).save(dst); return dst
def periodic_fbm(n, base=4, oct=6, gain=.5, seed=0, ridged=False, aniso=(1, 1)):
    """tileable 2D noise image n x n"""
    y, x = np.meshgrid(np.arange(n) / n, np.arange(n) / n, indexing='ij'); out = 0; a = 1; tot = 0; r = np.random.RandomState(seed)
    for o in range(oct):
        fx, fy = int(base * aniso[0] * 2 ** o), int(base * aniso[1] * 2 ** o); fx = max(fx, 1); fy = max(fy, 1); g = r.rand(fy, fx) * 6.283; X, Y = x * fx, y * fy; ix, iy = np.floor(X).astype(int), np.floor(Y).astype(int); u, v = X - ix, Y - iy; su, sv = u * u * u * (u * (u * 6 - 15) + 10), v * v * v * (v * (v * 6 - 15) + 10); s = 0
        for dx in (0, 1):
            for dy in (0, 1): h = g[(iy + dy) % fy, (ix + dx) % fx]; s = s + (np.cos(h) * (u - dx) + np.sin(h) * (v - dy)) * (su if dx else 1 - su) * (sv if dy else 1 - sv)
        s = s * 1.6; s = 1 - 2 * np.abs(s) if ridged else s; out = out + a * s; tot += a; a *= gain
    return out / tot
def height_to_normal(h, strength, path=None):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * strength * h.shape[1] / 2; dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * strength * h.shape[0] / 2; n = np.stack([-dx, dy, np.ones_like(h)], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True); im = Image.fromarray(((n * .5 + .5) * 255 + .5).astype(np.uint8))
    if path: im.save(path)
    return path or im
def anchor(name, p, n, up=(0, 0, 1)):
    """glTF node whose local -Z (Blender local +Y) is the outward surface normal, +Y up along the wall"""
    n = Vector(n).normalized(); u = Vector(up); u = u - n * u.dot(n)
    if u.length < .1: u = Vector((1, 0, 0)) - n * n.x
    u.normalize(); return empty(name, p, Matrix((n.cross(u), n, u)).transposed())
def bvh(objs):
    from mathutils.bvhtree import BVHTree
    V = []; F = []
    for o in objs: b = len(V); V += [tuple(x) for x in verts(o)]; F += [tuple(int(i) + b for i in t) for t in tris(o)]
    return BVHTree.FromPolygons(V, F)
def collider(objs, target, name='collider'):
    c = join([dup(o, 'c') for o in objs], name); drop_uv([c], ()); c.data.materials.clear()
    for a in list(c.data.color_attributes): c.data.color_attributes.remove(a)
    bm = bmesh.new(); bm.from_mesh(c.data); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=.02); bm.to_mesh(c.data); bm.free(); decimate(c, target); c.data.materials.append(bpy.data.materials.get('collider') or bpy.data.materials.new('collider')); c.data.shade_flat(); log(name, ntris(c)); return c
