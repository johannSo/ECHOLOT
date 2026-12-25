"""Fächer (enc_fan): space colonisation skeleton in a fan domain -> tubes for thick branches + buds (GLB) and a net texture.
Usage: python build_fan.py <raw_dir> <tex_out_dir>. Fan lies in the XY plane, grows along +Y from the origin, height 1.
_AFAN = (kind/4 [0 branch, 1 bud, 2 collar], travel time from the root 0..1, random, across 0..1)
enc_fan_net.webp : 2 variants side by side (2048x1024). R coverage, G height, B travel time. uv: u=(x+0.75)/1.5, v=y/1.1
"""
import sys, numpy as np, cv2
from scipy.spatial import cKDTree, Voronoi
from scipy.ndimage import gaussian_filter
from PIL import Image
from glbio import write_glb
raw, texd = sys.argv[1:3]; SX, SY = 1.5, 1.1; N = 1024; SS = 2

def skeleton(seed):
    r = np.random.default_rng(seed)
    ph = r.uniform(0, 6.28, 4)
    def lim(a): return .93 * (1 - .22 * (np.abs(a) / 1.25) ** 3 + .045 * np.sin(5 * a + ph[0]) + .035 * np.sin(11 * a + ph[1]) + .02 * np.sin(23 * a + ph[2]) + .05 * np.sin(2 * a + ph[3]))
    pts = []
    while len(pts) < 3400:
        a = r.uniform(-1.22, 1.22); q = np.sqrt(r.uniform(.02, 1)); L = lim(a) * q
        pts.append([np.sin(a) * L * .80, .10 + np.cos(a * .92) * L * .92])
    A = np.array(pts); alive = np.ones(len(A), bool)
    nodes = [[0, 0], [.004, .02], [-.002, .04], [.0, .06], [.003, .08]]; par = [-1, 0, 1, 2, 3]; step, kill, infl = .0125, .017, .16
    for it in range(400):
        P = np.array(nodes); t = cKDTree(P); idx = np.where(alive)[0]
        if len(idx) == 0: break
        d, k = t.query(A[idx]); ok = d < infl; dirs = {}
        for i, kk in zip(idx[ok], k[ok]): v = A[i] - P[kk]; dirs.setdefault(kk, []).append(v / (np.linalg.norm(v) + 1e-9))
        added = 0
        for kk, vs in dirs.items():
            v = np.sum(vs, 0) + r.normal(0, .22, 2) + np.array([P[kk][0] * .9, .25]) * .6; v /= np.linalg.norm(v) + 1e-9; q = P[kk] + v * step
            if t.query(q)[0] < step * .6: continue
            nodes.append(q.tolist()); par.append(int(kk)); added += 1
        if not added: break
        d, _ = cKDTree(np.array(nodes)).query(A[idx]); alive[idx[d < kill]] = False
    P = np.array(nodes); par = np.array(par); n = len(P)
    # remove twigs shorter than 2, pipe model radii, travel time
    kids = [[] for _ in range(n)]
    for i in range(1, n): kids[par[i]].append(i)
    R = np.zeros(n)
    for i in range(n - 1, -1, -1): R[i] = .0011 if not kids[i] else (sum(R[c] ** 2.35 for c in kids[i])) ** (1 / 2.35)
    R = np.minimum(R, .020); T = np.zeros(n)
    for i in range(1, n): T[i] = T[par[i]] + np.linalg.norm(P[i] - P[par[i]])
    # relax zigzag
    for _ in range(3):
        Q = P.copy()
        for i in range(1, n):
            if kids[i]: Q[i] = .5 * P[i] + .25 * P[par[i]] + .25 * P[max(kids[i], key=lambda c: R[c])]
        P = Q
    return P, par, kids, R, T / T.max(), lim, r

def curve(p):   # gentle dish shape, applied to geometry and sheet alike
    x, y = p[..., 0], p[..., 1]; return np.stack([x, y, .10 * x * x + .06 * np.sin(y * 2.6) * y + .025 * np.sin(x * 7 + y * 4)], -1)

