"""Mika's skin, brows, eyes, lashes. Procedural anatomy painting in the ICT face UV tile. -> work/face_*.png, eye_*.png, face.npz"""
import pickle
from common import *
from geo import *
import nat
from soft_parts import sst
from build import duals
from PIL import Image, ImageDraw
from scipy.ndimage import gaussian_filter, distance_transform_edt
from scipy.interpolate import CubicSpline
SIZE = int(os.environ.get('FACE_SIZE', '2048'))
h = np.load(WORK + '/head.npz'); T = pickle.load(open(WORK + '/head_topo.pkl', 'rb')); X = h['X']; vt = T['vt']; HO, Fr = h['HO'], h['Fr']
LM = [1225,1888,1052,367,1719,1722,2199,1447,966,3661,4390,3927,3924,2608,3272,4088,3443,268,493,1914,2044,1401,3615,4240,4114,2734,2509,978,4527,4942,4857,1140,2075,1147,4269,3360,1507,1542,1537,1528,1518,1511,3742,3751,3756,3721,3725,3732,5708,5695,2081,0,4275,6200,6213,6346,6461,5518,5957,5841,5702,5711,5533,6216,6207,6470,5517,5966]
F = np.array(T['f'][:9230]); FU = np.array([[vt[i] for i in u] for u in T['fuv'][:9230]]); vuv = np.zeros((len(X), 2)); vuv[F.ravel()] = FU.reshape(-1, 2)
# cull what the comm cap / collar hides
d = nrm(X - HO); ph = np.degrees(np.arccos(np.clip(d @ Fr[1], -1, 1))); th = np.arctan2(d @ Fr[0], d @ Fr[2])
from head import rim
hid = (ph > rim(th) + 7) | (X[:, 1] < 1.565); keep = ~hid[F].all(1) & ~(ph > rim(th) + 11)[F].any(1); TUCK = d * -(.006 * np.clip((ph - rim(th) - 1.5) / 5, 0, 1) * (X[:, 1] > 1.60))[:, None]; F0 = F; F, FU = F[keep], FU[keep]; print('face quads', len(F))
def vn(V):
    n = np.cross(V[F0[:, 2]] - V[F0[:, 0]], V[F0[:, 3]] - V[F0[:, 1]]); N = np.zeros_like(V); [np.add.at(N, F0[:, k], n) for k in range(4)]; return nrm(N)
Nv = vn(X)
m = dict(V=X, F=F, UV=np.stack([FU[..., 0] * SIZE, (1 - FU[..., 1]) * SIZE], -1), PID=np.zeros(len(F), int), PAR=FU)
from build import texels
import gc; x = texels(m, Nv[F], SIZE); [x.__setitem__(k, x[k].astype(np.float32)) for k in ('p', 'n', 'par')]; gc.collect(); ok = x['ok']; idx = np.zeros((SIZE, SIZE), np.int64); idx[ok] = np.arange(len(x['t'])); i2 = distance_transform_edt(~ok, return_distances=False, return_indices=True); I = idx[i2[0], i2[1]]
del idx, i2; F4 = np.float32; p = x['p'][I].astype(F4); n = x['n'][I].astype(F4); [x.pop(k) for k in ('p', 'n', 'par', 'pid', 'ok')]; tI = x['t'][I].astype(np.int32); del I; sh = (SIZE, SIZE); L = X[LM]; U = np.stack([vuv[LM][:, 0] * SIZE, (1 - vuv[LM][:, 1]) * SIZE], 1)
def g(c, s, sy=None):
    q = p - np.asarray(c, F4); sy = sy or s; return np.exp(-F4(.5) * ((q[..., 0] / s) ** 2 + (q[..., 1] / sy) ** 2 + (q[..., 2] / max(s, .012)) ** 2))
