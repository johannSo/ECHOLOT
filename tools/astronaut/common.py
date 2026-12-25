"""Shared helpers for the Mika astronaut pipeline (Blender 5.x bpy, numpy)."""
import os, sys, math, time
import numpy as np
SCRATCH = os.environ.get('ASTRO_SCRATCH', '/tmp/echolot_astronaut')
DL = SCRATCH + '/dl'
WORK = SCRATCH + '/work'
OUT = os.path.abspath(os.path.join(os.path.dirname(__file__), '../../public/assets/astronaut'))
os.makedirs(WORK, exist_ok=True); os.makedirs(OUT, exist_ok=True)

def load_obj(path, want_uv=True):
    v, vt, faces, fuv, mats, cur = [], [], [], [], [], None
    for line in open(path, errors='ignore'):
        if line.startswith('v '):
            v.append([float(x) for x in line.split()[1:4]])
        elif line.startswith('vt ') and want_uv:
            vt.append([float(x) for x in line.split()[1:3]])
        elif line.startswith('usemtl') or line.startswith('g '):
            cur = line.split()[1] if len(line.split()) > 1 else cur
        elif line.startswith('f '):
            p = [t.split('/') for t in line.split()[1:]]
            faces.append([int(t[0]) - 1 for t in p])
            fuv.append([int(t[1]) - 1 for t in p] if len(p[0]) > 1 and p[0][1] else None)
            mats.append(cur)
    return dict(v=np.array(v, float), vt=np.array(vt, float), f=faces, fuv=fuv, mat=mats)

def load_verts(path):
    """vertex positions only (cached as npy)."""
    c = WORK + '/cache_' + os.path.basename(path) + '.npy'
    if os.path.exists(c): return np.load(c)
    v = np.array([[float(x) for x in l.split()[1:4]] for l in open(path) if l.startswith('v ')])
    np.save(c, v); return v

# ---------- Blender side ----------
def bl():
    import bpy
    return bpy

def reset():
    bpy = bl()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'CPU'
    sc.render.threads_mode = 'FIXED'; sc.render.threads = int(os.environ.get('ASTRO_THREADS', '3'))
    sc.unit_settings.system = 'METRIC'
    return sc

def mesh_obj(name, verts, faces, uvs=None, smooth=True, mat=None, coll=None):
    """uvs: per-loop flat array (n_loops,2) or None"""
    bpy = bl()
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(p) for p in verts], [], [list(f) for f in faces])
    if uvs is not None:
        l = me.uv_layers.new(name='UVMap')
        l.data.foreach_set('uv', np.asarray(uvs, dtype=np.float32).ravel())
    if smooth: me.polygons.foreach_set('use_smooth', [True] * len(me.polygons))
    me.update(); me.validate()
    ob = bpy.data.objects.new(name, me)
    (coll or bpy.context.scene.collection).objects.link(ob)
    if mat: me.materials.append(mat)
    return ob

def verts_of(ob):
    a = np.empty(len(ob.data.vertices) * 3); ob.data.vertices.foreach_get('co', a); return a.reshape(-1, 3)

def set_verts(ob, v):
    ob.data.vertices.foreach_set('co', np.asarray(v).ravel()); ob.data.update()

def img(path, noncolor=False, name=None):
    bpy = bl()
    im = bpy.data.images.load(path, check_existing=True)
    im.colorspace_settings.name = 'Non-Color' if noncolor else 'sRGB'
    return im

