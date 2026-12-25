"""enc_crevice.glb, ice_ceiling_a.glb, ice_ceiling_b.glb   —   python build_ice.py crevice|a|b [--quick]"""
from sdf import *
from gens import chaos_block
QUICK = '--quick' in sys.argv; WHAT = [a for a in sys.argv[1:] if not a.startswith('-')] or ['crevice', 'a', 'b']
def pworley(n, cells, seed, stretch=(1, 1), jitter=1.0):
    r = np.random.RandomState(seed); cx, cy = cells; g = np.stack(np.meshgrid(np.arange(cx), np.arange(cy), indexing='ij'), -1).reshape(-1, 2); p = ((g + .5 + (r.rand(*g.shape) - .5) * jitter) % [cx, cy]); t = cKDTree(p, boxsize=[cx, cy]); y, x = np.mgrid[0:n, 0:n] / n; q = np.stack([x.ravel() * cx, y.ravel() * cy], 1); d, i = t.query(q % [cx, cy], k=2); return d[:, 0].reshape(n, n), (d[:, 1] - d[:, 0]).reshape(n, n), r.rand(len(p))[i[:, 0]].reshape(n, n)
def ice_tex(prefix, n=2048, sea=False):
    """glacier-ice wall tile (5 m): clear blue ice between healed white fractures, bubble bands, conchoidal chips"""
    from scipy.ndimage import map_coordinates, gaussian_filter as gf
    big = periodic_fbm(n, 2, 6, .55, 1); mid = periodic_fbm(n, 7, 6, .55, 2); fine = periodic_fbm(n, 40, 4, .6, 3); wx = periodic_fbm(n, 5, 4, .5, 4) * n * .016; wy = periodic_fbm(n, 5, 4, .5, 5) * n * .016; yy, xx = np.mgrid[0:n, 0:n]; warp = lambda a: map_coordinates(a, [yy + wy, xx + wx], order=1, mode='wrap')
    d1, e1, c1 = pworley(n, (5, 3), 11); d2, e2, c2 = pworley(n, (13, 9), 12); d3, e3, c3 = pworley(n, (34, 30), 13); e1, c1, e2, c2, e3, c3 = map(warp, (e1, c1, e2, c2, e3, c3))
    k1 = np.exp(-(e1 / .018) ** 2) * smooth(-.35, .1, mid); k2 = np.exp(-(e2 / .022) ** 2) * smooth(-.1, .25, np.roll(mid, 300, 0)); k3 = np.exp(-(e3 / .05) ** 2) * smooth(.05, .35, big); halo = gf(np.maximum(k1, k2 * .6), n * .008, mode='wrap') * 2.2
    a = np.asarray(Image.open(DL + '/tex/Ice003/Ice003_1K-JPG_Color.jpg').convert('L').resize((n, n)), np.float32) / 255; a = (a - gf(a, n * .06, mode='wrap')) + .3
    t = np.clip(.42 + .55 * big + .20 * mid + .22 * (c2 - .5) + .5 * (a - .3), 0, 1); st = np.array([[.26, .40, .48], [.45, .61, .69], [.62, .75, .81], [.77, .85, .88]]) if not sea else np.array([[.12, .24, .30], [.27, .43, .49], [.45, .60, .64], [.66, .76, .77]]); col = np.stack([np.interp(t, np.linspace(0, 1, 4), st[:, i]) for i in range(3)], -1)
    w = np.clip(k1 * .55 + k2 * .32 + k3 * .16 + halo * .45, 0, 1)[..., None]; col = col * (1 - w) + w * np.array([.87, .92, .94]); fr = smooth(.10, .5, mid + .8 * fine + .2 * big)[..., None] * .45; col = col * (1 - fr) + fr * np.array([.83, .88, .90])
    h = .010 * big + .006 * mid + .005 * (c2 - .5) * smooth(0, .15, e2) + .0025 * (c3 - .5) * smooth(0, .2, e3) - .0022 * k1 - .0012 * k2 + .0011 * fine
    if sea: s1, _, _ = pworley(n, (9, 9), 21); h = h * .6 + .012 * np.clip(warp(s1), 0, .8) ** 1.5; col = col * (.88 + .2 * np.clip(warp(s1), 0, 1))[..., None]
    rough = np.clip(.26 + .42 * fr[..., 0] / .45 + .30 * w[..., 0] + .10 * fine, .12, .95); orm = np.stack([np.ones((n, n)), rough, np.zeros((n, n))], -1)
    c_, o_ = f'{TMP}/{prefix}_c.png', f'{TMP}/{prefix}_orm.png'; Image.fromarray((np.clip(col, 0, 1) ** (1 / 2.2) * 255).astype(np.uint8)).save(c_); Image.fromarray((orm * 255).astype(np.uint8)).save(o_); nr = height_to_normal(h, 2.6 if not sea else 3.4, f'{TMP}/{prefix}_n.png'); log('tex', prefix); return c_, nr, o_
