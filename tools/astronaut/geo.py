"""Patch based modelling kit. Every surface is a grid patch (nv x nu) with one rectangular UV island in metres."""
import numpy as np
A = lambda *a: np.array(a, float)
def nrm(v): v = np.asarray(v, float); return v / (np.linalg.norm(v, axis=-1, keepdims=True) + 1e-15)

class Patch:
    def __init__(s, P, part, paint=None, group='hard', bone=None, weights=None, hi=None, dens=1., wh=None, lod=(2, 2), flip=None, keep=False, **data):
        s.P = np.asarray(P, float); s.part = part; s.paint = paint or part; s.group = group; s.bone = bone; s.weights = weights
        s.hi = hi; s.dens = dens; s.lod = lod; s.keep = keep; s.data = data
        nv, nu = s.P.shape[:2]
        lu = np.linalg.norm(np.diff(s.P, axis=1), axis=2); lv = np.linalg.norm(np.diff(s.P, axis=0), axis=2)
        # parameter lines -> uv: average arc length
        cu = np.r_[0, np.cumsum(np.maximum(lu.max(0) * .6 + lu.mean(0) * .4, 1e-5))]; cv = np.r_[0, np.cumsum(np.maximum(lv.max(1) * .5 + lv.mean(1) * .5, 1e-5))]
        s.u, s.v = cu, cv; s.wh = wh or (cu[-1], cv[-1])
        s.flip = bool(flip)
    def lodgrid(s, l):
        """index subsets for lod l"""
        nv, nu = s.P.shape[:2]
        if l == 0 or s.keep: return np.arange(nv), np.arange(nu)
        a = max(2, int(np.ceil((nv - 1) / s.lod[0])) + 1); b = max(4 if nu > 6 else 2, int(np.ceil((nu - 1) / s.lod[1])) + 1)
        return np.unique(np.round(np.linspace(0, nv - 1, a)).astype(int)), np.unique(np.round(np.linspace(0, nu - 1, b)).astype(int))

class Model:
    def __init__(s): s.p = []
    def add(s, *patches):
        for q in patches:
            if isinstance(q, (list, tuple)): s.add(*q)
            else: s.p.append(q)
        return patches[0] if len(patches) == 1 else patches

def frame(axis, up=(0, 1, 0)):
    """3x3 rows (x,y,z): local y -> axis"""
    y = nrm(axis); u = A(*up)
    if abs(u @ y) > .95: u = A(0, 0, 1)
    z = nrm(u - y * (u @ y)); x = np.cross(y, z); return np.stack([x, y, z])

def lathe(prof, c, axis, part, n=24, up=(0, 1, 0), arc=(0, 2 * np.pi), **k):
    """prof: [(r, h)...] revolved about axis (local y). Outward facing if h increases for constant r."""
    F = frame(axis, up); pr = np.array(prof, float); th = np.linspace(arc[0], arc[1], n + 1)
    P = np.array(c, float) + (pr[:, 0, None, None] * (np.cos(th)[None, :, None] * F[2] + np.sin(th)[None, :, None] * F[0]) + pr[:, 1, None, None] * F[1])
    return Patch(P, part, **k)

def tube(path, r, part, n=8, caps=True, close=False, **k):
    path = np.array(path, float); m = len(path); T = np.gradient(path, axis=0); T = nrm(T)
    r = np.full(m, r) if np.isscalar(r) else np.array(r, float)
    N = np.zeros_like(T); a = A(0, 1, 0) if abs(T[0][1]) < .9 else A(1, 0, 0); N[0] = nrm(a - T[0] * (a @ T[0]))
    for i in range(1, m): N[i] = nrm(N[i - 1] - T[i] * (N[i - 1] @ T[i]))
    B = np.cross(T, N); th = np.linspace(0, 2 * np.pi, n + 1)
    P = path[:, None] + r[:, None, None] * (np.cos(th)[None, :, None] * N[:, None] + np.sin(th)[None, :, None] * B[:, None])
    if caps: P = np.concatenate([np.repeat(path[:1, None], n + 1, 1), P, np.repeat(path[-1:, None], n + 1, 1)])
    return Patch(P, part, **k)