def tubes(P, par, kids, R, T, r, thr):
    Vs, Ns, As, Fs = [], [], [], []; base = 0; seen = set(); n = len(P)
    order = sorted(range(1, n), key=lambda i: (-round(R[i], 6), i))
    for s in order:
        if s in seen or R[s] < thr: continue
        chain = [par[s]] if par[s] >= 0 else []
        i = s
        while True:
            chain.append(i); seen.add(i); c = [k for k in kids[i] if k not in seen and R[k] >= thr]
            if not c: break
            i = max(c, key=lambda k: R[k])
        if len(chain) < 4: continue
        ch = np.array(chain); keep = np.unique(np.r_[0:min(3, len(ch)), np.arange(0, len(ch), 3), len(ch) - 1]); ch = ch[keep]
        pts = curve(P[ch]); rad = R[ch].copy(); rad[0] = min(rad[0], rad[1] * 1.05); rad[-1] *= .5; ns = 7 if rad.max() > .010 else 5
        Tn = np.gradient(pts, axis=0); Tn /= np.linalg.norm(Tn, axis=1)[:, None]; B = np.cross(Tn, [0, 0, 1.]); B /= np.linalg.norm(B, axis=1)[:, None]; C = np.cross(B, Tn)
        a = np.linspace(0, 2 * np.pi, ns + 1); nn = B[:, None] * np.cos(a)[None, :, None] + C[:, None] * np.sin(a)[None, :, None]
        Vs.append((pts[:, None] + nn * (rad[:, None, None])).reshape(-1, 3)); Ns.append(nn.reshape(-1, 3)); m = len(ch)
        As.append(np.stack([np.zeros(m * (ns + 1)), np.repeat(T[ch], ns + 1), np.full(m * (ns + 1), r.random()), np.repeat(np.clip(rad / .02, 0, 1), ns + 1)], -1))
        q = np.arange((m - 1) * ns); A = q // ns * (ns + 1) + q % ns; Fs.append(np.stack([A, A + 1, A + ns + 1, A + 1, A + ns + 2, A + ns + 1], -1).reshape(-1, 3) + base); base += m * (ns + 1)
    return Vs, Ns, As, Fs, base

