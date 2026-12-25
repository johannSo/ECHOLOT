"""nereus.glb + nereus_reef.glb.  Shared origin = contact point on the ice ceiling, both hang along -Z (glTF -Y). Readable side = -Y (glTF +Z)."""
from hard import *
sys.path.append('/opt/propslib'); from skimage.measure import marching_cubes
QUICK = '--quick' in sys.argv; SIZE = 1024 if QUICK else 2048; WHAT = [a for a in sys.argv[1:] if not a.startswith('-')] or ['probe', 'reef']
if 'PROPS_SIZE' in os.environ: SIZE = int(os.environ['PROPS_SIZE'])
s = reset(); R = np.random.RandomState(12)
LEAN = Euler((math.radians(5), math.radians(11), 0)).to_matrix(); TIP = Vector((.14, -.10, -2.72)); M = Matrix.Translation(TIP) @ LEAN.to_4x4()   # probe local z 0..2.4 from melt head to tether bay
def pipe(rings, n=7):
    """rings: (pos, frame matrix, radius) -> verts, faces"""
    v = []; f = []
    for p, F, r_ in rings:
        for k in range(n): a = 6.28319 * k / n; v.append(np.array(p) + np.array(F) @ np.array([r_ * math.cos(a), r_ * math.sin(a), 0]))
    for i in range(len(rings) - 1):
        for k in range(n): f.append((i * n + k, i * n + (k + 1) % n, (i + 1) * n + (k + 1) % n, (i + 1) * n + k))
    return v, f
def colony_tubes(name, seeds, mat, rnd, n=7, L=(.06, .30), r=(.006, .018), droop=.55, flare=1.35):
    """hollow, slightly wavy dwelling tubes with thickened lip and growth rings"""
    V = []; F = []; rr = []
    for p, d in seeds:
        p = Vector(p); d = Vector(d).normalized(); l = rnd.uniform(*L); r0 = rnd.uniform(*r) * (0.6 + 0.6 * l / L[1]); k = 6; P = [p - d * .02]; dd = (d + Vector(rnd.normal(size=3) * .25)).normalized()
        for i in range(k): dd = (dd + Vector((rnd.normal() * .16, rnd.normal() * .16, -droop * .3 + rnd.normal() * .1))).normalized(); P.append(P[-1] + dd * l / k)
        rings = []; F0 = frame(d); prev = F0.col[0]
        for i, q in enumerate(P):
            t = (P[min(i + 1, k)] - P[max(i - 1, 0)]).normalized(); x = (prev - t * prev.dot(t)).normalized(); prev = x; y = t.cross(x); f_ = np.array([x, y, t]).T; rings.append((q, f_, r0 * (.72 + .28 * i / k) * (1 + .13 * (i % 2)) * (flare if i == k else 1)))
        q, f_, rt = rings[-1]; rings += [(q + Vector(f_[:, 2]) * r0 * .25, f_, rt * .86), (q - Vector(f_[:, 2]) * r0 * .9, f_, rt * .55), (q - Vector(f_[:, 2]) * r0 * 2.2, f_, rt * .1)]
        v, f = pipe(rings, n); b = len(V); V += v; F += [tuple(i + b for i in x) for x in f]
    o = mesh(name, V, F, mat); return smooth_angle(o, 70)
def heal(im):
    """texels where the hi->lo ray found nothing (thin ledge rims) come out black: fill them from the nearest valid texel"""
    from scipy import ndimage as ndi
    g = {k: np.empty(im[k].size[0] * im[k].size[1] * 4, np.float32) for k in im}
    for k in im: im[k].pixels.foreach_get(g[k]); g[k] = g[k].reshape(im[k].size[1], im[k].size[0], 4)
    for k, a in g.items():
        miss = (a[..., :3].max(-1) < .02) if k == 'color' else (a[..., 1] < .05) if k == 'orm' else (a[..., 2] < .3); miss = ndi.binary_dilation(miss, iterations=1) & (a[..., :3].max(-1) < .5 if k == 'color' else True)
        if miss.all() or not miss.any(): continue
        ij = ndi.distance_transform_edt(miss, return_distances=False, return_indices=True); a[...] = a[ij[0], ij[1]]; a[..., 3] = 1; im[k].pixels.foreach_set(a.ravel()); im[k].update(); log('healed', k, float(miss.mean()))
