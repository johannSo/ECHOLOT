"""mars_overhang.glb: free-standing layered sulfate/sandstone nose with a wide alcove. Mouth faces -Y (glTF +Z), origin = ground at the centre of the dripline."""
from sdf import *
QUICK = '--quick' in sys.argv; VX = .20 if QUICK else .145; reset(); R = np.random.RandomState(21)
# ---- stratigraphy: irregular bed boundaries, each bed with hardness, tone and lamination style
zb = [-3.0]
while zb[-1] < 22: zb.append(zb[-1] + R.choice([.16, .30, .55, 1.2, 2.3], p=[.32, .26, .18, .14, .10]) * R.uniform(.75, 1.25))
zb = np.array(zb); nb = len(zb); hard = R.rand(nb); hard = np.where(R.rand(nb) < .5, hard * .5 + .5, hard * .48); kind = R.randint(0, 3, nb); caz = R.rand(nb) * 6.28; tone = R.rand(nb)
def strat(p): return p[:, 2] + .045 * p[:, 0] - .03 * p[:, 1] + .22 * fbm(p * np.array([.09, .09, .02]), 3, seed=2)
def bed(p):
    s = strat(p) + .07 * fbm(p * .9, 3, seed=5) + .35 * fbm(p * np.array([.12, .12, .3]), 2, seed=41); i = np.clip(np.searchsorted(zb, s) - 1, 0, nb - 2); return i, (s - zb[i]) / (zb[i + 1] - zb[i]), s
def protrude(p):
    """metres of horizontal protrusion of the weathering profile"""
    i, t, s = bed(p); th = zb[i + 1] - zb[i]; prof = np.minimum(smooth(0, .12, t), smooth(1, .72, t) * .6 + .4 * smooth(1, .93, t)); big = np.where(hard[i] > .5, .30 + .5 * (hard[i] - .5), -.10 - .35 * (.45 - hard[i])) * (.45 + .55 * prof) * (.15 + 1.25 * smooth(-.35, .4, fbm(np.stack([p[:, 0] * .16, p[:, 1] * .16, i * 5.3], 1), 3, seed=44)))
    q = np.where(kind[i] == 1, s - .36 * (p[:, 0] * np.cos(caz[i]) + p[:, 1] * np.sin(caz[i])), s); lam = q * np.where(kind[i] == 2, 4.0, 7.5) + .5 * fbm(p * .8, 2, seed=i.max() * 0 + 7); li = np.floor(lam); lf = lam - li; lams = (hash1(li, 3) - .5) * .20 * smooth(0, .15, lf) * smooth(1, .8, lf) * (.4 + .9 * (hard[i] < .5))
    joint = worley(np.stack([p[:, 0] * .55, p[:, 1] * .55, i * 3.7], 1), seed=4)[0]; j = smooth(.09, 0, joint[:, 1] - joint[:, 0]) * .42 * (hard[i] > .5)
    return big + lams - j
