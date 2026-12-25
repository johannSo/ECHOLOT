"""Soft goods: lofted garment tubes + native cloth relaxation. Output grids -> work/soft_<name>.npz"""
import sys
from common import *
import nat
from skeleton import *

def catmull(ts, pts, t):
    """smooth interpolation (pchip) of rows pts at ts."""
    from scipy.interpolate import PchipInterpolator
    return PchipInterpolator(ts, np.asarray(pts, float), axis=0)(t)

def superell(th, ax, az, e):
    """ring in local (x,z): th=0 at back (+z), going +x; exponent e (2=ellipse, >2 boxier)."""
    c, s = np.cos(th), np.sin(th)
    return ax * np.sign(s) * np.abs(s) ** (2 / e), az * np.sign(c) * np.abs(c) ** (2 / e)

def loft(nu, nv, ctrl, ref=(0, 0, 1.)):
    """ctrl rows: (t, cx,cy,cz, ax, azf(front), azb(back), e). Tangent follows the centreline, first ring axis built from ref."""
    ctrl = np.array(ctrl, float); t = np.linspace(ctrl[0, 0], ctrl[-1, 0], nv); C = catmull(ctrl[:, 0], ctrl[:, 1:], t)
    P = C[:, :3]; T = np.gradient(P, axis=0); T /= np.linalg.norm(T, axis=1, keepdims=True)
    th = np.linspace(0, 2 * np.pi, nu, endpoint=False); G = np.zeros((nv, nu, 3))
    for j in range(nv):
        zax = np.array(ref, float); zax -= T[j] * (zax @ T[j]); zax /= np.linalg.norm(zax); xax = np.cross(zax, T[j])  # right handed: x = z x t(down) ...
        if xax[0] < 0: xax = -xax
        x, z = superell(th, C[j, 3], 1., C[j, 6]); z = np.where(z > 0, z * C[j, 5], z * C[j, 4])
        G[j] = P[j] + x[:, None] * xax + z[:, None] * zax
    return G, P, T

TILT = {'torso': lambda t: .30 * np.clip(1 - t / .22, 0, 1) ** 1.3}
def normals(G, outward_from=None):
    du = np.roll(G, -1, 1) - np.roll(G, 1, 1); dv = np.gradient(G, axis=0); N = np.cross(du, dv); N /= np.linalg.norm(N, axis=2, keepdims=True) + 1e-12
    c = G.mean(1, keepdims=True)
    if ((G - c) * N).sum() < 0: N = -N
    return N

def g1(x, m, s): return np.exp(-.5 * ((x - m) / s) ** 2)
def sst(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)

def upsample(P, B0, B1):
    """transfer displacement P-B0 to finer base B1."""
    nv, nu = B1.shape[:2]; v, u = np.mgrid[0:nv, 0:nu]
    pu = u.ravel() * P.shape[1] / nu; pv = v.ravel() * (P.shape[0] - 1) / (nv - 1)
    return B1 + nat.bilin(P - B0, pu, pv).reshape(nv, nu, 3)

def sim(name, ctrl, nu, nv, slack_v, slack_u=None, pins=None, lo=.006, hi=.022, ref=(0, 0, 1.), shear=None, straight=True,
        seams=(), bands=(), gravity=2e-6, pressure=3e-6, kb=.28, steps=(400, 160, 60), rnd=.004, seed=1, post=None, bend_t=()):
    """slack_v/u(t,th)->multiplier of rest length. pins(t)->0..1 inverse mass. seams: theta list puckered; bands: t list elastic."""
    rng = np.random.default_rng(seed); P = None; lastB = None
    for lv, st in zip((4, 2, 1), steps):
        a, b = nu // lv, nv // lv; B, C, T = loft(a, b, ctrl, ref)
        if name in TILT: B[..., 1] += TILT[name](np.linspace(0, 1, b))[:, None] * B[..., 2]
        N = normals(B)
        th = np.linspace(0, 2 * np.pi, a, endpoint=False)[None].repeat(b, 0); t = np.linspace(0, 1, b)[:, None].repeat(a, 1)
        ru = np.linalg.norm(np.roll(B, -1, 1) - B, axis=2); rv = np.zeros((b, a)); rv[:-1] = np.linalg.norm(B[1:] - B[:-1], axis=2)
        if straight: rv[:-1] = rv[:-1] * .25 + .75 * np.linalg.norm(C[1:] - C[:-1], axis=1)[:, None]
        noise = nat.fbm(np.stack([np.sin(th) * 1.1, np.cos(th) * 1.1, t * 7 + seed * 3], -1).reshape(-1, 3), 1.6, 3, .6, seed).reshape(b, a) - .5
        rv *= 1 + (slack_v(t, th) - 1) * (1 + 1.3 * noise); ru *= (slack_u(t, th) if slack_u else 1.) 
        wn = np.minimum(np.abs(th - 0), 2 * np.pi - th)
        for s, amt in seams:
            dd = np.abs((th - s + np.pi) % (2 * np.pi) - np.pi); rv *= 1 - amt * np.exp(-(dd / .045) ** 2)
        L_ = np.full((b, a), lo); H_ = np.full((b, a), hi)
        for bt, amt in bands:
            k = g1(t, bt, .008); ru *= 1 - amt * k; H_ = H_ * (1 - k) + .001 * k; L_ = L_ * (1 - k) + (lo + amt * .1) * k
        w = np.ones((b, a)); w[0] = w[-1] = 0
        if pins is not None: w = np.minimum(w, pins(t, th))
        if P is None:
            nz = nat.fbm(np.stack([np.sin(th) * 2, np.cos(th) * 2, t * 14 + seed], -1).reshape(-1, 3), 1.3, 3, .6, seed + 7).reshape(b, a) - .5
            P = B + N * (nz * 2 * rnd)[..., None] * (w > 0)[..., None]
        else: P = upsample(P, lastB, B); P[w <= 0] = B[w <= 0]
        P = nat.cloth(P, B, N, ru, rv, w, -L_, H_, st, 6, pressure * lv, gravity * lv, kb=kb, bspan=3 if lv > 1 else 4, shear=shear(t, th) if shear else None)
        lastB = B
    from scipy.ndimage import gaussian_filter
    Ds = P - B; Ds = np.stack([gaussian_filter(Ds[..., c], (1.1, 1.3), mode=('nearest', 'wrap')) for c in range(3)], -1); P = np.where((w > 0)[..., None], B + Ds, P)
    if post: P = post(P, B, N, t, th)
    np.savez(f'{WORK}/soft_{name}.npz', P=P, B=B, C=C); print(name, P.shape, 'disp mm', np.percentile(((P - B) * N).sum(2) * 1000, [1, 50, 99]).round(1)); return P