def bez(pts, n):
    from scipy.interpolate import CubicSpline
    pts = np.array(pts, float); t = np.r_[0, np.cumsum(np.linalg.norm(np.diff(pts, axis=0), axis=1))]
    return CubicSpline(t, pts)(np.linspace(0, t[-1], n))

def rbox(c, size, b, part, R=None, seg=2, div=(0, 0, 0), sides='xXyYzZ', warp=None, **k):
    """rounded box; c centre, size full extents, b bevel, R rows = local axes, div extra inner divisions, warp(local pts)->pts"""
    h = np.array(size, float) / 2; b = min(b, h.min() * .98); R = np.eye(3) if R is None else np.array(R, float); out = []
    def line(ax):
        t = np.linspace(0, 1, seg + 1); e = b * (1 - np.cos(t * np.pi / 2)) if 0 else b * t
        inner = np.linspace(-h[ax] + b, h[ax] - b, div[ax] + 2)
        return np.r_[-h[ax] + e[:-1], inner, (h[ax] - e[:-1])[::-1]]
    for ax, sg, nm in ((0, -1, 'x'), (0, 1, 'X'), (1, -1, 'y'), (1, 1, 'Y'), (2, -1, 'z'), (2, 1, 'Z')):
        if nm not in sides: continue
        i, j = (ax + 1) % 3, (ax + 2) % 3
        if sg < 0: i, j = j, i
        a, d = line(i), line(j); Q = np.zeros((len(d), len(a), 3)); Q[..., ax] = sg * h[ax]; Q[..., i] = a[None]; Q[..., j] = d[:, None]
        core = np.clip(Q, -(h - b), h - b); dv = Q - core; 
        # equal-angle bevel
        l = np.linalg.norm(dv, axis=2, keepdims=True); Q = core + dv / np.maximum(l, 1e-12) * b
        if warp: Q = warp(Q)
        out.append(Patch(np.array(c, float) + Q @ R, part, **k))
    return out

def disc(c, axis, r, part, n=20, up=(0, 1, 0), **k): return lathe([(r, 0), (r * .5, 0), (0, 0)], c, axis, part, n, up, **k)

# ---------- assembling ----------
def corner_normals(V, F, thr=42):
    """V verts, F quads (n,4) maybe degenerate. area weighted, split by angle; vertices merged by position."""
    key = np.round(V * 2e5).astype(np.int64); _, inv = np.unique(key, axis=0, return_inverse=True); inv = inv.ravel()
    p = V[F]; fn = np.cross(p[:, 2] - p[:, 0], p[:, 3] - p[:, 1]); ar = np.linalg.norm(fn, axis=1); un = fn / (ar[:, None] + 1e-20)
    nf = len(F); cv = inv[F].ravel(); cf = np.repeat(np.arange(nf), 4)
    # angle weights
    e1 = nrm(np.roll(p, -1, 1) - p); e0 = nrm(np.roll(p, 1, 1) - p); ang = np.arccos(np.clip((e1 * e0).sum(2), -1, 1)).ravel(); ang[~np.isfinite(ang)] = 0
    order = np.argsort(cv, kind='stable'); cvs = cv[order]; starts = np.r_[0, np.flatnonzero(np.diff(cvs)) + 1, len(cvs)]
    N = np.zeros((nf * 4, 3)); ct = np.cos(np.radians(thr))
    for a, b in zip(starts[:-1], starts[1:]):
        idx = order[a:b]; f = cf[idx]; U = un[f]; M = (U @ U.T) > ct; w = (ar[f] ** .5 * ang[idx])[None] * M
        N[idx] = w @ U
    N = nrm(N); bad = ~np.isfinite(N).all(1) | (np.linalg.norm(N, axis=1) < .5); N[bad] = un[cf[bad]]
    return N.reshape(-1, 4, 3)