def split(o, n):
    out = [o]
    v = verts(o); f = [list(p.vertices) for p in o.data.polygons]; m_ = o.data.materials[0]; k = len(f) // n; out = []   # faces are stored tube by tube
    for i in range(n):
        g = f[i * k: (i + 1) * k if i < n - 1 else None]; u, inv = np.unique(np.array(g).ravel(), return_inverse=True); out.append(smooth_angle(mesh(o.name + str(i), v[u], inv.reshape(-1, 4), m_), 70))
    bpy.data.objects.remove(o); return out
def growth(name='growth', emit=False):
    """living tubes: cream to salmon walls, darker mucus foot, pale lip"""
    m = Mat(name); P = m.pos(); n = m.noise(P, 26, 5, .6); b = m.noise(P, 2.6, 3); c = m.mix(m.ramp(b, .35, .65), (.44, .30, .19), (.37, .150, .088)); c = m.mix(m.ramp(n, .42, .75, 0, .45), c, (.56, .47, .36)); c = m.mix(m.ramp(m.ao(.05), .85, .25, 0, .8), c, (.095, .055, .035)); c = m.mix(m.ramp(m.edge(.006), .1, .4, 0, .7), c, (.74, .68, .56))
    h = m.noise(m.map(P, (1, 1, 1)), 90, 3); return m.done(c, m.ramp(n, .3, .7, .38, .62), 0, height=h, bump=.0015)
def crustmat(name='crust', tone=0):
    """carbonate/salt crust: chalky white-ochre, iron staining in runnels, dark bacterial film in the pores"""
    m = Mat(name); P = m.pos(); b = m.noise(P, 2.4, 5, .6); f = m.noise(P, 34, 6, .65); c = m.mix(m.ramp(b, .32, .68), (.42, .375, .295), (.255, .18, .108)); st = m.noise(m.map(P, (6, 6, 1.1)), 1.0, 5, .62, .4); c = m.mix(m.ramp(st, .46, .66, 0, .85), c, (.255, .098, .034)); c = m.mix(m.ramp(m.noise(P, 5.5, 4), .56, .70, 0, .6), c, (.155, .135, .105))
    if tone:   # reef: metre-scale zoning of dark sulphide, iron oxide and pale microbial mats
        c = m.mix(m.ramp(m.noise(P, 1.25, 5, .6, .5), .44, .58, 0, .85), c, (.082, .070, .062)); c = m.mix(m.ramp(m.noise(m.map(P, (1, 1, .55), loc=(7, 3, 1)), 1.7, 5, .62, .6), .53, .66, 0, .85), c, (.29, .112, .038)); c = m.mix(m.ramp(m.noise(m.map(P, (1, 1, .8), loc=(2, 9, 4)), 3.1, 6, .68, .3), .57, .66, 0, .8), c, (.60, .575, .50))
    knob = m.vor(m.add_w(P, .04), 30, 'SMOOTH_F1'); c = m.mix(m.ramp(knob, .15, .5, 0, .4), c, (.20, .15, .10)); c = m.mix(m.ramp(m.ao(.10), .75, .25, 0, .85), c, (.070, .050, .036)); c = m.mix(m.ramp(m.edge(.012), .1, .45, 0, .45), c, (.64, .60, .52)); r = m.ramp(f, .3, .7, .55, .85)
    return m.done(c, r, 0, height=m.add(m.mul(m.ramp(knob, 0, .55, 1, 0), 1.0), m.mul(f, .6)), bump=.006)