# ---- coarse solid
lo = (-26, -7, -2.6); hi = (26, 27, 19); xa, ya, za = grid(lo, hi, VX); sh = (len(xa), len(ya), len(za)); log(sh)
gx, gy = np.meshgrid(xa, ya, indexing='ij'); gz = za[None, None, :]; X3, Y3 = gx[:, :, None], gy[:, :, None]   # plan-view terms stay 2-D, height broadcasts (memory)
# plan outline: rounded butte nose; front wall at y~0, wavy, buttresses left and right of the mouth
wx = np.linspace(-30, 30, 241); wav = 1.3 * fbm(np.stack([wx * .12, wx * 0, wx * 0 + 3], 1), 3, seed=8) + .5 * fbm(np.stack([wx * .5, wx * 0, wx * 0], 1), 3, seed=9)
f32 = lambda a: np.asarray(a, np.float32); fr2 = f32(np.interp(gx, wx, wav) - .6 - 2.4 * np.exp(-((np.abs(gx) - 19.5) / 3.2) ** 2))[:, :, None]
F = f32(np.maximum(fr2 + f32(.17 * np.maximum(gz - 7, 0)) - Y3, Y3 - f32(21 + 1.5 * np.sin(X3 * .2)) + f32(.25 * np.maximum(gz, 0)))); F = f32(smax(F, f32(np.abs(X3) - 23.2 - 1.1 * np.sin(Y3 * .33 + 1)) + f32(.22 * np.maximum(gz, 0)), 3.5)); F = f32(smax(F, gz - f32(15.6 + 1.5 * np.sin(X3 * .13 + .6) - .10 * np.abs(X3) + .05 * Y3), 1.2))
# alcove: wide shell, ceiling steps down to the back following the beds
u = gx / (17.0 + .6 * np.sin(gy * .5)); dep = 14.2 * np.sqrt(np.clip(1 - np.abs(u) ** 2.4, 0, 1)) + .8 * np.sin(gx * .7) + .5; yn = np.clip(gy / np.maximum(dep, .3), 0, 1.2); hc = (9.6 * np.sqrt(np.clip(1 - np.abs(u) ** 2.6, 0, 1))) * np.sqrt(np.clip(1 - .93 * np.clip(yn, 0, 1.0) ** 2.0, 0, 1)); hc = hc * (1 + .30 * fbm(np.stack([gx.ravel() * .13, gy.ravel() * .10, gx.ravel() * 0], 1), 3, seed=61).reshape(gx.shape))
k = np.clip(np.searchsorted(zb, hc.ravel()).reshape(gx.shape) - 1, 0, nb - 2); tt = (hc - zb[k]) / (zb[k + 1] - zb[k]); hc = hc * .35 + (zb[k] + (zb[k + 1] - zb[k]) * smooth(.35, .65, tt)) * .65
wall = f32(np.maximum((gy - dep) * .8, -(gy + 9))); wall = np.where(np.abs(u) >= 1, np.maximum(wall, np.abs(gx) - 17.0), wall); cav = np.maximum(gz - f32(hc)[:, :, None], f32(wall)[:, :, None]); F = f32(smax(F, -cav, .5)); del cav
near = np.nonzero(np.abs(F) < 1.6); pn = np.stack([xa[near[0]], ya[near[1]], za[near[2]]], 1).astype(np.float32); Fn = F[near].astype(float); log('near', len(pn))
CH = 1200000; parts = []   # displacement in chunks
def disp(q): return - .62 * protrude(q) - .16 * fbm(q * .75, 4, seed=1) - .75 * fbm(q * np.array([.2, .2, .11]), 3, seed=51) + 1.1 * smooth(.25, .6, fbm(q * np.array([.26, .26, .10]), 3, seed=52)) * (q[:, 2] > 3) * (np.abs(q[:, 0]) > 14)
Fn += np.concatenate([disp(pn[i:i + CH].astype(float)) for i in range(0, len(pn), CH)])
# tafoni: honeycomb pits in two weak beds and near the shaded feet of the buttresses
ts = strat(pn); w_, wi, _ = worley(pn * np.array([1.5, 1.5, 1.9]), seed=9); pit = (hash1(wi[:, 0], 1) > .35) * np.clip(.42 - w_[:, 0], 0, 1); zone = np.maximum(np.exp(-((ts - 5.4) / .8) ** 2), np.exp(-((ts - 2.0) / .5) ** 2) * .8) * smooth(-.05, .35, fbm(pn * .22, 2, seed=13)); Fn = Fn + pit * zone * 1.9
F[near] = Fn; del near, pn, Fn, ts, w_, wi, pit, zone
rock = mc(F, lo, VX, 'rock'); del F
# keep the biggest shell, drop the underside
bm = bmesh.new(); bm.from_mesh(rock.data); bmesh.ops.delete(bm, geom=[x for x in bm.verts if x.co.z < -1.45 or x.co.y > 25], context='VERTS'); bm.verts.ensure_lookup_table(); seen = set(); best = []
for v0 in bm.verts:
    if v0.index in seen: continue
    st = [v0]; seen.add(v0.index); comp = []
    while st:
        a = st.pop(); comp.append(a)
        for e in a.link_edges:
            b = e.other_vert(a)
            if b.index not in seen: seen.add(b.index); st.append(b)
    if len(comp) > len(best): best = comp