def pack(rects, size, margin):
    """skyline packing of (w,h) px rects; returns pos + rotated flags or None"""
    order = sorted(range(len(rects)), key=lambda i: -max(rects[i])); sky = [(0, 0, size)]; pos = [None] * len(rects)
    def fit(w):
        best = None
        for i in range(len(sky)):
            x = sky[i][0]
            if x + w > size: continue
            y = 0; rem = w; j = i
            while rem > 0:
                y = max(y, sky[j][1]); rem -= sky[j][2]; j += 1
                if j == len(sky) and rem > 0: y = 1e9; break
            if best is None or y < best[1]: best = (x, y)
        return best
    for i in order:
        w, h = rects[i][0] + margin, rects[i][1] + margin; c = []
        for rot, (a, b) in enumerate(((w, h), (h, w))):
            f = fit(a)
            if f and f[1] + b <= size: c.append((f[1] + b, rot, f, a, b))
        if not c: return None
        _, rot, (x, y), a, b = min(c); pos[i] = (x + margin // 2, y + margin // 2, rot)
        new = []; 
        for (sx, sy, sw) in sky:
            if sx + sw <= x or sx >= x + a: new.append((sx, sy, sw)); continue
            if sx < x: new.append((sx, sy, x - sx))
            if sx + sw > x + a: new.append((x + a, sy, sx + sw - x - a))
        new.append((x, y + b, a)); new.sort(); sky = []
        for q in new:
            if sky and sky[-1][1] == q[1] and sky[-1][0] + sky[-1][2] == q[0]: sky[-1] = (sky[-1][0], q[1], sky[-1][2] + q[2])
            else: sky.append(q)
    return pos

def layout(patches, size, margin=6, fixed=0):
    lo, hi = 50., 4000.
    for _ in range(22):
        m = (lo * hi) ** .5; r = [(max(3, int(np.ceil(p.wh[0] * m * p.dens))), max(3, int(np.ceil(p.wh[1] * m * p.dens)))) for p in patches]
        q = pack(r, size, margin)
        if q: lo = m; best = (m, r, q)
        else: hi = m
    m, r, q = best; print('atlas px/m', round(m), 'fill', round(sum(a * b for a, b in r) / size ** 2, 3))
    for p, (w, h), (x, y, rot) in zip(patches, r, q): p.isl = (x, y, w, h, rot)
    return m

def mesh_of(patches, size, lod=0):
    """-> V (per grid vertex), F quads, UV per corner(px), patch id per face, corner normals, param coords per corner"""
    V, F, UV, PID, PAR = [], [], [], [], []; o = 0
    for k, p in enumerate(patches):
        jj, ii = p.lodgrid(lod); G = p.P[np.ix_(jj, ii)]; nv, nu = G.shape[:2]; x, y, w, h, rot = p.isl
        us = p.u[ii] / p.u[-1]; vs = p.v[jj] / p.v[-1]; uu, vv = np.meshgrid(us, vs)
        px = np.stack([x + .5 + uu * (w - 1), y + .5 + vv * (h - 1)], -1) if not rot else np.stack([x + .5 + vv * (h - 1), y + .5 + uu * (w - 1)], -1)
        a = np.arange(nv * nu).reshape(nv, nu); q = np.stack([a[:-1, :-1], a[:-1, 1:], a[1:, 1:], a[1:, :-1]], -1).reshape(-1, 4)
        if p.flip: q = q[:, ::-1]
        V.append(G.reshape(-1, 3)); F.append(q + o); UV.append(px.reshape(-1, 2)[q]); PID.append(np.full(len(q), k)); PAR.append(np.stack([uu, vv], -1).reshape(-1, 2)[q]); o += nv * nu
    return np.concatenate(V), np.concatenate(F), np.concatenate(UV), np.concatenate(PID), np.concatenate(PAR)
