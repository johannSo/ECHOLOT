"""Assemble parts, lay out atlases, rasterise texel data. -> work/mesh_<group>.npz, work/tex_<group>.npz  (then paint.py, export.py)"""
import sys, pickle
from common import *
from geo import *
import hard, soft_parts as S, nat
SIZE = int(os.environ.get('ASTRO_SIZE', '2048'))

def group_mesh(parts, lod):
    """-> dict with per-face-corner data; V is per part vertex list"""
    V, F, UV, PID, PAR, SRC = [], [], [], [], [], []; o = 0
    for k, p in enumerate(parts):
        x, y, w, h, rot = p.isl
        if isinstance(p, S.MeshPart):
            uv = p.UV[..., ::1]; a, b = uv[..., 0], uv[..., 1]
            px = np.stack([x + 2 + a * (w - 5), y + 2 + b * (h - 5)], -1) if not rot else np.stack([x + 2 + b * (h - 5), y + 2 + a * (w - 5)], -1)
            V.append(p.V); F.append(p.F + o); UV.append(px); PID.append(np.full(len(p.F), k)); PAR.append(uv); SRC.append(np.full(len(p.V), k)); o += len(p.V); continue
        jj, ii = p.lodgrid(lod); G = p.P[np.ix_(jj, ii)]; nv, nu = G.shape[:2]
        us = p.u[ii] / p.u[-1]; vs = p.v[jj] / p.v[-1]; uu, vv = np.meshgrid(us, vs)
        px = np.stack([x + .5 + uu * (w - 1), y + .5 + vv * (h - 1)], -1) if not rot else np.stack([x + .5 + vv * (h - 1), y + .5 + uu * (w - 1)], -1)
        a = np.arange(nv * nu).reshape(nv, nu); q = np.stack([a[:-1, :-1], a[:-1, 1:], a[1:, 1:], a[1:, :-1]], -1).reshape(-1, 4)
        if p.flip: q = q[:, ::-1]
        V.append(G.reshape(-1, 3)); F.append(q + o); UV.append(px.reshape(-1, 2)[q]); PID.append(np.full(len(q), k)); PAR.append(np.stack([uu, vv], -1).reshape(-1, 2)[q]); SRC.append(np.full(nv * nu, k)); o += nv * nu
    return dict(V=np.concatenate(V), F=np.concatenate(F), UV=np.concatenate(UV), PID=np.concatenate(PID), PAR=np.concatenate(PAR), SRC=np.concatenate(SRC))

def par_t(p, par):
    """uv param -> (theta fraction, t fraction) in source index space"""
    nv, nu = p.P.shape[:2]; return np.interp(par[:, 0] * p.u[-1], p.u, np.arange(nu)) / (nu - 1), np.interp(par[:, 1] * p.v[-1], p.v, np.arange(nv)) / (nv - 1)

def weights_of(parts, m, bones):
    W = np.zeros((len(m['V']), len(bones))); bi = {b: i for i, b in enumerate(bones)}
    # param per vertex
    par = np.zeros((len(m['V']), 2)); par[m['F'].ravel()] = m['PAR'].reshape(-1, 2)
    for k, p in enumerate(parts):
        sel = np.flatnonzero(m['SRC'] == k)
        if p.bone: W[sel, bi[p.bone]] = 1; continue
        if isinstance(p, S.MeshPart):
            for b, w in p.W.items(): W[sel, bi[b]] = w
            continue
        _, t = par_t(p, par[sel]); wf = p.weights
        if isinstance(wf, tuple):
            _, nm, th0, th1, t0, t1 = wf; d = S.WF[nm](m['V'][sel], t0 + (t1 - t0) * t)
        else: d = S.WF[wf](m['V'][sel], t)
        for b, w in d.items(): W[sel, bi[b]] += w
    W = np.clip(W, 0, None); return W / W.sum(1, keepdims=True)

def texels(m, N, size):
    """rasterise: tri id, position, interpolated normal, dual basis gx, gy (3 per tri)"""
    F = m['F']; T = np.concatenate([F[:, [0, 1, 2]], F[:, [0, 2, 3]]]); cor = np.concatenate([np.tile([0, 1, 2], (len(F), 1)), np.tile([0, 2, 3], (len(F), 1))]); fi = np.tile(np.arange(len(F)), 2)
    uv = m['UV'][fi[:, None], cor]; tri, b = nat.raster(size, size, uv); ok = tri >= 0; t = tri[ok]; bb = b[ok]
    P3 = m['V'][T]; N3 = N[fi[:, None], cor]; p = np.einsum('nk,nkc->nc', bb, P3[t]); n = nrm(np.einsum('nk,nkc->nc', np.clip(bb, 0, 1), N3[t])); par = np.einsum('nk,nkc->nc', bb, m['PAR'][fi[:, None], cor][t])
    e1 = P3[:, 1] - P3[:, 0]; e2 = P3[:, 2] - P3[:, 0]; d1 = uv[:, 1] - uv[:, 0]; d2 = uv[:, 2] - uv[:, 0]
    return dict(ok=ok, t=t, p=p, n=n, par=par, pid=m['PID'][fi[t]].astype(np.int16), e1=e1, e2=e2, d1=d1, d2=d2)

def duals(x, n):
    """three.js derivative tangent frame: grad of px / py on the surface, projected perpendicular to the shading normal"""
    t = x['t']; q0, q1, s0, s1 = x['e1'][t], x['e2'][t], x['d1'][t], x['d2'][t]
    q1p = np.cross(q1, n); q0p = np.cross(n, q0); den = (np.cross(q0, q1) * n).sum(1, keepdims=True); den = np.where(np.abs(den) < 1e-14, 1e-14, den)
    return (q1p * s0[:, :1] + q0p * s1[:, :1]) / den, (q1p * s0[:, 1:] + q0p * s1[:, 1:]) / den

if __name__ == '__main__':
    Ms = S.all_soft(); Mh = hard.all_hard(); allp = Ms.p + Mh.p
    for q in Mh.p:
        if getattr(q, 'weights', None): pass
    out = {}
    for g in ('soft', 'hard'):
        parts = [p for p in allp if p.group == g]; layout(parts, SIZE, margin=8 if SIZE > 1500 else 5)
        res = {}
        for lod in (0, 1):
            m = group_mesh(parts, lod); N = corner_normals(m['V'], m['F']); res[lod] = (m, N)
            print(g, 'lod', lod, 'tris', sum(len(set(f)) - 2 for f in m['F'].tolist()))
        x = texels(*res[0], SIZE); out[g] = dict(parts=parts, mesh=res, tex=x); print(g, 'texel cover', x['ok'].mean().round(3))
    pickle.dump(out, open(WORK + '/build.pkl', 'wb'), protocol=4)