keep = {x.index for x in best}; bmesh.ops.delete(bm, geom=[x for x in bm.verts if x.index not in keep], context='VERTS'); bm.to_mesh(rock.data); bm.free(); log('clean', ntris(rock))
v = verts(rock); n = vnormals(rock); dn = n @ np.array([0, 0, -1.0]); w_, wi, _ = worley(v * np.array([.55, .8, .2]), seed=31); v = v + n * (np.where(dn > .5, (hash1(wi[:, 0], 5) - .5) * .28 * smooth(.02, .10, w_[:, 1] - w_[:, 0]), 0) + .05 * fbm(v * 3.1, 3, seed=6))[:, None]; set_verts(rock, v)
# spend triangles where the player walks: inside + front, not on the back of the butte
v = verts(rock); fc_ = v[tris(rock)].mean(1); show = ((np.abs(fc_[:, 0]) < 17.6) & (fc_[:, 2] < 10.3) & (fc_[:, 1] < 16.6)); frontal = ~show & (fc_[:, 1] < 7) & (fc_[:, 2] < 14.0); rock = simplify_regions(rock, [(show, 23500), (frontal, 11500), (~show & ~frontal, 3000)], 'rock')
rock.data.shade_smooth(); smooth_angle(rock, 48); rock.name = 'rock'; log('rock', ntris(rock))
# ---- sand floor: drift banked against the walls, ripples, trench worn by wind along the dripline
tr = bvh([rock]); xs = np.linspace(-23.5, 23.5, 94); ys = np.linspace(-11, 17, 57); X, Y = np.meshgrid(xs, ys, indexing='ij'); p = np.stack([X.ravel(), Y.ravel(), 0 * X.ravel()], 1); H = np.zeros(len(p)); free = np.ones(len(p))
for i, q in enumerate(p):
    h_, no, _, d = tr.find_nearest(Vector((q[0], q[1], .55)), 5.0); free[i] = d if h_ else 5.0
    if h_ and (Vector((q[0], q[1], .55)) - h_).dot(no) < 0: free[i] = -d
from scipy import ndimage as ndi; raw = free; sm = ndi.gaussian_filter(ndi.grey_closing(np.clip(free, -.5, 6).reshape(X.shape), size=(7, 7)), 1.3).ravel(); free = np.where(raw < 0, np.minimum(sm, .3), sm)   # closing drops lone pebbles that would grow sand cones
H = .10 + .10 * fbm(p * .16, 3, seed=3) + (.55 + 1.0 * smooth(1.0, -2.5, p[:, 1])) * np.exp(-np.clip(free, 0, 9) / (1.1 + 1.1 * smooth(1, -2, p[:, 1]))) * (.75 + .6 * fbm(p * .3, 2, seed=4)) + .035 * p[:, 1].clip(0, 14) + .012 * np.sin(p[:, 1] * 7 + 2.4 * fbm(p * .35, 2, seed=6) + p[:, 0] * 1.1) * smooth(.2, 1, free); edge = np.minimum(smooth(-11, -5.0, p[:, 1]), smooth(23.5, 19.5, np.abs(p[:, 0])));  H = H * edge - .55 * (1 - edge); p[:, 2] = H
q = lambda i, j: i * len(ys) + j; f = [(q(i, j), q(i + 1, j), q(i + 1, j + 1), q(i, j + 1)) for i in range(len(xs) - 1) for j in range(len(ys) - 1)]; f = [t for t in f if max(raw[list(t)]) > -.45]; floor = mesh('floor', p, f, smooth_=True); bm = bmesh.new(); bm.from_mesh(floor.data); bmesh.ops.delete(bm, geom=[x for x in bm.verts if not x.link_faces], context='VERTS'); bm.to_mesh(floor.data); bm.free(); log('floor', ntris(floor))
ftr = bvh([floor])
# ---- talus: angular slabs (scanned boulders squashed to bed thickness), graded outwards from the wall foot
src = []
for n_ in ('namaqualand_boulder_03', 'namaqualand_boulder_04', 'boulder_01', 'namaqualand_boulder_06', 'moon_rock_01'):
    bpy.ops.import_scene.gltf(filepath=f'{DL}/ph/{n_}/{n_}.gltf'); o = join([x for x in bpy.context.selected_objects if x.type == 'MESH'], n_); M_ = o.matrix_world.copy(); o.parent = None; o.matrix_world = Matrix(); o.data.transform(M_); v = verts(o); c = (v.max(0) + v.min(0)) / 2; set_verts(o, (v - c) / (v.max(0) - v.min(0)).max()); drop_uv([o], ()); o.data.materials.clear()
    select([o]); o.data.remesh_voxel_size = .035; bpy.ops.object.voxel_remesh(); hi_ = decimate(dup(o, n_ + 'h'), 420); lo_ = decimate(dup(o, n_ + 'l'), 60); bpy.data.objects.remove(o); src.append((hi_, lo_))