def rings(rows): return rows

def build(which=None):
    want = lambda n: which is None or n in which
    for s, m in (('L', -1), ('R', 1)):
        f = lambda p, dz=0, dx=0: [p[0] * m + dx * m, p[1], p[2] + dz]; sd = 1 if m < 0 else 11
        # ---- trouser leg: thigh -> over the boot. inner side faces -m*x
        if want('leg_' + s):
            H, K, N_ = HIP, KNEE, ANK; top = H + (H - K) * .10
            L1 = lambda a: H + (K - H) * a; L2 = lambda a: K + (N_ - K) * a
            c = [(0, *f(top), .096, .104, .112, 2.2), (.10, *f(L1(.03)), .102, .110, .117, 2.2), (.22, *f(L1(.25)), .103, .108, .111, 2.2),
                 (.36, *f(L1(.55)), .101, .106, .104, 2.2), (.48, *f(L1(.82)), .096, .102, .096, 2.2), (.56, *f(K, -.004), .092, .102, .088, 2.3),
                 (.66, *f(L2(.22)), .090, .092, .094, 2.2), (.78, *f(L2(.5)), .090, .088, .098, 2.2), (.90, *f(L2(.78)), .086, .088, .091, 2.2),
                 (1.0, *f(L2(.985)), .092, .098, .094, 2.2)]
            fr = lambda th: .5 - .5 * np.cos(th)      # 1 at front, 0 at back
            sv = lambda t, th: 1.024 + .125 * g1(t, .555, .085) * (1.2 - .85 * fr(th)) + .06 * g1(t, .34, .07) + .085 * g1(t, .88, .06)
            su = lambda t, th: 1.015 + .03 * g1(t, .55, .12) + .02 * g1(t, .85, .08)
            sh = lambda t, th: m * (.05 * np.sin(th + 1.0) * g1(t, .3, .15) - .05 * g1(t, .75, .12))
            sim('leg_' + s, c, 288, 432, sv, su, seams=((np.pi / 2, .055), (3 * np.pi / 2, .055)), bands=((.405, .035), (.70, .03)), shear=sh, seed=sd, lo=.010, hi=.020, bend_t=())
        # ---- thigh cuff: outer layer from the hip bearing to mid thigh, hem with elastic
        if want('cuff_' + s):
            H, K = HIP, KNEE; L1 = lambda a: H + (K - H) * a
            c = [(0, *f(L1(-.02)), .112, .122, .132, 2.2), (.3, *f(L1(.10)), .116, .125, .131, 2.2), (.7, *f(L1(.28)), .115, .121, .123, 2.2), (.92, *f(L1(.385)), .1125, .118, .117, 2.2), (1, *f(L1(.425)), .1135, .119, .118, 2.2)]
            sv = lambda t, th: 1.035 + .07 * g1(t, .3, .18) * (.7 + .6 * np.cos(th) ** 2); su = lambda t, th: 1.012 + .02 * sst(.8, 1, t)
            sim('cuff_' + s, c, 288, 176, sv, su, seams=((np.pi / 2, .05), (np.pi * 1.5, .05)), bands=((.90, .04),), seed=sd + 6, lo=.006, hi=.014)
        # ---- arm sleeve: under the shoulder cap -> wrist cuff
        if want('arm_' + s):
            top = SH + ARM_DIR * .035
            c = [(0, *f(top), .082, .084, .084, 2.1), (.18, *f(SH + ARM_DIR * .13), .083, .085, .085, 2.1), (.38, *f(SH + ARM_DIR * .225), .080, .083, .081, 2.1),
                 (.50, *f(EL, .002), .078, .081, .082, 2.15), (.62, *f(EL + FORE_DIR * .065), .077, .079, .080, 2.1), (.80, *f(EL + FORE_DIR * .15), .073, .076, .076, 2.1),
                 (.93, *f(EL + FORE_DIR * .212), .068, .071, .071, 2.1), (1., *f(EL + FORE_DIR * .243), .070, .073, .073, 2.1)]
            fr = lambda th: .5 - .5 * np.cos(th)
            sv = lambda t, th: 1.05 + .19 * g1(t, .49, .12) * (.45 + .7 * fr(th)) + .09 * g1(t, .82, .07) + .06 * g1(t, .2, .08)
            su = lambda t, th: 1.015 + .03 * g1(t, .5, .12)
            sh = lambda t, th: m * (.07 * g1(t, .35, .12) - .06 * g1(t, .72, .1))
            sim('arm_' + s, c, 224, 352, sv, su, seams=((np.pi * .5, .05), (np.pi * 1.5, .05)), bands=((.905, .05),), shear=sh, seed=sd + 2, lo=.009, hi=.016)
        # ---- shoulder cap: over the scye bearing, two layered cuffs
        if want('cap_' + s):
            c = [(0, *f(SH + np.array([-.115, .012, 0])), .080, .092, .090, 2.1), (.22, *f(SH + np.array([-.050, .010, 0])), .104, .113, .111, 2.1), (.38, *f(SH + np.array([-.004, .0, 0])), .111, .116, .114, 2.15), (.55, *f(SH + ARM_DIR * .045), .108, .112, .110, 2.15),
                 (.85, *f(SH + ARM_DIR * .105), .101, .104, .103, 2.1), (1., *f(SH + ARM_DIR * .135), .1015, .1045, .1035, 2.1)]
            sv = lambda t, th: 1.055 + .05 * g1(t, .75, .15); su = lambda t, th: 1.02 + .02 * sst(.6, 1, t)
            sim('cap_' + s, c, 256, 160, sv, su, seams=((np.pi / 2, .05), (np.pi * 1.5, .05)), bands=((.60, .04),), seed=sd + 4, lo=.007, hi=.013, straight=False)
    if want('torso'):
        # vest over the hard upper torso; t=0 neck, t=1 skirt hem
        c = [(0, 0, 1.560, -.006, .150, .150, .150, 2.0), (.07, 0, 1.532, -.004, .172, .166, .160, 2.15), (.18, 0, 1.487, .0, .192, .168, .160, 2.5), (.36, 0, 1.405, .0, .204, .168, .160, 2.7),
             (.55, 0, 1.31, .0, .206, .166, .158, 2.7), (.72, 0, 1.225, .0, .204, .163, .156, 2.6), (.86, 0, 1.155, .0, .208, .166, .160, 2.5), (1, 0, 1.085, .0, .216, .173, .166, 2.4)]
        sv = lambda t, th: 1.018 + .05 * g1(t, .8, .12) + .03 * g1(t, .1, .05); su = lambda t, th: 1.008 + .022 * sst(.7, 1, t)
        sim('torso', c, 512, 320, sv, su, seams=((np.pi / 2, .04), (np.pi * 1.5, .04)), bands=((.795, .03),), seed=21, lo=.005, hi=.012, straight=False)
    if want('brief'):
        # waist + hips: closed at the crotch by legs overlapping; t=0 waist (under vest), t=1 crotch
        c = [(0, 0, 1.150, .0, .176, .142, .140, 2.2), (.2, 0, 1.085, .0, .186, .150, .150, 2.2), (.45, 0, 1.00, .0, .198, .152, .162, 2.3), (.66, 0, .930, .0, .200, .144, .160, 2.3),
             (.84, 0, .872, .002, .160, .115, .132, 2.1), (.95, 0, .838, .003, .09, .070, .085, 2.0), (1, 0, .826, .003, .012, .012, .012, 2.0)]
        sv = lambda t, th: 1.03 + .07 * g1(t, .25, .10) + .02 * g1(t, .6, .1); su = lambda t, th: 1.02 + 0 * t
        sim('brief', c, 384, 288, sv, su, bands=((.10, .02),), pins=lambda t, th: (t < .74) * 1., seed=31, lo=.007, hi=.016, straight=False)

if __name__ == '__main__':
    build(sys.argv[1].split(',') if len(sys.argv) > 1 else None)
