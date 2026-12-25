"""procedural rock/ice block generators"""
from lib import *
def ico(sub):
    bm = bmesh.new(); bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=1); v = np.array([x.co for x in bm.verts]); f = np.array([[l.index for l in g.verts] for g in bm.faces]); bm.free(); return v, f
def cobble(seed):
    """wave/flow-rounded cobble: superellipsoid with broad dents, bite marks and a worn flat"""
    r = np.random.RandomState(seed); v, f = ico(7); e = r.uniform(2.1, 2.9); n = v.copy()
    v = v / (np.abs(v) ** e).sum(1, keepdims=True) ** (1 / e); ax = np.array([1, r.uniform(.68, .95), r.uniform(.42, .72)]); v = v * ax
    v = v + n * (0.11 * fbm(n * 1.3, 3, seed=seed))[:, None]
    for _ in range(r.randint(2, 5)):   # broken facets, later rounded over
        d = r.normal(size=3); d /= np.linalg.norm(d); t = (v @ d); lim = np.quantile(t, r.uniform(.93, .985)); ex = np.maximum(t - lim, 0); v = v - d * (ex - 0.04 * np.tanh(ex / 0.04))[:, None]
    v = v + n * (0.010 * fbm(v * 4, 4, seed=seed + 2) - 0.010 * smooth(0.62, 0.95, fbm(v * 3.1, 3, ridged=True, seed=seed + 5)))[:, None]
    return tri_mesh('c%d' % seed, v, f)
def chaos_block(seed, slab, sub=8):
    """tabular ice raft: hull of fractured planes; conchoidal steps, layering, crumbled edges"""
    r = np.random.RandomState(seed); v, f = ico(sub); n = v.copy(); ax = np.array([1, r.uniform(.55, .9), slab]); planes = [((0, 0, 1), slab), ((0, 0, -1), slab)]
    k = r.randint(5, 8); a0 = r.rand() * 6.28
    for i in range(k):
        a = a0 + 6.283 * (i + r.uniform(-.25, .25)) / k; tilt = r.uniform(-.22, .22); d = np.array([math.cos(a), math.sin(a), tilt]); d /= np.linalg.norm(d); planes.append((d, r.uniform(.62, .95) * (ax[0] * abs(d[0]) + ax[1] * abs(d[1])) ** 0.8))
    for i in range(r.randint(2, 4)):
        a = r.rand() * 6.28; d = np.array([math.cos(a), math.sin(a), r.uniform(.6, 1.4)]); d /= np.linalg.norm(d); planes.append((d, r.uniform(.62, .8) * slab * 1.35 + .1))
    D = np.array([np.array(p[0], float) / np.linalg.norm(p[0]) for p in planes]); O = np.array([p[1] for p in planes])
    dn = n @ D.T; w = fbm(n * 2.2, 4, seed=seed) * .05; t = np.where(dn > 1e-3, (O + w[:, None]) / np.maximum(dn, 1e-3), 1e9); s = np.sort(t, 1); p = 0.02; tt = s[:, 0] - p * np.exp(-(s[:, 1] - s[:, 0]) / p) ; v = n * tt[:, None]
    q = v * 1.0; lay = q[:, 2] * 7 + 0.7 * fbm(q * 1.6, 3, seed=seed + 1); st = np.floor(lay); fr = lay - st; h = np.array([np.sin(st * 12.9898 + seed) * 43758.5453]).ravel(); h = h - np.floor(h); side = 1 - np.abs(n[:, 2]) ** 1.5
    v = v * (1 - side * (0.045 * h + 0.03 * smooth(.8, 1, fr)))[:, None]
    chips, ix, _ = worley(q * 4.2 + seed, seed=seed); v = v * (1 - 0.018 * smooth(0, .25, chips[:, 1] - chips[:, 0]) * (0.3 + (np.sin(ix[:, 0] * 78.233) * .5 + .5)))[:, None]
    v = v + n * (0.022 * fbm(q * 6, 5, seed=seed + 3) - 0.03 * smooth(.62, .95, fbm(q * 2.4, 4, ridged=True, seed=seed + 9)))[:, None]
    return tri_mesh('b%d' % seed, v, f)