T = []; spots = [(-14.6, .8, 3.0, 0), (15.2, .2, 2.7, 1), (-11.8, -1.8, 1.5, 2), (13.0, -2.0, 1.8, 3), (-16.9, -3.0, 2.2, 4), (17.9, -3.4, 1.9, 0), (9.8, 2.6, 1.2, 1), (-8.5, 7.8, 1.3, 4), (6.4, 9.6, .9, 2), (-5.0, -3.8, .8, 3), (10.8, 6.2, 1.6, 4)]
for i in range(16): spots.append((R.choice([-1, 1]) * R.uniform(4.5, 13), R.uniform(2.5, 9.5), R.uniform(.45, 1.7), R.randint(0, 5)))
for i in range(120):
    a = R.normal() * 1.0; sd = R.choice([-1, 1]); x = sd * (14.5 + 3.2 * R.normal()); y = -1.2 - abs(R.normal()) * 2.7 if R.rand() < .75 else R.uniform(0, 12); x = x if y < 0 else R.uniform(-14, 14); spots.append((x, y, .12 + .6 * R.rand() ** 3.5 + .10 * (y < 0), R.randint(0, 5)))
for x, y, s_, k_ in spots:
    if y > -1 and abs(x) < 3.2 and s_ < 1: continue
    h_ = ftr.ray_cast(Vector((x, y, 6)), Vector((0, 0, -1)))[0]
    if not h_: continue
    o = dup(src[k_][0 if s_ > .95 else 1], 'tal'); T.append(xf(o, (x, y, h_.z + .14 * s_), Euler((R.normal() * .22, R.normal() * .22, R.rand() * 6.28)), (s_, s_ * R.uniform(.75, 1.1), s_ * R.uniform(.5, .85))))
for a, b in src: bpy.data.objects.remove(a); bpy.data.objects.remove(b)
tal = join(T, 'talus'); smooth_angle(tal, 40); log('talus', ntris(tal))
# ---- textures (recoloured CC0 scans)
TX = lambda n: f'{TMP}/{n}'; PT = DL + '/pt/'
wall_c = recolor(PT + 'cliff_side/diffuse.jpg', TX('mo_wall.png'), [(.050, .026, .018), (.140, .070, .042), (.245, .132, .078), (.42, .27, .18)], 2048, keep=.22, blur_lum=.12)
ceil_c = recolor(PT + 'sandstone_cracks/diffuse.jpg', TX('mo_ceil.png'), [(.060, .032, .021), (.145, .076, .046), (.225, .125, .076), (.34, .215, .14)], 1024, keep=.1, blur_lum=.15)
sand_c = recolor(PT + 'red_sand/diffuse.jpg', TX('mo_sand.png'), [(.170, .078, .038), (.255, .122, .060), (.325, .168, .088)], 1024, keep=.05, blur_lum=.2)
MW = tile_mat('mars_wall', wall_c, PT + 'cliff_side/nor_gl.jpg', rough=.93); MC_ = tile_mat('mars_ceiling', ceil_c, PT + 'sandstone_cracks/nor_gl.jpg', rough=.94); MS = tile_mat('mars_sand', sand_c, PT + 'red_sand/nor_gl.jpg', rough=.97, nscale=.8); MD = tile_mat('mars_seep', wall_c, PT + 'cliff_side/nor_gl.jpg', rough=.60)
# ---- seep streaks on the back wall + anchors
rt = bvh([rock]); seeps = []
for x, z0 in ((-9.2, 2.1), (-5.4, 2.6), (-1.9, 2.4), (1.6, 2.7), (5.2, 2.3), (8.9, 2.0)):
    h_, no, _, d = rt.ray_cast(Vector((x * .55, 1.5, 1.5)), Vector((x * .45, 13, z0 - 1.5)).normalized()); 
    if h_ is None: log('no hit', x); continue
    if no.y > 0: no = -no
    seeps.append((h_, no)); log('seep', [round(q, 2) for q in h_], [round(q, 2) for q in no])