def frost_tex():
    p = DL + '/pt/snow_02/'; return recolor(p + 'diffuse.jpg', TMP + '/frost_c.png', [(.66, .72, .76), (.80, .84, .86), (.88, .90, .91)], 1024, keep=.0, blur_lum=.1), p + 'nor_gl.jpg'
if 'crevice' in WHAT:
    reset(); R = np.random.RandomState(8); VX = .26 if QUICK else .17
    cx = lambda y: 2.5 * np.sin(y * .083 + .4) + 1.1 * np.sin(y * .22 + 1); zf = lambda y: np.interp(y, [-60, -33, -29, -14, -10, 2, 6, 15, 22, 40], [.4, .4, -.5, -8.2, -9.2, -15.6, -16.8, -21.8, -23.0, -23.8]); 
    lo, hi = (-17, -41, -27), (17, 41, 4.2); gx, gy, gz = np.meshgrid(*[a_.astype(np.float32) for a_ in grid(lo, hi, VX)], indexing='ij'); sh = gx.shape; log(sh); y = gy[0, :, 0]; f0 = (zf(y) + .22 * np.sin(y * 1.15) * (np.abs(y) < 28))[None, :, None] + .18 * np.sin(gx * 1.4 + gy * .5) - .85 * np.exp(-((gx - cx(gy) - .5 * np.sin(gy * .7)) / .34) ** 2) * smooth(4, 8, gy) * smooth(30.5, 28.5, gy) * (.45 + .55 * np.sin(gy * 1.05) ** 2); c0 = (cx(y)[None, :, None] + (gz + 8) * (.10 * np.sin(y * .11))[None, :, None]).astype(np.float32)
    f0 = f0.astype(np.float32); up = np.clip(gz - f0, 0, 30); endw = smooth(-36.5, -29, y) * smooth(33.5, 27, y); hw = (1.95 + .55 * np.sin(y * .37 + 2) + .35 * np.sin(y * .9))[None, :, None] + .085 * up + 1.0 * smooth(16, 24, up) + (2.1 * smooth(10, 17, y) * smooth(33, 24, y))[None, :, None] * np.exp(-((up - 3.0) / 3.6) ** 2); hw = hw * (.10 + .90 * endw)[None, :, None] - 3.2 * (1 - endw)[None, :, None]
    hw = hw.astype(np.float32); del up; slot = np.maximum(np.abs(gx - c0) - hw, (f0 - gz) * .85); topn = np.zeros(sh[:2]); xy = np.stack([gx[:, :, 0].ravel(), gy[:, :, 0].ravel(), 0 * gx[:, :, 0].ravel()], 1); dr = np.abs(gx[:, :, 0] - cx(gy[:, :, 0])); top = (.55 * fbm(xy * .16, 4, seed=2)).reshape(sh[:2]) + 1.25 * np.exp(-((dr - 5.2) / 2.6) ** 2) * smooth(-38, -26, gy[:, :, 0]) + .15 - 1.6 * smooth(10.5, 16.5, dr) - 1.6 * smooth(34, 40, np.abs(gy[:, :, 0])); F = np.maximum(gz - top[:, :, None], -slot).astype(np.float32)
    for (yb, zb_, r_) in ((-4.5, -2.6, 1.25), (11.5, -1.6, 1.7)): e = np.sqrt(((gy - yb - .25 * (gx - cx(yb))) / 1.0) ** 2 + ((gz - zb_ + .5 * np.cos((gx - cx(yb)) * .32)) / .8) ** 2) - r_; e = np.maximum(e, np.abs(gx - cx(yb)) - 7.5); F = smin(F, e.astype(np.float32), 1.2)
    near = np.nonzero(np.abs(F) < 1.5); Pn = np.stack([gx[near], gy[near], gz[near]], 1).astype(np.float32); del gx, gy, gz, slot, hw, c0
    def disp(P):
        depth = P[:, 2] - zf(P[:, 1])
        q = P + .5 * np.stack([fbm(P * .35, 2, seed=5), fbm(P * .35, 2, seed=6), 0 * depth], 1); d1, i1, _ = worley(q * np.array([.52, .52, .16]), seed=2); d2, i2, _ = worley(q * np.array([1.25, 1.25, .5]), seed=3); wall = smooth(.5, 2.0, depth) * smooth(1.0, -1.5, P[:, 2]); lay = P[:, 2] * 2.6 + .8 * fbm(P * .22, 3, seed=9); lf = lay - np.floor(lay); band = (hash1(np.floor(lay), 2) - .5) * smooth(0, .2, lf) * smooth(1, .7, lf) * smooth(-9, -1, P[:, 2])
        dsp = wall * (.95 * (hash1(i1[:, 0], 1) - .5) * smooth(0, .14, d1[:, 1] - d1[:, 0]) + .42 * (hash1(i2[:, 0], 4) - .5) * smooth(0, .12, d2[:, 1] - d2[:, 0]) - .30 * smooth(.09, 0, d1[:, 1] - d1[:, 0]) + .42 * band) + .22 * fbm(P * .5, 4, seed=1) + .30 * smooth(.35, .8, fbm(P * np.array([.45, .45, .7]), 4, seed=15)) * smooth(4, 0, depth);
        return dsp.astype(np.float32)
    F[near] -= np.concatenate([disp(Pn[i:i + 900000].astype(float)) for i in range(0, len(Pn), 900000)]); del near, Pn
    o = mc(F, lo, VX, 'ice'); del F; bm = bmesh.new(); bm.from_mesh(o.data); 
    bm.verts.ensure_lookup_table(); seen = np.zeros(len(bm.verts), bool); best = []
    for v0 in bm.verts:
        if seen[v0.index]: continue
        st = [v0]; seen[v0.index] = True; comp = []
        while st:
            a = st.pop(); comp.append(a.index)
            for e in a.link_edges:
                b = e.other_vert(a)
                if not seen[b.index]: seen[b.index] = True; st.append(b)
        if len(comp) > len(best): best = comp
    ks = set(best); bmesh.ops.delete(bm, geom=[x for x in bm.verts if x.index not in ks], context='VERTS'); bm.to_mesh(o.data); bm.free(); v = verts(o); n = vnormals(o); set_verts(o, v + n * (.045 * fbm(v * 2.4, 4, seed=3) + .03 * fbm(v * np.array([3, 3, 9]), 2, seed=4))[:, None])
    v = verts(o); fc_ = v[tris(o)].mean(1); ins = np.abs(fc_[:, 0] - cx(fc_[:, 1])) < 9; low = ins & (fc_[:, 2] - zf(fc_[:, 1]) < 7.5); o = simplify_regions(o, [(low, 24000), (ins & ~low, 18000), (~ins, 5000)], 'ice'); smooth_angle(o, 42); o.name = 'ice'; log('ice', ntris(o))
    tr = bvh([o]); B = []
    for i in range(30):
        yb = R.uniform(-22, 29) if i > 5 else (-9.5, -1, 7.5, 13.5, 20, 27)[i]; xb = cx(yb) + R.choice([-1, 1]) * R.uniform(1.0, 1.9 + 2.4 * smooth(12, 18, yb)); h_ = tr.ray_cast(Vector((xb, yb, zf(yb) + 3.2)), Vector((0, 0, -1)))[0]
        if not h_: continue
        b = decimate(chaos_block(60 + i % 7, (.5, .8, .35)[i % 3], 6), 260 if i < 14 else 110); s_ = R.uniform(.45, 1.0) if i < 6 else R.uniform(.12, .5); v = verts(b); set_verts(b, v / np.abs(v).max()); B.append(xf(b, (h_.x, h_.y, h_.z + s_ * .18), (R.normal() * .4, R.normal() * .4, R.rand() * 6.28), (s_,) * 3))
    bl = join(B, 'blocks'); smooth_angle(bl, 40); log('blocks', ntris(bl))
    tr = bvh([o, bl]); tc, tn, to = ice_tex('ice_wall', 1024 if QUICK else 2048); fc, fn = frost_tex(); MI = tile_mat('ice_wall', tc, tn, to); MF = tile_mat('ice_frost', fc, fn, rough=.88, nscale=.9)
    def frostmask(x, ground):
        """snow/ice material per face, cleaned by majority votes so the border follows the drift instead of single triangles"""
        v = verts(x); f = tris(x); e1 = np.cross(v[f[:, 1]] - v[f[:, 0]], v[f[:, 2]] - v[f[:, 0]]); nz = e1[:, 2] / np.maximum(np.linalg.norm(e1, axis=1), 1e-9); c = v[f].mean(1); m = (nz > .55).astype(float)
        if ground: h = c[:, 2] - zf(c[:, 1]); m = np.maximum(m, ((h < .75) & (nz > .12) & (np.abs(c[:, 0] - cx(c[:, 1])) < 9)).astype(float))
        for _ in range(5):
            s_ = np.zeros(len(v)); k_ = np.zeros(len(v)); np.add.at(s_, f.ravel(), np.repeat(m, 3)); np.add.at(k_, f.ravel(), 1); w = s_ / np.maximum(k_, 1); m = ((w[f].mean(1) + .12 * (nz - .4)) > .5).astype(float)
        s_ = np.zeros(len(v)); np.add.at(s_, f.ravel(), np.repeat(m, 3)); return m.astype(np.int32), s_ / np.maximum(k_, 1)
    for x in (o, bl):
        mi, vw = frostmask(x, x is o); v = verts(x); n = vnormals(x); a = bake_ao(x, 5.0, 24 if QUICK else 64); dp = -v[:, 2]; k = np.clip(smooth(-1, 16, dp) * .62 + .55 * (1 - a), 0, 1)[:, None]; shallow = np.array([1.0, 1.0, 1.0]); deep = np.array([.47, .70, .82]); c = shallow * (1 - k) + deep * k; fr = smooth(.25, .75, n[:, 2] + .35 * fbm(v * .9, 4, seed=6)); hoar = smooth(.18, .5, fbm(v * np.array([.6, .6, 1.4]), 4, seed=12)) * (.35 + .65 * smooth(6, .5, v[:, 2] - zf(v[:, 1]))) * .75; m_ = np.maximum(np.maximum(fr, hoar), np.minimum(1.4 * vw, 1))[:, None]; c = c * (1 - .6 * m_) + .6 * m_ * np.array([.86, .95, 1.0]); setcol(x, c * (.42 + .58 * a)[:, None])
        ax = boxuv(x, 5.0 if x is o else 3.0, wall_blend=.75); x.data.materials.clear(); x.data.materials.append(MI); x.data.materials.append(MF); x.data.polygons.foreach_set('material_index', mi); x.data.update()
    # anchors: fans on both walls of the lower chamber, 0.6-4.5 m above the floor; vents in floor cracks
    k = 0; got = []
    for t in range(400):
        if k >= 22: break
        yb = R.uniform(1, 29) if t % 4 else R.uniform(12, 27); sd = 1 if t % 2 else -1; z = zf(yb) + R.uniform(.7, 4.6); h_, no, _, d = tr.ray_cast(Vector((cx(yb), yb, z)), Vector((sd, R.normal() * .25, R.normal() * .12)).normalized())
        if not h_ or no.z < -.55 or no.z > .6 or any((h_ - g_).length < 1.15 for g_ in got): continue
        if no.x * sd > 0: no = -no
        got.append(h_); anchor(f'fan_anchor_{k:02d}', h_, no); k += 1
    log('fans', k)
    for i, yb in enumerate((9.0, 15.5, 21.0, 26.5)): h_ = tr.ray_cast(Vector((cx(yb) + (.6, -1.2, 1.4, -.4)[i], yb, zf(yb) + 2.2)), Vector((0, 0, -1)))[0]; empty(f'vent_{i}', h_ or (cx(yb), yb, zf(yb)))
    for i, yb in enumerate((-31, -22, -12, -2, 8, 17, 25)): h_ = tr.ray_cast(Vector((cx(yb), yb, zf(yb) + 2.4)), Vector((0, 0, -1)))[0]; empty(f'path_{i}', h_ or (cx(yb), yb, zf(yb)))
    collider([o, bl], 9000); export('enc_crevice', vcol=True, q=84, nq=88, sizes={'ice_wall_orm': 1024, 'metallicRoughness': 1024})