def fb(f, o=4, ga=.55, seed=1, sc=(1, 1, 1)): return nat.fbm(p * np.array(sc), f, o, ga, seed).reshape(sh)
def rgb(*c): return np.array(c, np.float32) / F4(255)
def mix(a, b, k): k = np.asarray(k, F4)[..., None]; return (a * (1 - k) + b * k).astype(F4)
f1, f2, f3, f4 = fb(28, 5, .55, 3), fb(120, 4, .6, 5), fb(650, 3, .6, 7), fb(11, 3, .5, 9)
col = np.broadcast_to(rgb(201, 157, 132), sh + (3,)).copy(); H = np.zeros(sh, F4); ro = np.full(sh, .50, F4)
sg = lambda i, j, w=.5: L[i] * (1 - w) + L[j] * w
eR, eL = L[36:42].mean(0), L[42:48].mean(0); nose = L[30]; mouth = L[48:60].mean(0); chin = L[8]; brow = L[17:27].mean(0)
print('landmarks', dict(eR=eR.round(3), eL=eL.round(3), nose=nose.round(3), mouth=mouth.round(3), chin=chin.round(3)))
# zones
fore = sst(brow[1] + .004, brow[1] + .03, p[..., 1]); col = mix(col, rgb(207, 166, 136), fore * .55)
red = np.zeros(sh, F4)
for e, s in ((eR, 1), (eL, -1)):
    ck = np.array([e[0] * 1.32, (e[1] + mouth[1]) / 2 + .004, e[2] + .004]); red += .60 * g(ck, .017, .014) * (1.12 if s > 0 else .95)
red += .75 * g(nose, .010) + .45 * g(L[31] + [0, .004, .004], .007) + .45 * g(L[35] + [0, .004, .004], .007) + .22 * g(chin + [0, .012, 0], .014) + .12 * g(brow, .012, .016)
red *= .72 + .6 * (f2 - .5) + .9 * (f1 - .5); col = mix(col, rgb(192, 118, 98), np.clip(red, 0, 1) * .62)
per = g(mouth + [0, -.004, 0], .026, .019) * .30 + .25 * sst(1.625, 1.59, p[..., 1]); col = mix(col, rgb(184, 146, 122), np.clip(per, 0, 1))
for e in (eR, eL):
    s = np.sign(e[0]); ub = g(e + [-s * .004, -.0125, .002], .0125, .0042); col = mix(col, rgb(160, 112, 104), np.clip(ub * (.8 + f2 - .5), 0, 1) * .42); cr = g(e + [0, .0085, .0], .014, .0045); col = mix(col, rgb(172, 118, 98), cr * .42); ic = g(e + [-s * .017, -.001, .0], .0045); col = mix(col, rgb(158, 104, 92), ic * .5)
# mottling, tiny vessels, freckles, a few moles
col *= (1 + (f1 - .5) * .13 + (f2 - .5) * .085 + (f3 - .5) * .055)[..., None]; col = mix(col, rgb(206, 140, 118), np.clip((f2 - .56) * 2.2, 0, 1) * .18); col = mix(col, rgb(210, 176, 140), np.clip((f1 - .55) * 3, 0, 1) * .22)
w1, w2, wi = [a.reshape(sh) for a in nat.worley(p, 235, 41)]; zone = np.clip(g(nose + [0, .012, 0], .034, .018) * 1.1 + .15, 0, 1); fr = (wi > .72) * (1 - sst(.10 + .16 * (wi - .72) / .28, .26 + .2 * (wi - .72) / .28, w1)); col = mix(col, rgb(150, 98, 70), np.clip(fr * zone * .42, 0, 1))
for q, r, a in ((sg(33, 54, .0) + np.array([-.047, .010, .02]), .0010, .85), (sg(8, 54, .5) + np.array([-.010, -.004, .005]), .0007, .7), (eR + np.array([.022, -.026, .012]), .0008, .65), (brow + np.array([.030, .034, .01]), .0006, .6)):
    # snap mole to the surface
    v = X[np.unique(F)]; q = v[np.argmin(np.linalg.norm(v - q, axis=1))]; dd = np.linalg.norm(p - q, axis=-1); k = 1 - sst(r * .6, r * 1.3, dd + (f3 - .5) * r * .8); col = mix(col, rgb(96, 58, 44), k * a); H += k * .00018