def tint(o, isrock=True):
    v = verts(o); n = vnormals(o); i, t, s = bed(v); a = bake_ao(o, 2.6, 24 if QUICK else 64)
    base = np.array([[1.0, .90, .80], [.66, .60, .58], [1.0, .84, .70], [.56, .55, .57], [.86, .66, .52]])[(tone[i] * 5).astype(int) % 5] if isrock else np.ones((len(v), 3)) * [.88, .79, .72]
    c = base * (.82 + .26 * fbm(v * .5, 4, seed=17))[:, None]; streak = smooth(.12, .5, fbm(v * np.array([.9, .9, .10]), 4, seed=23)) * (np.abs(n[:, 2]) < .5); c = c * (1 - .38 * streak)[:, None]
    dust = smooth(.35, .85, n[:, 2] + .3 * fbm(v * 1.1, 3, seed=9)); c = c * (1 - dust)[:, None] + dust[:, None] * np.array([1.0, .80, .62]); w = np.zeros(len(v))
    if isrock:
        for h_, no in seeps:
            d = v - np.array(h_); tx = np.array([no.y, -no.x, 0]); tx /= np.linalg.norm(tx) + 1e-9; la = d @ tx; dy_ = d[:, 1]; up = d[:, 2]; wob = la + .35 * fbm(np.stack([la * 0 + h_.x, up * .7, up * 0], 1), 3, seed=3); wd = .55 + .30 * np.clip(-up, -1, 3) + .30 * fbm(v * np.array([3.2, 3.2, .35]), 3, seed=12); w = np.maximum(w, smooth(1.15, .35, np.abs(wob) / np.maximum(wd, .05)) * smooth(2.3, 1.2, up) * smooth(3.2, 1.8, np.abs(dy_)) * smooth(-3.4, -2.2, up))
        c = c * (1 - .80 * w)[:, None] + w[:, None] * np.array([.030, .012, .010])
        ring = smooth(.05, .25, w) * smooth(.6, .3, w); c = c + ring[:, None] * np.array([.16, .15, .13])   # pale salt rim
    setcol(o, c * (.34 + .66 * a)[:, None]); return w
wet = tint(rock); tint(tal, False)
v = verts(floor); a = bake_ao(floor, 2.2, 24 if QUICK else 64); damp = np.zeros(len(v))
for h_, no in seeps: damp = np.maximum(damp, smooth(1.3, .3, np.hypot(v[:, 0] - h_.x - no.x * .5, (v[:, 1] - h_.y - no.y * .5) * 1.3)))
setcol(floor, (np.array([.97, .93, .90]) * (.92 + .14 * fbm(v * .8, 3, seed=2))[:, None] * (1 - .55 * damp)[:, None]) * (.38 + .62 * a)[:, None])
for o in (rock, tal):
    ax = boxuv(o, 4.2 if o is rock else 2.6); lp = np.cumsum([0] + [len(q.vertices) for q in o.data.polygons])[:-1]; fa = ax[lp]; o.data.materials.clear(); [o.data.materials.append(x) for x in ((MW, MC_, MD) if o is rock else (MW, MC_))]; mi = np.where(fa == 2, 1, 0)
    if o is rock: vi = np.array([list(q.vertices) for q in o.data.polygons]); mi = np.where((wet[vi].mean(1) > .55) & (mi == 0), 2, mi)
    o.data.polygons.foreach_set('material_index', mi.astype(np.int32)); o.data.update()
boxuv(floor, 2.4); floor.data.materials.append(MS)
for i, (h_, no) in enumerate(seeps): anchor(f'mat_anchor_{i}', h_ + no * .02, no)
empty('floor_center', (0, 5.5, float(ftr.ray_cast(Vector((0, 5.5, 5)), Vector((0, 0, -1)))[0].z)))
inside = dup(rock, 'r2'); bm = bmesh.new(); bm.from_mesh(inside.data); bmesh.ops.delete(bm, geom=[x for x in bm.verts if x.co.y > 17 and x.co.z > 2 or x.co.z > 13.5], context='VERTS'); bm.to_mesh(inside.data); bm.free(); big = join([dup(T[0], 'x')], 'x') if False else None
collider([inside, floor, tal], 7500); bpy.data.objects.remove(inside); export('mars_overhang', vcol=True, q=80, nq=83, sizes={'cliff': 2048, 'mo_wall': 2048})