if 'probe' in WHAT:
    K = (24, 24, 24, 255); rows = dict(id=dict(rect=(0, 0, 1024, 400), fill=(168, 164, 154, 255), border=K, bw=8, text=[('NEREUS', 210, 44, -22, 'b', K), ('KRYOBOT / HYDROBOT  Nr. 01', 40, 48, 226, 'm', K), ('START 2049   EUROPA', 40, 48, 278, 'm', K), ('J. ARNDT  ·  PROJEKTLEITUNG', 34, 48, 334, 'm', K)]),
        rtg=dict(rect=(0, 410, 500, 120), fill=(170, 120, 30, 255), border=K, bw=6, text=[('Pu-238', 60, 20, 0, 'b', K), ('HEISS', 38, 20, 66, 'b', K)]), son=dict(rect=(510, 410, 500, 90), text=[('SONAR 11–14 kHz', 54, 10, 4, 'b', (200, 196, 186, 255))]), mark=dict(rect=(0, 540, 1024, 60), text=[('ACHTUNG  SCHMELZKOPF 90 °C', 50, 10, -6, 'b', (190, 185, 170, 255))]))
    LB = TMP + '/nereus_labels.png'; U = label_sheet(LB, rows, 1024, 600)
    # ---- 26-year-old titanium: heat tint, silica film, tidemark stains, biofilm, scratches from the ice
    def aged(name, col, rough=.42, met=.9, film=.55, dark=False):
        m = Mat(name); P = m.pos(); O = m.obj(); b = m.noise(P, 3.0, 6, .62); f = m.noise(P, 40, 5, .6); z = m.xyz(P)[2]; c = m.mix(m.ramp(b, .3, .7), col, tuple(x * y for x, y in zip(col, (.82, .74, .62)))); c = m.mix(m.ramp(m.noise(P, 7, 3), .5, .75, 0, .25), c, (.30, .27, .34))
        s_ = m.noise(m.map(P, (24, 24, 1.6)), 1, 5, .65); c = m.mix(m.ramp(s_, .55, .72, 0, .55), c, (.25, .11, .045)); scr = m.img(DL + '/tex/Scratches003/' + [x for x in os.listdir(DL + '/tex/Scratches003') if 'Color' in x or 'Opacity' in x][0], uv=m.map(P, (1.4, 1.4, 1.4), rot=(1.2, .3, .2)), cs='Non-Color', box=.3)
        c = m.mix(m.mul(m.ramp(m.bw(scr), .25, .8), .4), c, (.62, .60, .57)); fl = m.math('MAXIMUM', m.ramp(m.add(b, m.mul(m.math('SUBTRACT', f, .5), .5)), .50, .66, 0, film), m.ramp(m.ao(.05), .72, .28, 0, .95)); c = m.mix(fl, c, (.165, .125, .080)); c2 = m.ramp(m.noise(P, 11, 6, .7), .60, .70, 0, .75); c = m.mix(c2, c, (.50, .465, .39)); fl = m.math('MAXIMUM', fl, c2)
        return m.done(c, m.fmix(fl, m.ramp(f, .3, .7, rough - .1, rough + .12), .82), m.fmix(fl, met, 0), height=m.add(m.mul(f, .3), m.mul(c2, 1.0)), bump=.0025, bevel=.003)
    ti = aged('ti', (.46, .445, .42)); tid = aged('tid', (.26, .25, .24), .5, .8); cu = aged('cu', (.42, .23, .13), .38, .9, .35); blk = aged('blk', (.03, .03, .032), .5, 0, .5); teth = plain('teth', (.50, .20, .05), .6); glass = plain('glass', (.02, .025, .03), .12); gum = aged('gum', (.045, .045, .05), .6, 0, .35)
    lab = Mat('nlab'); x = lab.n('TexImage'); x.image = bpy.data.images.load(LB); lab.L(lab.uv(), x.inputs[0]); P = lab.pos(); w = lab.noise(P, 26, 6, .7); w2 = lab.math('MAXIMUM', lab.ramp(w, .60, .70), lab.ramp(lab.noise(P, 9, 5), .62, .70)); c = lab.mix(lab.mul(x.outputs[1], 1), (.40, .385, .36), x.outputs[0]); c = lab.mix(lab.mul(w2, .85), c, (.30, .22, .13)); lab.done(c, lab.fmix(w2, .42, .85), lab.fmix(w2, .45, 0), height=w2, bump=.0012)
    lab = lab.m; A = []; add = A.append; r0 = .17
    nose = [(r0 * math.sin(a), .20 - .20 * math.cos(a)) for a in np.linspace(0, math.pi / 2, 11)]
    add(lathe('nose', nose + [(r0, .235)], 40, cu)); 
    for i in range(12): a = i * math.pi / 6; add(tube('ch', [((r0 + .003) * math.sin(t) * math.cos(a), (r0 + .003) * math.sin(t) * math.sin(a), .20 - .203 * math.cos(t)) for t in np.linspace(.35, 1.57, 7)], .006, tid, n=5))
    add(lathe('noz0', [(0, -.006), (.03, -.004), (.045, .012)], 16, tid))
    add(lathe('col1', [(r0, .235), (r0 + .012, .240), (r0 + .012, .290), (r0, .295)], 40, ti)); add(bolts('b1', [((r0 + .012) * math.cos(a), (r0 + .012) * math.sin(a), .265) for a in np.linspace(0, 6.28, 17)[:-1]], (0, 0, 1), .001, tid))
    def radial_bolts(z, r_, n, m=tid, s_=.006):
        for i in range(n): a = 6.2832 * i / n; d = Vector((math.cos(a), math.sin(a), 0)); add(bolts('rb', [d * r_ + Vector((0, 0, z))], d, s_, m))
    radial_bolts(.265, r0 + .012, 16)
    for i in range(6): a = i * math.pi / 3 + .3; d = Vector((math.cos(a), math.sin(a), -.5)).normalized(); add(lathe('jet', [(0, .0), (.017, 0), (.017, .03), (.010, .03), (.007, .01), (0, .01)], 12, tid, loc=Vector((math.cos(a) * r0, math.sin(a) * r0, .315)), axis=d))
    add(lathe('bay', [(r0, .295), (r0, .62)], 44, ti)); add(lathe('seam', [(r0, .455), (r0 + .003, .456), (r0 + .003, .464), (r0, .465)], 44, tid))
    for a0, rr_ in ((-1.95, .040), (-1.25, .026), (.9, .034)):
        d = Vector((math.cos(a0), math.sin(a0), 0)); p = d * r0 + Vector((0, 0, .53)); add(lathe('win', [(rr_ * 1.6, -.01), (rr_ * 1.6, .012), (rr_ * 1.05, .016), (rr_, .004)], 22, tid, loc=p, axis=d)); add(lathe('wing', [(rr_, .004), (0, .006)], 22, glass, loc=p, axis=d))
        for k in range(8): q = k * .785; add(bolts('wb', [p + frame(d) @ Vector((rr_ * 1.32 * math.cos(q), rr_ * 1.32 * math.sin(q), .013))], d, .004, tid))
    for i, a0 in enumerate((-.75, -2.55, 1.4)):   # lamp stubs: two dead reflectors, one snapped off
        d = Vector((math.cos(a0), math.sin(a0), -.25)).normalized(); p = d * (r0 - .01) + Vector((0, 0, .42)); L = .13 if i != 1 else .07; add(cyl('la', p, p + d * L, .014, ti, n=10)); add(lathe('lb', [(0, 0), (.026, 0), (.026, .02), (0, .02)], 14, tid, loc=p, axis=d))
        if i != 1: e = p + d * L; dn = (Vector((d.x * .5, d.y * .5, -.85))).normalized(); add(lathe('lh', [(0, -.04), (.026, -.035), (.042, .0), (.050, .055), (.045, .055), (.034, .012), (0, .004)], 20, tid, loc=e, axis=dn))
        else: add(tube('lw', [p + d * L, p + d * (L + .03) + Vector((0, 0, -.02)), p + d * (L + .02) + Vector((.01, .02, -.06))], .004, teth, n=5, sub=3))
    add(lathe('son', [(r0, .62), (r0 + .035, .635), (r0 + .035, .775), (r0, .79)], 48, gum))
    for i in range(16): a = i * math.pi / 8; d = Vector((math.cos(a), math.sin(a), 0)); add(lathe('tr', [(.030, 0), (.030, .008), (.024, .010), (.022, .006), (0, .006)], 16, blk if i % 5 else tid, loc=d * (r0 + .033) + Vector((0, 0, .705)), axis=d))
    add(lathe('el', [(r0, .79), (r0, 1.25)], 44, ti)); 
    for z in (.83, 1.21): add(lathe('band', [(r0, z - .012), (r0 + .006, z - .010), (r0 + .006, z + .010), (r0, z + .012)], 44, tid)); radial_bolts(z, r0 + .006, 14, s_=.0055)
    # curved plates follow the hull
    def wrap(key, a0, wa, z0, z1, off, m, nx=12):
        x0, y0, x1, y1 = U[key]; v = []; f = []; uv = []; rr_ = r0 + off
        for i in range(nx + 1): a = a0 + wa * (i / nx - .5); v += [(rr_ * math.cos(a), rr_ * math.sin(a), z0), (rr_ * math.cos(a), rr_ * math.sin(a), z1)]
        for i in range(nx): f.append((2 * i, 2 * i + 2, 2 * i + 3, 2 * i + 1)); u0 = x0 + (x1 - x0) * i / nx; u1 = x0 + (x1 - x0) * (i + 1) / nx; uv += [(u0, y0), (u1, y0), (u1, y1), (u0, y1)]
        add(mesh('w' + key, v, f, m, uv=uv))
    wrap('id', -1.50, 2.35, .945, 1.10, .0045, lab); wrap('rtg', .55, .7, 1.12, 1.17, .003, lab); wrap('mark', -1.5, 2.3, .318, .345, .0015, lab)
    F_ = frame((math.cos(-1.5), math.sin(-1.5), 0)); add(lathe('ledb', [(.018, 0), (.018, .010), (.012, .012), (.011, .006), (0, .006)], 16, tid, loc=Vector((r0 * math.cos(-1.5), r0 * math.sin(-1.5), .875)), axis=(math.cos(-1.5), math.sin(-1.5), 0)))
    add(lathe('rt', [(r0, 1.25), (r0 + .015, 1.262), (r0 + .015, 1.285), (r0 - .012, 1.30), (r0 - .012, 1.90), (r0 + .015, 1.915), (r0 + .015, 1.94), (r0, 1.95)], 44, tid))
    for i in range(12): a = i * math.pi / 6 + .1; add(box('fin', (.085, .007, .60), (math.cos(a) * (r0 + .028), math.sin(a) * (r0 + .028), 1.60), tid, rot=(0, 0, a), bevel=.0025))
    add(lathe('sb0', [(0, 1.95), (r0, 1.95), (r0, 1.975), (0, 1.975)], 36, ti)); add(lathe('sb1', [(0, 2.235), (r0, 2.235), (r0, 2.26), (.10, 2.33), (.06, 2.40), (.035, 2.40), (.03, 2.30)], 36, ti)); add(cyl('sp', (0, 0, 1.97), (0, 0, 2.24), .085, tid, n=20))
    for i in range(6): a = i * math.pi / 3 + .2; add(cyl('po', (math.cos(a) * .155, math.sin(a) * .155, 1.97), (math.cos(a) * .155, math.sin(a) * .155, 2.24), .011, ti, n=8))
    add(tube('win1', [((.092 + .018 * (k // 60 % 2) + .004 * math.sin(k)) * math.cos(k * .42), (.092 + .018 * (k // 60 % 2)) * math.sin(k * .42), 2.0 + .21 * abs((k / 60) % 2 - 1)) for k in range(150)], .0075, teth, n=5))
    add(tube('teth', [(0, 0, 2.30), (.0, .0, 2.45), (.05, .03, 2.6), (.20, .10, 2.62), (.28, .22, 2.48), (.34, .34, 2.60), (.30, .42, 2.9)], .0085, teth, n=7, sub=6)); add(tube('teth2', [(.12, -.08, 2.05), (.21, -.16, 1.98), (.26, -.24, 1.72), (.235, -.27, 1.40), (.25, -.25, 1.12), (.27, -.21, .98)], .0075, teth, n=6, sub=5))
    for k in range(4): add(tube('fr', [(.27, -.21, .98), (.275 + .01 * k, -.205 + .012 * k, .955), (.27 + .02 * k, -.21 + .02 * (k % 2), .925 - .01 * k)], .002, cu, n=4, sub=2))
    # ---- crust plates following the hull (denser to the top and near the warm fins)
    nz, na = 230, 120; zz, aa = np.meshgrid(np.linspace(.02, 2.38, nz), np.linspace(0, 2 * np.pi, na, endpoint=False), indexing='ij'); rad = np.interp(zz, [0, .05, .12, .2, .62, .63, .78, .79, 1.25, 1.27, 1.93, 1.95, 2.26, 2.33, 2.4], [.06, .115, .155, r0, r0, r0 + .035, r0 + .035, r0, r0, r0 + .062, r0 + .062, r0, r0, .10, .05]); pt = np.stack([np.cos(aa) * rad, np.sin(aa) * rad, zz], -1).reshape(-1, 3)
    d = fbm(pt * 5.5, 5, .6 and 2.03, seed=3); k = worley(pt * 26, seed=2)[0][:, 0]; bias = np.interp(pt[:, 2], [0, .25, .6, .9, 1.15, 1.35, 1.9, 2.4], [-.25, -.42, -.30, -.36, -.26, -.02, .10, .30]); ang = np.arctan2(pt[:, 1], pt[:, 0]); face = np.exp(-((ang + 1.5) / 1.35) ** 2) * np.where((pt[:, 2] > .82) & (pt[:, 2] < 1.18), .8, 0); m_ = d + bias - face; tuck = np.where((pt[:, 2] > 1.26) & (pt[:, 2] < 1.94), .078, .022); lump = fbm(pt * 13, 4, seed=21); h = np.where(m_ > 0, .055 * (1 - np.exp(-m_ * 3.2)) + smooth(0, .12, m_) * (.013 * (1 - np.clip(k * 1.6, 0, 1)) + .012 * lump), np.clip(m_ * .62, -1, 0)); h = np.maximum(h, -tuck);   # crust thins out and tucks in behind the fins instead of being cut
    nn = np.stack([np.cos(aa), np.sin(aa), 0 * aa], -1).reshape(-1, 3); v = pt + nn * h[:, None]; q = lambda i, j: i * na + j % na
    f = np.array([(q(i, j), q(i, j + 1), q(i + 1, j + 1), q(i + 1, j)) for i in range(nz - 1) for j in range(na)]); keep = (h[f] > -.97 * tuck[f]).any(1); cr = tri_mesh('crust', v, f[keep], crustmat('crustp')); 
    bm = bmesh.new(); bm.from_mesh(cr.data); bmesh.ops.delete(bm, geom=[x for x in bm.verts if not x.link_faces], context='VERTS'); bm.to_mesh(cr.data); bm.free(); crv = verts(cr); decimate(cr, 13000); add(cr)
    cl = smooth(.05, .40, fbm(pt * 7.5, 3, seed=31)) * (h > .016); idx = R.choice(len(h), 260, p=cl / cl.sum()); hi_ = pt[idx, 2]; idx = idx[(R.rand(len(idx)) < np.interp(hi_, [0, 1, 1.4, 2.4], [.25, .3, 1, 1]))]; add(colony_tubes('ptubes', [(v[i], nn[i] + [0, 0, -.3]) for i in idx], growth('gp'), R, n=6, L=(.02, .105), r=(.0022, .0062), droop=.8))
    pr = join(A, 'nereus'); pr.data.transform(M); led = lathe('ping_led', [(0, .009), (.006, .0085), (.0105, .004), (.0105, 0)], 14, None, loc=(0, 0, 0)); a = -1.5; led.matrix_world = M @ Matrix.Translation((math.cos(a) * (r0 + .005), math.sin(a) * (r0 + .005), .875)) @ frame((math.cos(a), math.sin(a), 0)).to_4x4()
    log('probe', ntris(pr)); unwrap([pr], angle=60, margin=.0018); im = bake([pr], 'nereus', SIZE, samples=(4, 4, 4) if QUICK else (6, 6, 8), orm_size=min(1024, SIZE), margin=4); [save(v_, f'{TMP}/nereus_{k_}.png') for k_, v_ in im.items()]
    assign([pr], pbr('nereus', im['color'], im['orm'], im['normal'])); drop_uv([pr]); assign([led], pbr('ping_led', base=(.08, .03, .01, 1), rough=.25, emit=(1.0, .46, .13, 1), emit_strength=6))
    mm = M @ Matrix.Translation((0, 0, 1.2)); empty('probe_axis', mm.translation, LEAN); empty('sonar', M @ Vector((0, 0, .705))); export('nereus', q=84, nq=87)
if 'reef' in WHAT:
    reset(); Mat.reg.clear(); R = np.random.RandomState(5); vx = .035; lo = np.array([-3.7, -3.7, -2.35]); n3 = [int(x / vx) for x in (7.4, 7.4, 2.75)]
    gx, gy, gz = np.meshgrid(*[np.arange(n, dtype=np.float32) * vx + l for n, l in zip(n3, lo)], indexing='ij')
    def cap(a, b, ra, rb): ab = b - a; t = np.clip(((gx - a[0]) * ab[0] + (gy - a[1]) * ab[1] + (gz - a[2]) * ab[2]) / (ab @ ab), 0, 1); return np.sqrt((gx - a[0] - ab[0] * t) ** 2 + (gy - a[1] - ab[1] * t) ** 2 + (gz - a[2] - ab[2] * t) ** 2) - (ra + (rb - ra) * t)
    def smin(a, b, k): h_ = np.maximum(k - np.abs(a - b), 0) / k; return np.minimum(a, b) - h_ * h_ * k * .25
    rr = np.sqrt((gx * 1.0) ** 2 + ((gy - .25) * 1.12) ** 2); th = np.arctan2(gy, gx); F = -(gz + .52 * np.exp(-(rr / 1.15) ** 2) + .20 * np.exp(-(rr / 2.3) ** 4) - .06 - .16 * np.clip(rr - 2.5, 0, 9)) * .8; F = F.astype(np.float32)
    top = M @ Vector((0, 0, 2.0)); SP = []
    for i in range(46):
        r_ = .45 + 2.3 * R.rand() ** 1.15; a = R.rand() * 6.283; x, y = r_ * math.cos(a), r_ * math.sin(a) + .2
        if y < -.15 and abs(x) < 1.0: 
            if R.rand() < .75: continue
        l = (1.45 * math.exp(-(r_ / 1.45) ** 2) + .25) * R.uniform(.55, 1.15); w_ = .10 + .13 * l * R.uniform(.7, 1.3); a_ = np.array([x, y, .12]); b_ = np.array([x + R.normal() * .12 * l, y + R.normal() * .12 * l, -l - .12]); SP.append((a_, b_, w_)); F = smin(F, cap(a_, b_, w_, w_ * .32), .22)
        for _ in range(R.randint(0, 3)):   # flanges: shelf-like ledges growing outwards from the spires
            t = R.uniform(.35, .85); c_ = a_ + (b_ - a_) * t; q = R.rand() * 6.283; o_ = np.array([math.cos(q), math.sin(q), 0]) * w_ * .8; e = np.sqrt(((gx - c_[0] - o_[0]) / (w_ * 1.5)) ** 2 + ((gy - c_[1] - o_[1]) / (w_ * 1.5)) ** 2 + ((gz - c_[2]) / (.068 + .03 * w_)) ** 2); F = smin(F, (e - 1) * .06, .08)
    for a_, b_, ra, rb in ((M @ Vector((0, 0, 1.9)), M @ Vector((0, 0, 3.0)), .30, .55), (M @ Vector((.10, .20, 1.15)), M @ Vector((.05, .22, 2.4)), .07, .34)): F = smin(F, cap(np.array(a_), np.array(b_), ra, rb), .25)
    A0, B0 = np.array(M @ Vector((0, 0, -.6))), np.array(M @ Vector((0, 0, 1.86))); F = np.maximum(F, -(cap(A0, B0, .30, .215)))
    v, f, _, _ = marching_cubes(F, 0.0); v = v * vx + lo; del gx, gy, gz, F, rr, th; log('mc', len(f))
    hi = tri_mesh('reef_hi', v, f); m_ = hi.modifiers.new('s', 'SUBSURF'); 
    select([hi]); hi.modifiers.remove(m_); hi.data.shade_smooth()
    def relief(v, nn): k1 = worley(v * 7.5, seed=1)[0]; k2 = worley(v * 19, seed=2)[0]; e = smooth(0, .15, 3.3 - np.hypot(v[:, 0], v[:, 1])); return v + nn * ((.055 * fbm(v * 3.4, 5, seed=4) + .045 * (.45 - k1[:, 0]) + .020 * (.45 - k2[:, 0]) + .016 * fbm(v * np.array([2, 2, 14]), 3, seed=8)) * e)[:, None]
    sm = v.copy(); set_verts(hi, relief(verts(hi), vnormals(hi))); hi.data.materials.append(crustmat('reefc', 1))
    # drop everything buried in the ceiling
    bm = bmesh.new(); bm.from_mesh(hi.data); bmesh.ops.delete(bm, geom=[x for x in bm.verts if x.co.z > .16 or math.hypot(x.co.x, x.co.y) > 3.62], context='VERTS'); bm.to_mesh(hi.data); bm.free()
    lo_ = dup(hi, 'nereus_reef'); decimate(lo_, 20000); lo_.data.shade_smooth(); log('hi', ntris(hi), 'lo', ntris(lo_)); v = verts(hi); nn = vnormals(hi)
    prox = np.linalg.norm(v[:, :2] - np.array(top)[:2], axis=1); dens = np.exp(-(prox / 1.3) ** 2) * smooth(.1, .45, fbm(v * 2.2, 3, seed=11) + .25) * (nn[:, 2] < .35) * (v[:, 2] < -.12); idx = R.choice(len(v), 330, p=dens / dens.sum(), replace=False); tb = colony_tubes('tubes', [(v[i], nn[i]) for i in idx], growth('gr'), R, n=6, L=(.06, .36), r=(.005, .015), droop=.8)
    # frilled filter sheets near the warm fins
    V = []; Fc = []; idx = R.choice(len(v), 30, p=dens / dens.sum(), replace=False)
    for i in idx:
        p, d = Vector(v[i]), Vector(nn[i]); F0 = frame((d + Vector((0, 0, -.6))).normalized(), tuple(R.normal(size=3))); nu, nv = 26, 6; H_ = R.uniform(.06, .15); b = len(V); ph = R.rand() * 6
        for a in range(nu + 1):
            u = a / nu * 2 - 1
            for c in range(nv + 1): t = c / nv; ww = H_ * (.35 + 1.0 * t) * .95; V.append(p + F0 @ Vector((u * ww, (math.sin(u * 7 + ph) * .20 + math.sin(u * 12 + ph) * .07) * H_ * t * 1.1, t * H_ * math.sqrt(max(0, 1 - .92 * u * u)) * (1 + .05 * math.sin(u * 9 + ph)) - .012)))
        Fc += [(b + a * (nv + 1) + c, b + (a + 1) * (nv + 1) + c, b + (a + 1) * (nv + 1) + c + 1, b + a * (nv + 1) + c + 1) for a in range(nu) for c in range(nv)]
    fr = mesh('frills', V, Fc, growth('gf'), smooth_=True); parts = split(tb, 3) + [fr]; log('live', [ntris(x) for x in parts])
    unwrap([lo_], angle=66, margin=.002, region=(0, 0, 1, .74)); [unwrap([x], angle=80, margin=.003, region=(i / 4, .745, (i + 1) / 4 - .002, .999)) for i, x in enumerate(parts)]; live = join(parts, 'reef_colony'); im = dict(color=new_image('reef_color', SIZE), orm=new_image('reef_orm', 1024, False), normal=new_image('reef_normal', SIZE, False))
    live.hide_render = False; bake([lo_], 'reef', SIZE, samples=(3, 3, 3) if QUICK else (5, 5, 6), images=im, clear=False, sources=[hi], extrusion=.05, maxd=.14, margin=4); hi.hide_render = True; bake([live], 'reef', SIZE, samples=(3, 3, 3) if QUICK else (5, 5, 6), images=im, clear=False, margin=3)
    heal(im); [save(v_, f'{TMP}/reef_{k_}.png') for k_, v_ in im.items()]; fm = pbr('nereus_reef', im['color'], im['orm'], im['normal']); assign([lo_], fm); fl = pbr('reef_colony', im['color'], im['orm'], im['normal'], double=True); assign([live], fl); bpy.data.objects.remove(hi); drop_uv([lo_, live])
    c = dup(lo_, 'collider_reef'); select([c]); c.data.remesh_voxel_size = .18; bpy.ops.object.voxel_remesh(); decimate(c, 700); c.data.materials.clear(); c.data.materials.append(bpy.data.materials.new('collider')); drop_uv([c], ()); export('nereus_reef', q=82, nq=86, trim={'nereus_reef': .74})