# pores and fine lines ------------------------------------------------------
pw1, _, pid = [a.reshape(sh) for a in nat.worley(p, 900, 51)]; pq1, _, _ = [a.reshape(sh) for a in nat.worley(p, 1500, 53)]
pz = np.clip(g(nose + [0, .010, 0], .016, .020) * 1.2 + .8 * g(np.array([eR[0] * .85, nose[1], nose[2] + .02]), .016) + .8 * g(np.array([eL[0] * .85, nose[1], nose[2] + .02]), .016) + .35 * fore + .30, 0, 1.1)
por = np.exp(-(pw1 / .30) ** 2) * (.4 + pid) ; H -= por * .000060 * pz; H -= np.exp(-(pq1 / .35) ** 2) * .000022; col *= (1 - .10 * por * pz)[..., None]; H += (fb(2600, 2, .6, 13) - .5) * .000030 + (f3 - .5) * .00005 + (f2 - .5) * .00012
fl = nat.fbm(p * np.array([.22, 1.6, .5]), 210, 3, .6, 61).reshape(sh); H -= np.clip(fl - .56, 0, 1) ** 1.0 * .0011 * fore                               # forehead
for y_, a in ((.036, .00020), (.049, .00016)): yy = p[..., 1] - (brow[1] + y_ + .004 * np.cos(p[..., 0] / .02) + (f4 - .5) * .010); H -= a * np.exp(-(yy / .0011) ** 2) * np.exp(-(p[..., 0] / .032) ** 2) * (.4 + f1)
for e in (eR, eL):
    s = np.sign(e[0]); q = p - (e + [s * .020, -.002, .006]); rr = np.hypot(q[..., 0], q[..., 1]); a = np.arctan2(q[..., 1], q[..., 0] * s); cf = np.exp(-((rr - .010) / .006) ** 2) * np.exp(-(a / .8) ** 2); H -= cf * .00022 * np.clip(np.sin(a * 13 + (f2 - .5) * 3), 0, 1) ** 2     # crow's feet
    q = p - (e + [0, -.012, 0]); H -= .00012 * np.exp(-((q[..., 1] + 9 * q[..., 0] ** 2) / .0011) ** 2) * np.exp(-(q[..., 0] / .012) ** 2)
# lips ------------------------------------------------------------------------
SS = 2; big = SIZE * SS; gc.collect()
def poly(ix, closed=True, blur=5.):
    q = U[ix]; q = np.r_[q, q[:1]]; t = np.r_[0, np.cumsum(np.linalg.norm(np.diff(q, axis=0), axis=1))]; c = CubicSpline(t, q, bc_type='periodic')(np.linspace(0, t[-1], 240)); im = Image.new('L', (SIZE, SIZE), 0); ImageDraw.Draw(im).polygon([tuple(a) for a in c], fill=255); return np.asarray(im, float) / 255
raw = poly(list(range(48, 60))); lip = gaussian_filter(raw, 5.5); lip = sst(.30 + (f3 - .5) * .35, .72 + (f3 - .5) * .35, lip)
yy, xx = np.mgrid[0:SIZE, 0:SIZE]; up = (p[..., 1] > (L[62][1] + L[66][1]) / 2)
lc = np.where(up[..., None], rgb(166, 98, 90), rgb(180, 110, 100)); lc = lc * (1 + (f2 - .5) * .25 + (f3 - .5) * .15)[..., None]; col = mix(col, lc, lip * .80)
cre = nat.fbm(np.stack([p[..., 0] * 1.0, p[..., 1] * .16, p[..., 2] * .3], -1), 620, 3, .6, 71).reshape(sh); H -= lip * np.clip(cre - .5, 0, 1) * .0009; ro = ro * (1 - lip) + lip * (.36 + (cre - .5) * .3); col *= (1 - lip * np.clip(cre - .52, 0, 1) * .9)[..., None]
inn = gaussian_filter(poly(list(range(60, 68))), 3.0); col = mix(col, rgb(96, 44, 42), np.clip(inn * 1.4, 0, 1) * .8)
# roughness ---------------------------------------------------------------------
tz = np.clip(g(nose + [0, .015, 0], .013, .03) + .7 * fore * np.exp(-(p[..., 0] / .03) ** 2) + .4 * g(chin + [0, .012, 0], .014), 0, 1); ro = ro - .10 * tz * (1 - lip) + (f3 - .5) * .10 + por * .10 + (f2 - .5) * .08
# brows ---------------------------------------------------------------------------
rng = np.random.default_rng(12); im = Image.new('L', (big, big), 0); dr = ImageDraw.Draw(im); im2 = Image.new('L', (big, big), 0); dr2 = ImageDraw.Draw(im2); mpp = np.linalg.norm(X[LM[21]] - X[LM[17]]) / np.linalg.norm(U[21] - U[17]) / SS   # m per supersampled px
for ids_, s in ((list(range(17, 22)), 1), (list(range(26, 21, -1)), -1)):   # outer -> inner; U left/right mirrored
    q = U[ids_][::-1] * SS; t = np.linspace(0, 1, 5); cs = CubicSpline(t, q); dcs = cs.derivative(); inward = np.sign(q[-1][0] - q[0][0])
    for k in range(900):
        a = rng.beta(1.15, 1.25); a = np.clip(a * 1.04 - .02, 0, 1); wid = .0043 * (1 - .62 * a ** 1.5) * (.55 + .45 * min(1, a * 6)); o = rng.normal(0, .42) * wid; base = cs(a); tg = dcs(a); tg /= np.linalg.norm(tg); nm = np.array([0, -1.])
        ln_ = rng.uniform(.0050, .0088) * (1 - .30 * a) / mpp; up_ = np.interp(a, [0, .12, .4, 1], [1.25, .85, .42, .12]) + rng.normal(0, .14) - np.clip(o / wid, -1, 1) * .28; ang = tg * np.cos(up_) + nm * np.sin(up_); P0 = base + nm * (o / mpp) + nm * (.0006 / mpp)
        pts = [P0 + ang * ln_ * u + tg * ln_ * .22 * u * u for u in np.linspace(0, 1, 6)]
        for j in range(5): dr.line([tuple(pts[j]), tuple(pts[j + 1])], fill=int(255 * (1 - .10 * j) * rng.uniform(.55, 1)), width=max(1, int(round([2.6, 2.6, 2.2, 1.6, 1][j] * SIZE / 2048))))
        dr2.ellipse((P0[0] - 22, P0[1] - 16, P0[0] + 22, P0[1] + 16), fill=70)