def pbr(name, color=(.8, .8, .8), rough=.6, metal=0., tex=None, normal=None, orm=None, sss=0., nstr=1., emission=None, alpha=None, spec=.5, coat=0.):
    bpy = bl()
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; b = nt.nodes.get('Principled BSDF')
    b.inputs['Base Color'].default_value = (*color, 1); b.inputs['Roughness'].default_value = rough
    b.inputs['Metallic'].default_value = metal; b.inputs['Specular IOR Level'].default_value = spec
    b.inputs['Coat Weight'].default_value = coat
    if tex:
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = img(tex); nt.links.new(t.outputs['Color'], b.inputs['Base Color'])
        if alpha == 'tex': nt.links.new(t.outputs['Alpha'], b.inputs['Alpha'])
    if normal:
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = img(normal, True)
        n = nt.nodes.new('ShaderNodeNormalMap'); n.inputs['Strength'].default_value = nstr
        nt.links.new(t.outputs['Color'], n.inputs['Color']); nt.links.new(n.outputs['Normal'], b.inputs['Normal'])
    if orm:
        t = nt.nodes.new('ShaderNodeTexImage'); t.image = img(orm, True)
        s = nt.nodes.new('ShaderNodeSeparateColor'); nt.links.new(t.outputs['Color'], s.inputs['Color'])
        nt.links.new(s.outputs['Green'], b.inputs['Roughness']); nt.links.new(s.outputs['Blue'], b.inputs['Metallic'])
    if sss:
        b.inputs['Subsurface Weight'].default_value = sss
        b.inputs['Subsurface Radius'].default_value = (1., .35, .2); b.inputs['Subsurface Scale'].default_value = .008
    if emission:
        b.inputs['Emission Color'].default_value = (*emission[:3], 1); b.inputs['Emission Strength'].default_value = emission[3]
    if isinstance(alpha, float): b.inputs['Alpha'].default_value = alpha
    return m

def glass(name, tint=(1, 1, 1), op=.08):
    """thin clear shell: mostly transparent + fresnel gloss (no refraction)"""
    bpy = bl(); m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree
    for n in list(nt.nodes): nt.nodes.remove(n)
    o = nt.nodes.new('ShaderNodeOutputMaterial'); mix = nt.nodes.new('ShaderNodeMixShader')
    f = nt.nodes.new('ShaderNodeFresnel'); f.inputs['IOR'].default_value = 1.35
    t = nt.nodes.new('ShaderNodeBsdfTransparent'); t.inputs['Color'].default_value = (*tint, 1)
    g = nt.nodes.new('ShaderNodeBsdfGlossy'); g.inputs['Roughness'].default_value = .02
    nt.links.new(f.outputs['Fac'], mix.inputs['Fac']); nt.links.new(t.outputs[0], mix.inputs[1]); nt.links.new(g.outputs[0], mix.inputs[2])
    nt.links.new(mix.outputs[0], o.inputs['Surface']); return m

def light_setup(kind='studio', world=.25):
    bpy = bl(); from mathutils import Vector
    w = bpy.data.worlds.new('w'); bpy.context.scene.world = w; w.use_nodes = True
    w.node_tree.nodes['Background'].inputs['Color'].default_value = (.8, .85, .9, 1)
    w.node_tree.nodes['Background'].inputs['Strength'].default_value = world
    def sun(d, e, ang=.5, col=(1, 1, 1)):
        l = bpy.data.lights.new('s', 'SUN'); l.energy = e; l.angle = math.radians(ang); l.color = col
        o = bpy.data.objects.new('s', l); bpy.context.scene.collection.objects.link(o)
        o.rotation_mode = 'QUATERNION'; o.rotation_quaternion = Vector(d).to_track_quat('Z', 'Y')
    if kind == 'studio':
        sun((-.6, .9, .8), 2.6, 12); sun((.9, .3, .3), .8, 25, (.8, .88, 1)); sun((.2, -1, .6), 1.2, 10)
    elif kind == 'moon':
        sun((-.8, .7, .55), 4.2, .53)
    return sun

def shoot(path, cam, target, res=(640, 640), lens=70, samples=24, ortho=None, exposure=0., view='AgX'):
    bpy = bl(); from mathutils import Vector
    sc = bpy.context.scene
    if '__cam' not in bpy.data.objects:
        c = bpy.data.cameras.new('__cam'); o = bpy.data.objects.new('__cam', c); sc.collection.objects.link(o)
    o = bpy.data.objects['__cam']; c = o.data; sc.camera = o
    c.clip_start = .01; c.lens = lens
    c.type = 'ORTHO' if ortho else 'PERSP'
    if ortho: c.ortho_scale = ortho
    o.location = cam; o.rotation_mode = 'QUATERNION'
    o.rotation_quaternion = (Vector(cam) - Vector(target)).to_track_quat('Z', 'Y')
    sc.render.resolution_x, sc.render.resolution_y = res; sc.render.resolution_percentage = 100
    sc.cycles.samples = samples; sc.cycles.use_denoising = True
    sc.view_settings.view_transform = view; sc.view_settings.exposure = exposure
    sc.render.filepath = path; sc.render.image_settings.file_format = 'PNG'
    bpy.ops.render.render(write_still=True)