atlas = np.zeros((N, 2 * N, 3), np.float32); meshes = []
for var, seed in enumerate((3, 8)):
    P, par, kids, R, T, lim, r = skeleton(seed); n = len(P); print('nodes', n, 'tips', sum(not k for k in kids))
    Vs, Ns, As, Fs, base = tubes(P, par, kids, R, T, r, .0030)
    # buds at the tips and along the thinner twigs
    cand = [i for i in range(n) if (not kids[i]) or (R[i] < .0018 and r.random() < .05)]; r.shuffle(cand); cand = cand[:230]
    prof = [(0, .0), (.35, .85), (.75, 1.0), (1.0, .62)]
    for i in cand:
        d = P[i] - P[par[i]]; d /= np.linalg.norm(d) + 1e-9; p0 = curve(P[i]); p1 = curve(P[i] + d * .01); ax = p1 - p0; ax /= np.linalg.norm(ax); ax = ax + np.array([0, 0, r.choice([-1, 1]) * r.uniform(.2, .9)]); ax /= np.linalg.norm(ax)
        b = np.cross(ax, [0, 0, 1.]); b /= np.linalg.norm(b) + 1e-9; c = np.cross(b, ax); h, w = r.uniform(.010, .019), r.uniform(.0035, .0060); rnd = r.random(); ns = 5; vv, nv, av = [], [], []
        for (hh, ww) in prof:
            for k in range(ns): a = 2 * np.pi * k / ns; nr = b * np.cos(a) + c * np.sin(a); vv.append(p0 + ax * hh * h + nr * ww * w); nv.append(nr * .9 + ax * (hh - .35) * .6); av.append([.25, T[i], rnd, hh])
        f = [[j * ns + k, j * ns + (k + 1) % ns, (j + 1) * ns + k] for j in range(3) for k in range(ns)] + [[j * ns + (k + 1) % ns, (j + 1) * ns + (k + 1) % ns, (j + 1) * ns + k] for j in range(3) for k in range(ns)]
        Vs.append(np.array(vv)); Ns.append(np.array(nv)); As.append(np.array(av)); Fs.append(np.array(f) + base); base += len(vv)
    # melt collar: an irregular glossy ring where the stem's antifreeze keeps the ice soft
    ns, nr = 22, 7; vv, nv, av, f = [], [], [], []
    for i in range(ns + 1):
        a = 2 * np.pi * i / ns; R0 = .046 * (1 + .22 * np.sin(2 * a + seed) + .10 * np.sin(5 * a))
        for k in range(nr): b = np.pi * (k / (nr - 1)); q = R0 + (.030 if b < 1.57 else .055 + .02 * np.sin(4 * a + 1)) * -np.cos(b); vv.append([np.cos(a) * q, .012 * np.sin(b) * (1 + .4 * np.sin(3 * a)) - .001, np.sin(a) * q]); nv.append([np.cos(a) * -np.cos(b), np.sin(b) + .2, np.sin(a) * -np.cos(b)]); av.append([.5, 0, .5, k / (nr - 1)])
    for i in range(ns):
        for k in range(nr - 1): A = i * nr + k; f += [[A, A + 1, A + nr], [A + 1, A + nr + 1, A + nr]]
    Vs.append(np.array(vv)); Ns.append(np.array(nv)); As.append(np.array(av)); Fs.append(np.array(f) + base)
    V, Nn, A, F = map(np.concatenate, (Vs, Ns, As, Fs)); Nn /= np.linalg.norm(Nn, axis=1)[:, None]
    fn = np.cross(V[F[:, 1]] - V[F[:, 0]], V[F[:, 2]] - V[F[:, 0]]); bad = np.einsum('ij,ij->i', fn, Nn[F].sum(1)) < 0; F[bad] = F[bad][:, ::-1]; print('tris', len(F))
    meshes.append((f'fan{var}', dict(POSITION=V, NORMAL=Nn, _AFAN=A), F))
    # sheet carrying the net
    g = 22; uu, vv2 = np.meshgrid(np.linspace(0, 1, g + 1), np.linspace(0, 1, g + 1)); xy = np.stack([(uu - .5) * SX, vv2 * SY], -1).reshape(-1, 2); W = curve(xy); e = 1e-3
    tx = curve(xy + [e, 0]) - W; ty = curve(xy + [0, e]) - W; nn = np.cross(tx, ty); nn /= np.linalg.norm(nn, axis=1)[:, None]; q = np.arange(g * g); a = q // g * (g + 1) + q % g
    f = np.stack([a, a + 1, a + g + 1, a + 1, a + g + 2, a + g + 1], -1).reshape(-1, 3)
    c = xy[f].mean(1); an = np.arctan2(c[:, 0] / .80, np.maximum(c[:, 1] - .10, -1) / .92); rr = np.hypot(c[:, 0] / .80, (c[:, 1] - .1) / .92); f = f[(np.abs(an) < 1.6) & (rr < 1.08)]
    meshes.append((f'net{var}', dict(POSITION=W, NORMAL=nn, TEXCOORD_0=np.stack([(uu.reshape(-1) + var) * .5, 1 - vv2.reshape(-1)], -1)), f))
    # net texture
    M = N * SS; cov = np.zeros((M, M), np.float32); px = lambda p: np.stack([(p[..., 0] / SX + .5) * M, (1 - p[..., 1] / SY) * M], -1); mpp = M / 1.3
    def line(im, a, b, w, g=1.):
        t = np.zeros_like(im, np.uint8); 
    can = np.zeros((M, M), np.uint8); hgt = np.zeros((M, M), np.float32)
    for i in np.argsort(R)[::-1]:
        if par[i] < 0: continue
        a, b = np.round(px(P[[par[i], i]]) * 16).astype(int); w = max(2, int(round(2 * R[i] * mpp))); cv2.line(can, tuple(a.tolist()), tuple(b.tolist()), 255, w, cv2.LINE_AA, 4)
    # reticulation: voronoi cells stretched along the growth direction
    m = 5200; ang = r.uniform(-1.3, 1.3, m); q = np.sqrt(r.uniform(.01, 1, m)); X = np.stack([ang * 6.0, q * 13.5], -1); vor = Voronoi(X); inv = lambda v: np.stack([np.sin(v[:, 0] / 6.0) * v[:, 1] / 13.5 * lim(v[:, 0] / 6.0) * .80, .10 + np.cos(v[:, 0] / 6.0 * .92) * v[:, 1] / 13.5 * lim(v[:, 0] / 6.0) * .92], -1)
    VV = inv(vor.vertices); tree = cKDTree(P); net = np.zeros((M, M), np.uint8)
    for (i, j) in vor.ridge_vertices:
        if i < 0 or j < 0 or r.random() < .10: continue
        p, q2 = VV[i], VV[j]
        if vor.vertices[i][1] < .3 or max(vor.vertices[i][1], vor.vertices[j][1]) > 13.2 or max(abs(vor.vertices[i][0]), abs(vor.vertices[j][0])) > 7.5 or np.linalg.norm(p - q2) > .06: continue
        a, b = np.round(px(np.stack([p, q2])) * 16).astype(int); cv2.line(net, tuple(a.tolist()), tuple(b.tolist()), 255, int(r.choice([2, 3, 3, 4])), cv2.LINE_AA, 4)
    cov = np.maximum(can, net) / 255.; h2 = np.maximum(gaussian_filter(can / 255., 2.2) * 1.2, gaussian_filter(net / 255., 1.6) * .9)
    # travel time field
    lo = 256; gy, gx = np.mgrid[0:lo, 0:lo]; pp = np.stack([((gx + .5) / lo - .5) * SX, (1 - (gy + .5) / lo) * SY], -1).reshape(-1, 2); dd, ii = tree.query(pp, k=4); w = 1 / (dd + 1e-3) ** 2; tt = (T[ii] * w).sum(1) / w.sum(1); tt = cv2.resize(gaussian_filter(tt.reshape(lo, lo), 2).astype('f4'), (N, N))
    atlas[:, var * N:(var + 1) * N] = np.stack([cv2.resize(cov.astype('f4'), (N, N), interpolation=cv2.INTER_AREA), cv2.resize(h2.astype('f4'), (N, N), interpolation=cv2.INTER_AREA), tt], -1)
im = (np.clip(atlas, 0, 1) * 255 + .5).astype(np.uint8); Image.fromarray(im).save(f'{texd}/enc_fan_net.webp', quality=86, method=6); Image.fromarray(im).save(f'{raw}/net.png')
write_glb(f'{raw}/fan_raw.glb', meshes)