bw = np.asarray(im.resize((SIZE, SIZE), Image.BOX), float) / 255; bs = gaussian_filter(np.asarray(im2.resize((SIZE, SIZE), Image.BOX), float) / 255, 9); col = mix(col, rgb(120, 86, 68), np.clip(bs * 1.0, 0, .52)); hair = rgb(46, 32, 24) * (1 + (f3 - .5) * .5)[..., None]; col = mix(col, hair, np.clip(bw * 1.35, 0, .96)); H += gaussian_filter(bw, .6) * .00016; ro = ro + bw * .30
# peach fuzz sideburn shadow under the cap rim + lid margins --------------------------
lids = np.zeros(sh)
for ids_ in (range(36, 42), range(42, 48)):
    q = poly(list(ids_)); dist = distance_transform_edt(q < .5) * mpp * SS; k = np.exp(-(dist / .0011) ** 2) * (q < .5); upm = p[..., 1] > L[list(ids_)].mean(0)[1]; col = mix(col, np.where(upm[..., None], rgb(88, 54, 46), rgb(150, 96, 84)), np.clip(k * np.where(upm, .80, .55), 0, 1)); ro = ro * (1 - k) + k * .30
ao = np.load(WORK + '/ao_face.npy') if os.path.exists(WORK + '/ao_face.npy') else np.ones((8, 8), np.float32); ao = np.clip(np.asarray(Image.fromarray(ao.astype(np.float32)).resize((SIZE, SIZE), Image.BILINEAR)), 0, 1); nk = (1 - sst(.05, .24, ao)) * (np.linalg.norm(p - (nose + np.array([0, -.010, .012])), axis=-1) < .022); col = mix(col, rgb(46, 20, 17), nk); ro = ro + (.95 - ro) * nk; H *= 1 - nk; col *= (.80 + .20 * sst(.0, .5, ao))[..., None]; ao = np.clip(ao * 1.35, .1, 1)
ts = np.zeros(sh + (3,), F4); hx, hy = np.gradient(H, axis=1).astype(F4), np.gradient(H, axis=0).astype(F4)
for r0 in range(0, SIZE, 128):                 # tangent space normals in strips (memory)
    q_ = slice(r0, r0 + 128); nn_ = n[q_].astype(float); gx, gy = duals({**{q: x[q] for q in ('e1', 'e2', 'd1', 'd2')}, 't': tI[q_].ravel()}, nn_.reshape(-1, 3)); gx = np.nan_to_num(gx.reshape(nn_.shape)); gy = np.nan_to_num(gy.reshape(nn_.shape))
    gr = hx[q_][..., None] * gx + hy[q_][..., None] * gy; gl = np.linalg.norm(gr, axis=-1, keepdims=True); gr /= np.maximum(1, gl / .8); Nt = nrm(nn_ - gr); s_ = 1 / np.maximum(np.maximum(np.linalg.norm(gx, axis=-1), np.linalg.norm(gy, axis=-1)), 1e-9)[..., None]
    Mx = np.stack([gx * s_, -gy * s_, nn_], -1); det = np.linalg.det(Mx); bad = ~(np.abs(det) > .03); Mx[bad] = np.eye(3); q = np.linalg.solve(Mx, Nt[..., None])[..., 0]; q[bad] = (0, 0, 1); ts[q_] = nrm(q)