def ceiling(kind):
    reset(); R = np.random.RandomState(31 if kind == 'a' else 77); sd = 0 if kind == 'a' else 50; N = 110 if QUICK else 138; g = np.linspace(-30, 30, N + 1); X, Y = np.meshgrid(g, g, indexing='ij'); p = np.stack([X.ravel(), Y.ravel(), 0 * X.ravel()], 1); e = np.minimum(30 - np.abs(p[:, 0]), 30 - np.abs(p[:, 1])); w = smooth(0, 7, e)
    # common periodic base (period 60 m) keeps the borders of a and b identical, unique relief fades in towards the middle
    per = periodic_fbm(480, 3, 5, .5, 90); ix = lambda a: ((a + 30) / 60 * 480).astype(int) % 480; base = 1.0 * per[ix(p[:, 1]), ix(p[:, 0])]
    big = 1.9 * fbm(p * .055, 3, seed=1 + sd); rv = fbm(p * .075 + .25 * np.stack([fbm(p * .16, 2, seed=2 + sd), fbm(p * .16, 2, seed=3 + sd), 0 * e], 1), 3, ridged=True, seed=4 + sd); run = .95 * smooth(.52, .92, rv); sc = worley(p * .62 + sd, seed=6)[0][:, 0]; scal = .22 * np.clip(.8 - sc, 0, 1) ** 1.4; h = base + w * (big - run * 1.0) ; crack = np.zeros(len(p)); keel = np.zeros(len(p)); CR = []
    for i in range(3 if kind == 'a' else 4):
        a = R.rand() * 3.14; o_ = R.uniform(-13, 13); d = np.array([math.cos(a), math.sin(a)]); s_ = p[:, :2] @ d; t = p[:, :2] @ np.array([-d[1], d[0]]) - o_ - 1.5 * fbm(np.stack([s_ * .09, 0 * s_ + i * 3, 0 * s_], 1), 3, seed=8 + i + sd); crack = np.maximum(crack, np.exp(-(t / .42) ** 2)); keel = np.maximum(keel, np.exp(-((np.abs(t) - 1.5) / .9) ** 2) * (.6 + .5 * fbm(p * .35, 3, seed=9 + i)));
    dn = h + scal * 1.0 + w * (keel * (.75 if kind == 'a' else 1.25))   # metres DOWN
    if kind == 'b': d1, i1, _ = worley(p * .17 + 3, seed=4); dn = dn + w * ((hash1(i1[:, 0], 3) - .42) * 1.9 * smooth(0, .10, d1[:, 1] - d1[:, 0]) - .5 * smooth(.08, 0, d1[:, 1] - d1[:, 0]))
    dn = dn - w * crack * 1.7 + .10 * fbm(p * .9, 4, seed=12); z = -dn; q = lambda i, j: i * (N + 1) + j; f = [(q(i, j), q(i, j + 1), q(i + 1, j + 1), q(i + 1, j)) for i in range(N) for j in range(N)]; o = tri_mesh('ceiling', np.stack([p[:, 0], p[:, 1], z], 1), np.array(f)); v = verts(o); n = vnormals(o); assert n[:, 2].mean() < 0
    side = np.stack([fbm(p * .55, 3, seed=20 + sd), fbm(p * .55, 3, seed=21 + sd), 0 * z], 1) * (.55 * w)[:, None]; set_verts(o, v + side); log('ceil', ntris(o)); tr = bvh([o]); down = lambda x, y: tr.ray_cast(Vector((x, y, -12)), Vector((0, 0, 1)))
    # brinicles: hollow, knobbly brine stalactites, clustered along the cracks
    V = []; Fq = []; tips = []
    def tubeb(x, y, L, r0):
        h_ = down(x, y)[0]
        if not h_: return
        k = 9; m_ = max(7, int(L / .22)); P = Vector((x, y, h_.z + .25)); b0 = len(V); dx, dy = R.normal(size=2) * .035; rr = []
        for i in range(m_ + 1): t = i / m_; rr.append((P + Vector((dx * L * t * t * 3 + .03 * math.sin(i * 1.9), dy * L * t * t * 3 + .03 * math.cos(i * 1.3), -(L + .25) * t)), r0 * ((1 - t) ** .75 * .82 + .18) * (1 + .22 * math.sin(i * 2.3 + x) * (t > .05)) + .5 * r0 * math.exp(-t * 9)))
        e_ = rr[-1]; rr += [(e_[0] + Vector((0, 0, .015)), e_[1] * .55), (e_[0] + Vector((0, 0, .10)), e_[1] * .4)]
        for c, r_ in rr: V.extend([c + Vector((r_ * (1 + .16 * math.sin(3 * a + c.z * 5)) * math.cos(a), r_ * (1 + .16 * math.sin(3 * a + c.z * 5)) * math.sin(a), 0)) for a in np.linspace(0, 6.28318, k, endpoint=False)])
        for i in range(len(rr) - 1): Fq.extend([(b0 + i * k + (j + 1) % k, b0 + i * k + j, b0 + (i + 1) * k + j, b0 + (i + 1) * k + (j + 1) % k) for j in range(k)])
        tips.append((e_[0], L))
    cand = p[(crack > .45) & (e > 5)]
    for i in range(9 if kind == 'a' else 6):
        c = cand[R.randint(len(cand))]; tubeb(c[0], c[1], R.uniform(1.2, 3.6), R.uniform(.11, .19)); [tubeb(c[0] + R.normal() * .8, c[1] + R.normal() * .8, R.uniform(.25, 1.3), R.uniform(.04, .09)) for _ in range(R.randint(2, 6))]
    br = mesh('brinicles', V, Fq, smooth_=True); log('brin', ntris(br))
    # platelet ice: loose thin blades of frazil crystals growing down into the water, in drifts
    V2 = []; F2 = []; cl = p[(e > 3) & (rv < .45)]
    for c in range(26 if kind == 'a' else 15):
        c0 = cl[R.randint(len(cl))]; sz = R.uniform(.7, 2.4)
        for _ in range(int(58 * sz)):
            x, y = c0[0] + R.normal() * sz, c0[1] + R.normal() * sz * .7; h_, no, _, _ = down(x, y)
            if not h_: continue
            r_ = R.uniform(.03, .13) * (.6 + .5 * sz / 1.5) * math.exp(-.12 * ((x - c0[0]) ** 2 + (y - c0[1]) ** 2) / sz ** 2); ax = Vector((R.normal(), R.normal(), R.normal() * .35)).normalized(); Fr = np.array(frame(ax)); b0 = len(V2); ph = R.rand() * 6; ce = np.array(h_) + [0, 0, -r_ * R.uniform(.35, .9)]
            asp = R.uniform(.45, 1); V2 += [ce + Fr @ np.array([r_ * math.cos(ph + a) * asp * R.uniform(.85, 1.1), r_ * math.sin(ph + a) * R.uniform(.85, 1.1), 0]) for a in np.arange(6) * 1.0472]; F2.append(tuple(range(b0, b0 + 6)))
    pl = mesh('platelets', V2, F2); log('platelets', ntris(pl))
    tc, tn, to = (f'{TMP}/ice_sea_c.png', f'{TMP}/ice_sea_n.png', f'{TMP}/ice_sea_orm.png') if os.path.exists(f'{TMP}/ice_sea_orm.png') and '--retex' not in sys.argv and not QUICK else ice_tex('ice_sea', 1024 if QUICK else 2048, True); MI = tile_mat('ice_underside', tc, tn, to, nscale=1.0); MP = tile_mat('ice_platelet', None, None, rough=.16, base=(.62, .78, .84, 1), double=True); MP.node_tree.nodes['Principled BSDF'].inputs['Alpha'].default_value = .40; MP.surface_render_method = 'BLENDED'
    for x in (o, br, pl):
        v = verts(x); n = vnormals(x); a = bake_ao(x, 2.2, 24 if QUICK else 64); thick = smooth(-2.6, 1.6, v[:, 2]); c = np.array([1.0, 1.02, 1.0]) * (1 - .55 * thick)[:, None] + .55 * thick[:, None] * np.array([.42, .72, .80])   # hollows bluer/darker, keels pale
        if x is o: c = c * (1 - .5 * np.clip(crack, 0, 1) * w)[:, None] + (.5 * np.clip(crack, 0, 1) * w)[:, None] * np.array([.22, .42, .50]); al = smooth(.28, .6, fbm(v * .30, 4, seed=33 + sd))[:, None] * .35; c = c * (1 - al) + al * np.array([.62, .52, .36])   # faint ochre film where the grazers feed
        if x is br: c = c * 0 + np.array([.93, .98, 1.0]) * (.75 + .25 * a)[:, None]
        if x is pl: c = np.repeat((.62 + .38 * R.rand(len(v) // 6)), 6)[:len(v), None] * np.array([.80, .95, 1.0])
        setcol(x, c * ((.40 + .60 * a)[:, None] if x is not pl else (.6 + .4 * a)[:, None])); boxuv(x, 5.0 if x is o else 1.6); x.data.materials.clear(); x.data.materials.append(MP if x is pl else MI)
    for i, (t_, L) in enumerate([t for t in sorted(tips, key=lambda t: -t[1])[:4]]): empty(f'brinicle_tip_{i}', t_)
    k = 0
    for t in range(200):
        if k >= 8: break
        x, y = R.uniform(-24, 24, 2); h_, no, _, _ = down(x, y)
        if h_ and no.z < -.8: anchor(f'graze_{k}', h_, no, up=(0, 1, 0)); k += 1
    collider([o], 1400); export('ice_ceiling_' + kind, vcol=True, q=80, nq=82, sizes={'metallicRoughness': 1024})
for k in ('a', 'b'):
    if k in WHAT: Mat.reg.clear(); ceiling(k)