sv = lambda a, nme: Image.fromarray((np.clip(a, 0, 1) * 255 + .5).astype(np.uint8)).save(f'{WORK}/{nme}.png')
sv(col, 'face_color'); sv(ts * .5 + .5, 'face_normal'); sv(np.stack([ao, np.clip(ro, .2, 1), np.zeros(sh)], -1), 'face_orm')
# ------------------------------------------------------------------ eye texture
E = 512; yy, xx = np.mgrid[0:E, 0:E]; u, v = (xx + .5) / E * 2 - 1, (yy + .5) / E * 2 - 1; r = np.hypot(u, v); a = np.arctan2(v, u); RI = .388; q3 = np.stack([u * 3, v * 3, u * 0], -1)
N3 = lambda f, o, s, pp=q3: nat.fbm(pp, f, o, .55, s).reshape(E, E)
sc = np.broadcast_to(rgb(222, 212, 202), (E, E, 3)).copy(); sc = mix(sc, rgb(206, 160, 146), sst(.62, 1.0, np.abs(u)) * .65); 
vein = np.abs(nat.fbm(np.stack([np.cos(a) * 2.2, np.sin(a) * 2.2, r * 1.1], -1), 3.2, 4, .6, 5).reshape(E, E) - .5); sc = mix(sc, rgb(186, 92, 82), np.exp(-(vein / .012) ** 2) * sst(.50, .95, r) * .24); sc *= (1 - .45 * 0 * v - 0 * sst(.5, 1., v))[..., None]
ra = r / RI; fib = nat.fbm(np.stack([np.cos(a) * 9, np.sin(a) * 9, ra * .7], -1), 2.4, 4, .62, 9).reshape(E, E); fib2 = nat.fbm(np.stack([np.cos(a) * 24, np.sin(a) * 24, ra * 1.4], -1), 2.4, 3, .6, 19).reshape(E, E); col_ir = mix(np.broadcast_to(rgb(92, 98, 82), (E, E, 3)), rgb(126, 88, 48), sst(.78, .42, ra + (fib - .5) * .45)); k = (.62 + 1.1 * (fib - .5) + .8 * (fib2 - .5)) * (1 + .5 * sst(-.2, .9, v / RI)); ir = col_ir * (k * 1.32)[..., None]; ir *= (1 - .72 * sst(.80, 1.0, ra))[..., None]; ir *= (1 - .60 * sst(.05, 1.0, -v / RI))[..., None]
pup = sst(.375, .335, ra + (fib - .5) * .02); ir = mix(ir, rgb(6, 5, 5), pup); eye = mix(sc, ir, sst(1.045, .955, ra)); eye *= (1 - .62 * sst(.02, .36, -v + .06 * u * u) - .22 * sst(.22, .42, v) - .25 * sst(.55, .9, np.abs(u)))[..., None]; eye[:26, :26] = rgb(30, 21, 17); eye[-26:, :26] = rgb(70, 26, 26)
er = np.full((E, E), .06); er[:26, :26] = .7; er[-26:, :26] = .5; sv(eye, 'eye_color'); sv(np.stack([np.ones((E, E)), er, np.zeros((E, E))], -1), 'eye_orm')
# geometry of eyes ---------------------------------------------------------------
import pickle as pk
def eyeball(c, R, nv=16, nu=28):
    ph_ = np.r_[np.linspace(0, .50, 9), np.linspace(.62, 1.5, nv - 9)]; t = np.linspace(0, 2 * np.pi, nu + 1); s = np.sin(ph_)[:, None]; ci = .395; bulge = R * .085 * np.clip(1 - (np.sin(ph_) / .41) ** 2, 0, 1) ** .8
    P = np.stack([s * np.cos(t) * (R + bulge[:, None]), s * np.sin(t) * (R + bulge[:, None]), -np.cos(ph_)[:, None] * (R + bulge[:, None]) * np.ones(nu + 1)], -1); uv = np.stack([.5 + .5 * s * np.cos(t), .5 - .5 * s * np.sin(t)], -1)   # +x right, facing -z
    a_ = np.arange(nv * (nu + 1)).reshape(nv, nu + 1); q = np.stack([a_[:-1, :-1], a_[:-1, 1:], a_[1:, 1:], a_[1:, :-1]], -1).reshape(-1, 4); return P.reshape(-1, 3) + c, q, uv.reshape(-1, 2)
EV, EF, EU, EB, ED = [], [], [], [], []; o = 0; MB = h['m_blink']; MO = h['m_brow']; MM = h['m_mouth_open']
for k, sd in enumerate('LR'):
    P, q, uv = eyeball(h['eye' + sd], h['eyer'][k] * .998); EV.append(P); EF.append(q + o); EU.append(uv); EB += ['eye_' + sd] * len(P); ED.append(np.zeros((len(P), 3, 3))); o += len(P)
# lashes: tapered ribbons sampled on the three scan strips per lid
lf, lu = T['lash']; rng = np.random.default_rng(5); lv = np.array(sorted({i for f_ in lf for i in f_})); luv = {}; 
for f_, u_ in zip(lf, lu):
    for i, j in zip(f_, u_): luv[i] = vt[j]
strips = {}
for i in lv: q = luv[i]; strips.setdefault((i >= 26035, int(round((q[1] - .084) / .1668))), []).append(i)
nh = 0
for (rt, sid), ids_ in strips.items():
    ids_ = np.array(ids_); q = np.array([luv[i] for i in ids_]); us = np.round(q[:, 0], 3); vs = np.round(q[:, 1], 3); uu_ = np.unique(us); vv_ = np.unique(vs)
    if len(uu_) * len(vv_) != len(ids_): 
        o_ = np.lexsort((q[:, 0], q[:, 1])); print('irregular strip', sid, len(ids_), len(uu_), len(vv_)); continue
    G = ids_[np.lexsort((q[:, 0], q[:, 1]))].reshape(len(vv_), len(uu_))
    if len(vv_) > len(uu_): G = G.T
    PG = X[G]; root0 = np.linalg.norm(PG[0] - PG[0].mean(0), axis=1).mean(); cen = h['eyeR' if rt else 'eyeL']; 
    if np.linalg.norm(PG[0] - cen, axis=1).mean() > np.linalg.norm(PG[-1] - cen, axis=1).mean(): G = G[::-1]; PG = PG[::-1]
    upper = PG[-1][:, 1].mean() > PG[0][:, 1].mean() if sid else False; upper = sid >= 3; nn = 24 if upper else 13; ALL = [PG] + [d_[G] for d_ in (MB, MO, MM)]
    for j in range(nn):
        a0 = np.clip((j + rng.uniform(.1, .9)) / nn, .02, .98) * (G.shape[1] - 1); fan = rng.normal(0, .5); le = rng.uniform(.62, 1.0) * (1 if upper else .75); rows = []
        for t_ in (0, .45, 1.):
            z_ = np.clip(a0 + fan * t_, 0, G.shape[1] - 1.001); y_ = t_ * le * (G.shape[0] - 1.001); i0, j0 = int(y_), int(z_); fy, fx = y_ - i0, z_ - j0
            rows.append([g_[i0, j0] * (1 - fy) * (1 - fx) + g_[i0, j0 + 1] * (1 - fy) * fx + g_[i0 + 1, j0] * fy * (1 - fx) + g_[i0 + 1, j0 + 1] * fy * fx for g_ in ALL])
        rows = np.array(rows); wd = np.array([1, 0, 0]) * (.000115 if upper else .00008); vs_ = []; ds_ = []
        for r_, w_ in zip(rows, (1, .75, .0)):
            for sg_ in ((-1, 1) if w_ else (0,)): vs_.append(r_[0] + wd * w_ * sg_); ds_.append(r_[1:4])
        EV.append(np.array(vs_)); EF.append(np.array([[0, 1, 3, 2], [2, 3, 4, 4]]) + o); EU.append(np.full((5, 2), .02)); EB += ['head'] * 5; ED.append(np.array(ds_)); o += 5; nh += 1
print('lash hairs', nh)
# dark mouth backing
mq = np.array([[-.022, .010], [.022, .010], [.022, -.012], [-.022, -.012]]); P = np.stack([mq[:, 0], mouth[1] + mq[:, 1], np.full(4, mouth[2] + .016)], 1); EV.append(P); EF.append(np.array([[0, 1, 2, 3]]) + o); EU.append(np.tile([[.02, .98]], (4, 1))); EB += ['head'] * 4; ED.append(np.zeros((4, 3, 3)))
np.savez(WORK + '/face.npz', V=X + TUCK, F=F, FU=np.stack([FU[..., 0], 1 - FU[..., 1]], -1), N=Nv, blink=MB, brow=MO, mouth_open=MM, EV=np.concatenate(EV), EF=np.concatenate(EF), EU=np.concatenate(EU), EB=EB, ED=np.concatenate(ED), eyeL=h['eyeL'], eyeR=h['eyeR'])
