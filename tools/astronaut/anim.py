"""Hand built, physics aware EVA animation. Vertical centre-of-mass motion is integrated from ground reaction force
profiles at the local gravity, feet are IK locked while in contact. -> dict of clips + clips.json metadata"""
import json, numpy as np
from scipy.spatial.transform import Rotation as Ro
from geo import nrm, A
from skeleton import HIP, KNEE, ANK, TOE, SH, EL, WR, ARM_DIR, FORE_DIR
from rig import bones
from common import WORK, OUT
J = bones(); BN = list(J); FPS = 30
PAR = {b: J[b][0] for b in BN}; POS = {b: J[b][1] for b in BN}
E3 = np.eye(3)
def rx(a): return Ro.from_euler('x', a, degrees=True).as_matrix()
def ry(a): return Ro.from_euler('y', a, degrees=True).as_matrix()
def rz(a): return Ro.from_euler('z', a, degrees=True).as_matrix()
def raxis(ax, a): return Ro.from_rotvec(nrm(ax) * np.radians(a)).as_matrix()
def sst(a, b, x): t = np.clip((x - a) / (b - a + 1e-12), 0, 1); return t * t * t * (t * (6 * t - 15) + 10)
def lerp(a, b, t): return a + (b - a) * t
def key(t, ks):
    """smooth keyframes [(t, value)] with eased (monotone cubic) interpolation"""
    from scipy.interpolate import PchipInterpolator
    k = np.array([a for a, _ in ks], float); v = np.array([np.atleast_1d(b) for _, b in ks], float); r = PchipInterpolator(k, v, axis=0)(np.clip(t, k[0], k[-1])); return r if r.size > 1 else float(r[0])
mir = lambda p, m: A(p[0] * m, p[1], p[2])
def fr(d, h): y = nrm(d); x = nrm(h - y * (h @ y)); return np.stack([x, y, np.cross(x, y)], 1)
L1, L2 = np.linalg.norm(KNEE - HIP), np.linalg.norm(ANK - KNEE); U1, U2 = .285, .262
g_ = np.load(WORK + '/glove.npz'); PALM = nrm(g_['axis']); 
# palm normal should point toward the body (starboard hand: -x)
if PALM[0] > 0: PALM = -PALM
PALM = nrm(PALM - FORE_DIR * (PALM @ FORE_DIR))

class Pose:
    """accumulates one frame"""
    def __init__(s):
        s.hips = A(0, 0, 0); s.Rh = E3; s.Rs = E3; s.Rc = E3; s.Rn = E3; s.Rhd = E3; s.foot = {}; s.arm = {}; s.curl = {'L': .32, 'R': .32}; s.point = {'L': 0, 'R': 0}; s.eye = (0., 0.); s.tether = E3; s.knee = {'L': 0., 'R': 0.}
def solve(p):
    R = {b: E3 for b in BN}; G = {}; W = {}; tr = {b: POS[b] - (POS[PAR[b]] if PAR[b] else 0) for b in BN}; tr['hips'] = tr['hips'] + p.hips; R['hips'] = p.Rh; R['spine'] = p.Rs; R['chest'] = p.Rc; R['neck'] = p.Rn; R['head'] = p.Rhd; R['tether_R'] = p.tether
    ex, ey = p.eye; R['eye_L'] = R['eye_R'] = ry(ex) @ rx(ey)
    def fk(b):
        if b in G: return
        q = PAR[b]
        if q is None: G[b] = R[b]; W[b] = tr[b]; return
        fk(q); G[b] = G[q] @ R[b]; W[b] = W[q] + G[q] @ tr[b]
    for b in ('head',): fk(b)
    err = 0
    for s, m in (('L', -1), ('R', 1)):
        # ---- leg
        Rf, an, toe = p.foot[s]            # world foot rotation, ankle position, toe bend deg
        b = 'thigh_' + s; fk('hips'); H = W['hips'] + G['hips'] @ tr[b]; d = an - H; dist = np.linalg.norm(d); mx = (L1 + L2) * .9992; err = max(err, dist - mx); D = min(dist, mx); dn = d / dist
        fwd = Rf @ A(0, 0, -1); fwd = nrm(fwd * A(1, .0, 1) + G['hips'] @ A(0, 0, -1) * .8 + A(m * (.10 + p.knee[s]), 0, 0)); fwd = fwd + A(0, .45, 0) * max(0, -dn[2] * .8)
        pole = nrm(fwd - dn * (fwd @ dn)); hinge = nrm(np.cross(dn, pole))
        ca = np.clip((L1 ** 2 + D ** 2 - L2 ** 2) / (2 * L1 * D), -1, 1); a = np.arccos(ca); kn = dn * np.cos(a) + pole * np.sin(a); K = H + kn * L1; sh = nrm(H + dn * D - K)
        r1, r2 = mir(KNEE - HIP, m), mir(ANK - KNEE, m); h0 = A(1, 0, 0) if hinge[0] > 0 else A(-1, 0, 0); h0 = A(1., 0, 0) * np.sign(np.cross(nrm(r1), A(0, 0, -1))[0])
        T = fr(kn, hinge) @ fr(r1, h0).T; S = fr(sh, hinge) @ fr(r2, h0).T; R[b] = G['hips'].T @ T; G[b] = T; W[b] = H; R['shin_' + s] = T.T @ S; G['shin_' + s] = S; W['shin_' + s] = K; R['foot_' + s] = S.T @ Rf; G['foot_' + s] = Rf; W['foot_' + s] = K + S @ r2; R['toe_' + s] = rx(toe)
        # ---- arm (target in chest space unless world flag)
        a_ = p.arm[s]; fk('clavicle_' + s); cl = a_.get('clav', 0); R['clavicle_' + s] = rz(m * cl); G.pop('clavicle_' + s); W.pop('clavicle_' + s); fk('clavicle_' + s); ua = 'upperarm_' + s; Sp = W['clavicle_' + s] + G['clavicle_' + s] @ tr[ua]
        tgt = a_['t'] if a_.get('world') else W['chest'] + G['chest'] @ (a_['t'] - POS['chest']); po = a_.get('pole', A(m * .55, -1., .55)); po = po if a_.get('world') else G['chest'] @ po
        d = tgt - Sp; dist = np.linalg.norm(d); D = np.clip(dist, .30, (U1 + U2) * .998); dn = d / dist; pole = nrm(po - dn * (po @ dn)); ca = np.clip((U1 ** 2 + D ** 2 - U2 ** 2) / (2 * U1 * D), -1, 1); a = np.arccos(ca); u = dn * np.cos(a) + pole * np.sin(a); El = Sp + u * U1; f = nrm(Sp + dn * D - El); hinge = nrm(np.cross(u, f)) if abs(a) > 1e-3 else nrm(np.cross(pole, dn))
        r1, r2 = mir(ARM_DIR, m), mir(FORE_DIR, m); h0 = nrm(np.cross(r1, r2)); T = fr(u, hinge) @ fr(r1, h0).T; S = fr(f, hinge) @ fr(r2, h0).T; R[ua] = G['clavicle_' + s].T @ T; G[ua] = T; W[ua] = Sp; R['forearm_' + s] = T.T @ S; G['forearm_' + s] = S; W['forearm_' + s] = El
        if 'hand' in a_:                    # (finger dir, palm normal)
            fd, pn = a_['hand']; 
            if not a_.get('world'): fd, pn = G['chest'] @ fd, G['chest'] @ pn
            Hd = fr(fd, pn) @ fr(r2, mir(PALM, m)).T
            # limit wrist deflection to 55 deg from the forearm
            q = Ro.from_matrix(S.T @ Hd).as_rotvec(); R['hand_' + s] = Ro.from_rotvec(q).as_matrix()
        else: R['hand_' + s] = raxis(r2, m * a_.get('twist', 0)) @ raxis(np.cross(r2, mir(PALM, m)), a_.get('flex', 6))
        # ---- fingers: flex about knuckle line toward the palm
        c = p.curl[s]; pt = p.point[s]; i1, p1 = POS['index1_' + s], POS['pinky1_' + s]; ax = nrm(i1 - p1); fdir = nrm(POS['middle2_' + s] - POS['middle1_' + s]); ax = ax if np.cross(ax, fdir) @ mir(PALM, m) > 0 else -ax
        for k, f_ in enumerate(('index', 'middle', 'ring', 'pinky')):
            cc = c * (1 + .05 * k) * ((1 - pt) if f_ == 'index' else 1) + (pt * .62 if f_ != 'index' else 0)
            for q, amt in ((1, 62), (2, 78), (3, 46)): R[f'{f_}{q}_{s}'] = raxis(ax, amt * min(cc, 1.15) - (6 if q == 1 else 0) * (1 - cc))
        td = nrm(POS['thumb3_' + s] - POS['thumb1_' + s]); tx = nrm(np.cross(td, mir(PALM, m) * .6 + nrm(p1 - i1))); tc = a_.get('thumb', c)
        for q, amt in ((1, 20), (2, 30), (3, 34)): R[f'thumb{q}_{s}'] = raxis(tx, amt * tc)
    return R, tr, W, G, err

# ------------------------------------------------------------------ gait machinery
HEEL = A(0, 0, .122); BALL = A(TOE[0] - ANK[0], TOE[1], TOE[2] - ANK[2])          # relative to ankle; heel pivot = back edge of the sole
def foot_flat(m, x, z, yaw=0.): return (ry(-m * 5.7 * 0 + yaw), A(x, ANK[1], z), 0.)
def roll(m, x, zflat, pitch, yaw=0., yb=0.):
    """foot whose ankle would be at (x, zflat) when flat; pitch>0 toe up (heel pivot), <0 heel up (ball pivot, toes stay flat)"""
    Y = ry(yaw); base = A(x, ANK[1] + yb, zflat)
    if pitch >= 0: piv = A(0, -ANK[1], .100); R = Y @ rx(pitch); return R, base + Y @ piv - R @ piv, 0.
    piv = A(m * BALL[0], BALL[1] - ANK[1], BALL[2]); R = Y @ rx(pitch); return R, base + Y @ piv - R @ piv, -pitch * (1. if pitch > -38 else 1.)
def grf_vertical(T, stances, g, n, shape):
    """periodic vertical offset (m) of the centre of mass from summed stance force profiles"""
    N = n * 16; t = np.arange(N) / N * T; F = np.zeros(N)
    for t0, dur, amp in stances: s = ((t - t0) % T) / dur; F += amp * np.where(s < 1, shape(np.clip(s, 0, 1)), 0)
    F *= g / F.mean(); a = F - g; dt = T / N; v = np.cumsum(a) * dt; v -= v.mean(); y = np.cumsum(v) * dt; y -= np.linspace(0, y[-1] + v[-1] * 0, N); y -= y.mean(); return lambda tt: np.interp(tt % T, np.r_[t, T], np.r_[y, y[0]])
Mshape = lambda s: np.sin(np.pi * s) + .30 * np.sin(3 * np.pi * s); Hshape = lambda s: np.sin(np.pi * s) ** .9
def pend(Hist, T, g, n, L=.10):
    """tether pendulum driven by the pelvis acceleration: returns lateral / sagittal angles"""
    N = len(Hist); dt = T / N; ac = (np.roll(Hist, -1, 0) - 2 * Hist + np.roll(Hist, 1, 0)) / dt ** 2; th = np.zeros((N, 2)); a = np.zeros(2); w = np.zeros(2); sub = 12
    for c in range(8):
        for i in range(N):
            for _ in range(sub): f = -(max(g + ac[i, 1], .05) / L) * np.sin(a) - A(ac[i, 2], ac[i, 0]) / L * A(-1, 1) * -1; w += f * dt / sub; w *= np.exp(-2.6 * dt / sub); a = np.clip(a + w * dt / sub, -1.1, 1.1); a = np.where(np.abs(a) >= 1.1, a * .98, a)
            th[i] = a
    return th

def gait(T, v, g, st, step_w, lean, name, shape, toeoff, strike, clear, hipz=0., drop=.018, sway=.03, yaw=6., rollh=2.6, arm=None, bob=None, pitch_osc=0., tyaw=.9, duty_l=None, turn=0., legext=.996, stifz=1.):
    """st = {'L': (t0, dur), 'R': (t0, dur)} in seconds. v: ground speed (+z under the feet). turn: deg/s for turning on the spot"""
    n = int(round(T * FPS)); yv = bob or grf_vertical(T, [(a, d, 1.) for a, d in st.values()], g, n, shape); P = []
    def foot(s, m, t):
        t0, dur = st[s]; u = ((t - t0) % T) / dur; half = v * dur / 2; zc = .0 + hipz
        def stance(u):
            pit = strike * (1 - sst(0, .17, u)) - toeoff * sst(.52, 1.0, u) ** 1.25; pit = pit if u < .5 else -toeoff * sst(.50, 1.0, u) ** 1.35; z = zc - half + v * dur * u; x = m * step_w; yw = m * -3.
            if turn: a = -turn * (u - .5) * dur; q = ry(a) @ A(m * (step_w + .015), 0, .02); x, z = q[0], q[2]; yw += a
            return roll(m, x, z, pit, yw)
        if u <= 1: return stance(u)
        w = (u - 1) * dur / (T - dur); R0, a0, t0_ = stance(1.); R1, a1, t1_ = stance(0.); dt = .012
        # hermite swing with continuous velocities
        e0 = stance(1 - dt / dur)[1]; e1 = stance(dt / dur)[1]; sw = T - dur; v0 = (a0 - e0) / dt * sw; v1 = (e1 - a1) / dt * sw; v0 = v0 * A(1, 1, .55) ; v1 = v1 * A(1, .6, .8)
        h = np.array([2 * w ** 3 - 3 * w ** 2 + 1, w ** 3 - 2 * w ** 2 + w, -2 * w ** 3 + 3 * w ** 2, w ** 3 - w ** 2]); pa = h[0] * a0 + h[1] * v0 + h[2] * a1 + h[3] * v1; pa[1] += clear * np.sin(np.pi * w ** .8) ** 1.6
        q0, q1 = Ro.from_matrix(R0), Ro.from_matrix(R1); k = sst(.0, .92, w); rv = (q0.inv() * q1).as_rotvec(); Rm = (q0 * Ro.from_rotvec(rv * k)).as_matrix(); return Rm, pa, t0_ * (1 - sst(0, .35, w))
    cent = {s: st[s][0] + st[s][1] / 2 for s in 'LR'}; frames = []
    for i in range(n):
        t = i / FPS; ph = 2 * np.pi * t / T; p = Pose(); cR = np.cos(ph - 2 * np.pi * cent['R'] / T); sR = np.sin(ph - 2 * np.pi * cent['R'] / T); sym = 0 if arm == 'lope' else 1
        lat = sway * cR * sym; y = yv(t); p.hips = A(lat, y, 0)
        for s, m in (('L', -1), ('R', 1)): p.foot[s] = foot(s, m, t)
        # pelvis yaw: forward hip on the swinging side
        zd = (p.foot['L'][1][2] - p.foot['R'][1][2]); yw = np.clip(zd / max(v * st['R'][1], .2), -1, 1) * yaw; p.Rh = ry(-yw) @ rx(-lean * .45 + pitch_osc * np.sin(ph - 2 * np.pi * cent['L'] / T) * .4) @ rz(rollh * cR * sym)
        p.Rs = ry(yw * tyaw) @ rx(-lean * .25) @ rz(-rollh * .7 * cR * sym); p.Rc = ry(yw * .75) @ rx(-lean * .30 + pitch_osc * np.sin(ph - 2 * np.pi * cent['L'] / T + .5) * .6) @ rz(-rollh * .55 * cR * sym); p.Rn = rx(lean * .35); p.Rhd = rx(lean * .45) @ ry(-yw * .4)
        frames.append((t, p, zd))
    # lower the pelvis until every planted leg can reach
    lo = -9; 
    need = []
    for t, p, _ in frames:
        c = 9.
        for s, m in (('L', -1), ('R', 1)):
            u = ((t - st[s][0]) % T) / st[s][1]
            H0 = POS['hips'] + p.hips + p.Rh @ (POS['thigh_' + s] - POS['hips']); an = p.foot[s][1]; dh = np.hypot(*(H0 - an)[[0, 2]]); mxy = an[1] + np.sqrt(max(((L1 + L2) * legext) ** 2 - dh ** 2, .01)); c = min(c, mxy - H0[1]) if u <= 1 else c
        need.append(c)
    need = np.array(need); off = min(np.percentile(need, 0), -drop) if bob or shape is Hshape else -drop
    from scipy.ndimage import gaussian_filter1d
    ys = np.array([f[1].hips[1] for f in frames]) + off; lim = np.array([f[1].hips[1] for f in frames]) + need; ys = np.minimum(ys, lim)
    if shape is Mshape: 
        for _ in range(3): ys = np.minimum(gaussian_filter1d(ys, 1.1, mode='wrap'), lim)
    for (t, p, zd), yy in zip(frames, ys): p.hips = A(p.hips[0], yy, p.hips[2]); arm_swing(p, t, T, zd, v, st, arm, yv, frames)
    for t, p, _ in frames:      # swinging feet never overstretch the leg
        for s in 'LR':
            R_, an, to = p.foot[s]; H0 = POS['hips'] + p.hips + p.Rh @ (POS['thigh_' + s] - POS['hips']); dd = an - H0; l = np.linalg.norm(dd); mx = (L1 + L2) * .992
            if l > mx and ((t - st[s][0]) % T) / st[s][1] > 1: p.foot[s] = (R_, H0 + dd * mx / l, to)
    th = pend(np.array([f[1].hips for f in frames]), T, max(g, .3), n)
    for k, (t, p, _) in enumerate(frames): p.tether = rx(np.degrees(th[k, 0]) * .8 + 4) @ rz(np.degrees(th[k, 1]) * .6 + 3) @ np.linalg.inv(np.eye(3)); p.eye = (0, 0)
    return [f[1] for f in frames]
REST_ARM = lambda m: A(m * .355, 1.055, -.135)
def arm_swing(p, t, T, zd, v, st, arm, yv, frames):
    ph = 2 * np.pi * t / T
    for s, m in (('L', -1), ('R', 1)):
        o = REST_ARM(m)
        if arm == 'lope':
            b = np.sin(ph - 2 * np.pi * (st['R'][0] + st['R'][1]) / T); q = m * .35 * np.cos(ph - 1.2); tgt = A(m * (.375 + .020 * b), 1.150 + .055 * b + .010 * q, -.235 - .030 * np.cos(ph) - .035 * q); p.arm[s] = dict(t=tgt, pole=A(m * .95, -.75, .55), clav=3 + 3 * b, flex=8 + 5 * np.cos(ph)); p.curl[s] = .34
        elif arm == 'spring':
            sw = np.clip(zd / .9, -1, 1) * m; b = yv(t - .05) / .05; p.arm[s] = dict(t=o + A(m * .02, .045 + .020 * b + .018 * abs(sw), .02 + .085 * sw), pole=A(m * .8, -.8, .7), clav=2 + 1.5 * b, flex=6 - 4 * sw)
        elif arm == 'turn': p.arm[s] = dict(t=o + A(m * .03, .02, -.02 * np.sin(ph + m)), pole=A(m * .7, -1, .6))
        else: sw = np.clip(zd / .7, -1, 1) * m; p.arm[s] = dict(t=o + A(m * -.004 * sw, .012 * sw ** 2 + .004 * np.sin(2 * ph), .015 + .075 * sw), pole=A(m * .6, -1, .6), flex=7 - 4 * sw, twist=0)

CL = {}; META = {}
def bake(name, poses, loop, note='', **meta):
    n = len(poses); fr_ = poses + ([poses[0]] if loop else []); t = np.arange(len(fr_)) / FPS; Rr = {b: [] for b in BN}; hp = []; e = 0; feet = {'L': [], 'R': []}
    for p in fr_:
        R, tr, W, G, er = solve(p); e = max(e, er); hp.append(tr['hips'])
        for b in BN: Rr[b].append(R[b])
        for s in 'LR': feet[s].append((W['foot_' + s] + G['foot_' + s] @ A(0, -ANK[1], 0), W['toe_' + s] if 'toe_' + s in W else W['foot_' + s] + G['foot_' + s] @ (POS['toe_' + s] - POS['foot_' + s])))
    ch = [('hips', 'translation', np.array(hp))]
    for b in BN:
        q = Ro.from_matrix(np.array(Rr[b])).as_quat()
        for i in range(1, len(q)):
            if q[i] @ q[i - 1] < 0: q[i] = -q[i]
        if b != 'root' and np.abs(q - [0, 0, 0, 1]).max() > 1e-4: ch.append((b, 'rotation', q[:1] if np.ptp(q, 0).max() < 1e-4 else q))
    CL[name] = (t, [(b, p_, v if len(v) == len(t) else np.repeat(v, len(t), 0)) for b, p_, v in ch]); META[name] = dict(duration=round(float(t[-1]), 4), loop=loop, **meta)
    if note: META[name]['note'] = note
    print(f'{name:16s} {t[-1]:.2f}s reach-overshoot {e * 1000:.1f} mm hips y [{min(h[1] for h in hp) - .985:+.3f}, {max(h[1] for h in hp) - .985:+.3f}]'); return feet
def contacts(st, T): return {'left' if s == 'L' else 'right': dict(down=round(st[s][0] % T, 3), up=round((st[s][0] + st[s][1]) % T, 3)) for s in 'LR'}

# ------------------------------------------------------------------ stationary base pose
def stand(t=0., T=6., amp=1., sh=0., wide=.0, drop=-.020):
    """relaxed suited stance: weight on alternating legs, breathing"""
    w = np.sin(2 * np.pi * t / T) * amp; w2 = np.sin(4 * np.pi * t / T + .8) * amp; br = np.sin(2 * np.pi * t / (T / 2) - .6); p = Pose(); p.hips = A(.020 * w + sh, drop - .003 * w * w + .002 * br, .012 + .004 * w2)
    p.Rh = ry(1.6 * w) @ rx(-3.2 + .3 * w2) @ rz(-1.4 * w); p.Rs = rx(-1.6 + .3 * br) @ rz(.9 * w) @ ry(-.8 * w); p.Rc = rx(-.6 + .55 * br) @ rz(.6 * w) @ ry(-.8 * w + .8 * w2); p.Rn = rx(2 - .2 * br); p.Rhd = rx(2.0 - .3 * br) @ ry(4 * np.sin(2 * np.pi * t / T + 1.1) * amp) @ rz(.8 * w2); p.eye = (3 * np.sin(2 * np.pi * t / T + .7) * amp, 0)
    for s, m in (('L', -1), ('R', 1)): p.foot[s] = roll(m, m * (.128 + wide), .022 + (.018 if m > 0 else -.022), 0, m * -7.); o = REST_ARM(m); p.arm[s] = dict(t=o + A(m * .002 * br, .003 * br - .002 * w * m, .004 * w2 * m), clav=.8 * br, flex=6); p.curl[s] = .30 + .02 * w2 * m
    p.tether = rx(3) @ rz(3 + 1.0 * w); return p
def blend(p, q, k):
    """pose blend (targets blended before IK, so feet stay put)"""
    if k <= 0: return p
    if k >= 1: return q
    r = Pose(); r.hips = lerp(p.hips, q.hips, k)
    sl = lambda a, b: (Ro.from_matrix(a) * Ro.from_rotvec((Ro.from_matrix(a).inv() * Ro.from_matrix(b)).as_rotvec() * k)).as_matrix()
    for n in ('Rh', 'Rs', 'Rc', 'Rn', 'Rhd', 'tether'): setattr(r, n, sl(getattr(p, n), getattr(q, n)))
    r.eye = tuple(lerp(np.array(p.eye), np.array(q.eye), k))
    for s in 'LR':
        a, b = p.foot[s], q.foot[s]; r.foot[s] = (sl(a[0], b[0]), lerp(a[1], b[1], k), lerp(a[2], b[2], k)); a, b = p.arm[s], q.arm[s]; m = -1 if s == 'L' else 1
        r.arm[s] = dict(t=lerp(a['t'], b['t'], k), pole=lerp(a.get('pole', A(m * .55, -1., .55)), b.get('pole', A(m * .55, -1., .55)), k), clav=lerp(a.get('clav', 0), b.get('clav', 0), k), flex=lerp(a.get('flex', 6), b.get('flex', 6), k), twist=lerp(a.get('twist', 0), b.get('twist', 0), k), thumb=lerp(a.get('thumb', p.curl[s]), b.get('thumb', q.curl[s]), k))
        if 'hand' in a or 'hand' in b:
            d = (nrm(mir(FORE_DIR * .6 + A(-.3, 0, -.35), m)), nrm(mir(PALM, m))); ha, hb = a.get('hand', d), b.get('hand', d); r.arm[s]['hand'] = (nrm(lerp(ha[0], hb[0], k)), nrm(lerp(ha[1], hb[1], k)))
        r.curl[s] = lerp(p.curl[s], q.curl[s], k); r.point[s] = lerp(p.point[s], q.point[s], k); r.knee[s] = lerp(p.knee[s], q.knee[s], k)
    return r
def cp(p): import copy; return copy.deepcopy(p)
rng = lambda T: [i / FPS for i in range(int(round(T * FPS)))]
rngc = lambda T: [i / FPS for i in range(int(round(T * FPS)) + 1)]
BASE = stand(0, 6, 0)

def all_clips():
    bake('idle', [stand(t, 6.) for t in rng(6)], True, speed=0, stride=0, contacts={})
    # ---- walking, 1 g: heavy, rolling, wide
    T = 40 / FPS; d = T * .645; st = {'L': (0., d), 'R': (T / 2, d)}; v = .8333
    bake('walk_1g', gait(T, v, 9.81, st, .118, 9.5, 'w', Mshape, 40, 13, .050, sway=.034, yaw=7, rollh=2.8, drop=.030), True, speed=round(v, 4), stride=round(v * T, 4), gravity=9.81, contacts=contacts(st, T))
    # ---- Mars: springy walk-run with short flight
    T = 42 / FPS; d = T * .43; st = {'L': (0., d), 'R': (T / 2, d)}; v = 1.30
    bake('walk_mars', gait(T, v, 3.72, st, .112, 12, 'm', Hshape, 46, 12, .075, sway=.024, yaw=8, rollh=2.0, drop=.05, arm='spring', legext=.985), True, speed=v, stride=round(v * T, 4), gravity=3.72, contacts=contacts(st, T))
    # ---- Moon: Apollo skipping lope, starboard foot leading
    T = 44 / FPS; st = {'L': (0., .36), 'R': (.20, .42)}; v = 1.55; tf = T - .62
    bake('lope_moon', gait(T, v, 1.62, st, .115, 15, 'l', Hshape, 44, 9, .035, sway=.0, yaw=9, rollh=0, drop=.05, arm='lope', pitch_osc=6, legext=.975), True, speed=v, stride=round(v * T, 4), gravity=1.62, contacts=contacts(st, T), flight_time=round(tf, 3), flight_apex=round(1.62 * tf ** 2 / 8, 3))
    # ---- 0.01 g: tiptoe push, long float
    T = 3.2; tp, tl = .55, .60; tf = T - tp - tl; g = .0981; v0 = g * tf / 2; P = []
    for t in rng(T):
        p = cp(stand(0, 6, 0)); a = sst(0, tp, t); ta = np.clip((t - tp) / tf, 0, 1); fl = sst(tp, tp + .7, t) * (1 - sst(T - tl - .75, T - tl, t)); la = sst(T - tl, T - .28, t); up = .030 * a * (1 - la); y = v0 * (ta * tf) - g * (ta * tf) ** 2 / 2; 
        crouch = -.030 * np.sin(np.pi * np.clip(t / tp, 0, 1)) ** 2 - .022 * np.sin(np.pi * np.clip((t - (T - tl)) / tl, 0, 1)); hip = A(0, .000 + crouch + up + y, .0); p.hips = p.hips + hip; tip = a * (1 - sst(T - tl, T - .1, t))
        for s, m in (('L', -1), ('R', 1)): lag = .06 * m; pit = -30 * sst(.12, tp, t) * (1 - sst(T - tl - .1, T - .15, t)) - 9 * fl; R, an, to = roll(m, m * .122, .022 + m * .02, pit, m * -6.); an = an + A(0, y * 1. - .0 + .022 * fl * (1 + .5 * m * np.sin(ta * 3)), (.045 + .03 * m) * fl); p.foot[s] = (R, an, to * (1 - fl * .7)); p.arm[s] = dict(t=REST_ARM(m) + A(m * .055 * fl, .075 * fl + .012 * fl * np.sin(ta * 5 + m), -.055 * fl), pole=A(m * .8, -.8, .6), clav=5 * fl); p.curl[s] = .32 - .08 * fl
        p.Rh = p.Rh @ rx(-3 * tip - 3 * fl) @ rz(1.2 * fl * np.sin(ta * 2 * np.pi)); p.Rhd = p.Rhd @ rx(3 * fl); p.tether = rx(5 + 14 * fl) @ rz(4 + 10 * fl); P.append(p)
    bake('hop_micro', P, True, speed=.22, stride=round(.22 * T, 3), gravity=g, contacts=dict(both=dict(down=round(T - tl, 3), up=round(tp, 3))), flight_time=round(tf, 3))
    # ---- jump: crouch + extension, leaves the ground on the last frame
    def crouched(d, lean=0, armb=0.):
        p = cp(BASE); p.hips = p.hips + A(0, -d, .055 * d / .2); p.Rh = p.Rh @ rx(-lean * .55); p.Rs = p.Rs @ rx(-lean * .25); p.Rc = p.Rc @ rx(-lean * .2); p.Rhd = p.Rhd @ rx(lean * .5)
        for s, m in (('L', -1), ('R', 1)): p.arm[s] = dict(t=REST_ARM(m) + A(m * .03, .02, armb), pole=A(m * .7, -1, .6)); p.curl[s] = .38
        return p
    def tiptoe(h, armup):
        p = cp(BASE); p.hips = p.hips + A(0, .020 + h, -.01); p.Rh = p.Rh @ rx(2)
        for s, m in (('L', -1), ('R', 1)): p.foot[s] = roll(m, m * .128, .022 + m * .02, -42, m * -7); p.arm[s] = dict(t=REST_ARM(m) + A(m * .05, .10 * armup, -.09 * armup), pole=A(m * .85, -.8, .5), clav=6)
        return p
    P = []; C1, C2, C3 = BASE, crouched(.135, 24, .09), tiptoe(.055, 1.)
    for t in rngc(.70): P.append(blend(blend(C1, C2, sst(0, .40, t)), C3, sst(.40, .70, t) ** 1.15))
    bake('jump_start', P, False, 'Impuls anlegen bei launch_time; danach air', launch_time=.67, speed=0, contacts=dict(both=dict(up=.67)))
    def air(t, T=4.):
        a = 2 * np.pi * t / T; p = cp(tiptoe(.03, 1.)); p.hips = A(0, .0, 0); p.Rh = rx(-7 + 1.5 * np.sin(a)) @ rz(1.6 * np.sin(a + 1)); p.Rs = rx(-3); p.Rc = rx(-2 + 1.2 * np.sin(a - .7)) @ rz(-1.2 * np.sin(a + 1)); p.Rn = rx(4); p.Rhd = rx(5) @ ry(4 * np.sin(a)); p.eye = (0, -4)
        for s, m in (('L', -1), ('R', 1)): q = a + (0 if m > 0 else np.pi * .8); p.foot[s] = (ry(-m * 6.) @ rx(-16 - 5 * np.sin(q)), A(m * (.135 + .01 * np.sin(q)), ANK[1] + .075 + .018 * np.sin(q) + (.03 if m > 0 else 0), .022 + (-.06 if m > 0 else .105) + .030 * np.cos(q)), 4.); p.arm[s] = dict(t=REST_ARM(m) + A(m * (.085 + .02 * np.sin(a * 1 + m)), .125 + .028 * np.sin(a + 1.3 * m), -.085 + .02 * np.cos(a + m)), pole=A(m * .95, -.7, .5), clav=8 + 2 * np.sin(a + m), flex=2 + 5 * np.sin(a + m)); p.curl[s] = .24 + .05 * np.sin(a + m)
        p.tether = rx(10 + 8 * np.sin(a)) @ rz(10 + 5 * np.cos(a)); return p
    bake('air', [air(t) for t in rng(4)], True, speed=0, stride=0, contacts={})
    def touch():
        p = cp(BASE); p.hips = p.hips + A(0, -.012, 0); p.Rh = p.Rh @ rx(-4)
        for s, m in (('L', -1), ('R', 1)): p.foot[s] = roll(m, m * .132, .022 + (.03 if m > 0 else -.04), -10, m * -7); p.arm[s] = dict(t=REST_ARM(m) + A(m * .07, .11, -.07), pole=A(m * .95, -.7, .5), clav=8); p.curl[s] = .25
        return p
    P = []; a_, b_ = touch(), crouched(.165, 30, -.02)
    for s, m in (('L', -1), ('R', 1)): b_.foot[s] = roll(m, m * .132, .022 + (.03 if m > 0 else -.04), 0, m * -7); b_.arm[s] = dict(t=REST_ARM(m) + A(m * .055, .015, -.09), pole=A(m * .8, -.9, .5))
    c_ = cp(BASE); 
    for s in 'LR': c_.foot[s] = b_.foot[s]
    for t in rngc(1.10):
        q = blend(a_, b_, 1 - (1 - np.clip(t / .30, 0, 1)) ** 2.6); q = blend(q, c_, sst(.30, 1.05, t)); q = cp(q); 
        for s, m in (('L', -1), ('R', 1)): q.foot[s] = roll(m, m * .132, .022 + (.03 if m > 0 else -.04), -10 * (1 - sst(0, .08, t)), m * -7)
        P.append(q)
    bake('land', P, False, 'Frame 0 = Bodenkontakt; Fussstellung weicht 2 cm von idle ab, 0.15 s ueberblenden', speed=0, contacts=dict(both=dict(down=0)))
    # ---- turning on the spot (code rotates the root with turn_rate)
    T = 1.2; d = T * .62; st = {'L': (0., d), 'R': (T / 2, d)}
    for nme, w in (('turn_left', 60.), ('turn_right', -60.)): bake(nme, gait(T, 0., 9.81, st, .120, 6, 't', Mshape, 14, 0, .045, sway=.028, yaw=0, rollh=2.2, drop=.026, arm='turn', turn=w), True, 'Wurzel mit turn_rate_deg um +Y drehen', speed=0, stride=0, turn_rate_deg=w, contacts=contacts(st, T))
    # ---- interact: reach to a panel 1.22 m high, 0.56 m ahead
    def reach(press=0., tw=0.):
        p = cp(BASE); p.hips = p.hips + A(-.01, -.012, -.035); p.Rh = p.Rh @ rx(-5) @ ry(6); p.Rs = p.Rs @ rx(-3) @ ry(4); p.Rc = p.Rc @ rx(-3) @ ry(4); p.Rhd = rx(-9) @ ry(-8); p.eye = (-4, -12); p.arm['R'] = dict(t=A(.115 + .012 * tw, 1.235 + .008 * tw, -.455 - .035 * press), pole=A(.75, -1., .25), clav=5, hand=(nrm(A(-.10 + .1 * tw, .05, -1)), nrm(A(-.35 - .4 * tw, -.95, 0)))); p.curl['R'] = .34; p.point['R'] = 1.
        p.arm['L'] = dict(t=REST_ARM(-1) + A(-.02, .06, -.05), pole=A(-.6, -1, .6)); return p
    P = []
    for t in rngc(3.2):
        pr = np.exp(-((t - 1.02) / .10) ** 2) + np.exp(-((t - 1.42) / .10) ** 2) + .8 * sst(1.7, 1.85, t) * (1 - sst(2.25, 2.4, t)); tw = sst(1.85, 2.2, t) * (1 - sst(2.35, 2.7, t)); P.append(blend(stand(t, 6.4, .5), reach(pr, tw), sst(0, .85, t) * (1 - sst(2.35, 3.2, t))))
    bake('interact', P, False, 'Panel ca. 1.23 m hoch, 0.60 m vor der Wurzel', press_times=[1.02, 1.42, 1.85], speed=0, reach=[.115, 1.235, -.63])
    # ---- kneel + scanner
    def kneel(t=0., T=4.):
        a = 2 * np.pi * t / T; br = np.sin(2 * a); p = Pose(); p.hips = A(.012, -.405 + .003 * br, .075); p.Rh = ry(-6) @ rx(-7 + .3 * br); p.Rs = rx(-6); p.Rc = rx(-5 + .5 * br) @ ry(3 + 3 * np.sin(a)); p.Rn = rx(-3); p.Rhd = rx(-9) @ ry(3 * np.sin(a)); p.eye = (3 * np.sin(a), -12)
        p.foot['L'] = roll(-1, -.150, -.265, 0, 4.); R = rx(-62); p.foot['R'] = (R, A(.135, .215, .470), 52.); p.knee['L'] = .15
        sw = np.sin(a); p.arm['R'] = dict(t=A(.150 + .050 * sw, 1.140 + .006 * br, -.400), pole=A(.8, -1, .3), clav=3, hand=(nrm(A(-.12 + .12 * sw, .10, -1)), nrm(A(-1, -.10, .10)))); p.curl['R'] = .74; p.arm['L'] = dict(t=A(-.085 + .045 * sw, 1.105 + .006 * br, -.400), pole=A(-.8, -1, .3), hand=(nrm(A(.55, .15, -.80)), nrm(A(.80, .30, .45)))); p.curl['L'] = .50; p.tether = rx(-4) @ rz(4); return p
    K0 = kneel(0); step = lambda k: None
    def down(t, D):
        k = t / D; q = blend(BASE, K0, sst(.12, .92, k)); q = cp(q); kh = sst(.0, .55, k)
        w = sst(.0, .42, k); R, an, to = roll(-1, lerp(-.128, -.150, w), lerp(0., -.265, w), 0, lerp(7., 4., w)); an = an + A(0, .055 * np.sin(np.pi * w), 0); q.foot['L'] = (R @ rx(6 * np.sin(np.pi * w)), an, 0.)
        w = sst(.30, .92, k); b0 = BASE.foot['R'][1]; pit = -62 * w; R = ry(-7 * (1 - w)) @ rx(pit); ball0 = A(.124 + .010, .040, -.078); z = lerp(ball0[2], K0.foot['R'][1][2] + (rx(-62) @ A(0, BALL[1], BALL[2]))[2], sst(.42, .9, k)); ball = A(lerp(ball0[0], .139, w), .040 + .0 + (K0.foot['R'][1] + rx(-62) @ A(0, BALL[1] - ANK[1], BALL[2]) - A(0, .040, 0))[1] * w + .02 * np.sin(np.pi * sst(.42, .9, k)), z); an = ball - R @ A(BALL[0], BALL[1] - ANK[1], BALL[2]); q.foot['R'] = (R, lerp(b0, an, sst(.22, .36, k)), 52 * w); return q
    P = [down(t, 1.7) for t in rngc(1.7)]; P[-1] = K0; bake('kneel_scan_in', P, False, 'danach kneel_scan (Loop), Ende mit kneel_scan_out', speed=0)
    bake('kneel_scan', [kneel(t) for t in rng(4)], True, 'Scanner an tool_R haengen', speed=0)
    bake('kneel_scan_out', [down(1.7 - t * 1.7 / 1.6, 1.7) for t in rngc(1.6)], False, speed=0)
    # ---- looks
    def lookd():
        p = cp(BASE); p.hips = p.hips + A(0, -.022, .035); p.Rh = p.Rh @ rx(-10); p.Rs = rx(-9); p.Rc = rx(-7) @ ry(3); p.Rn = rx(-6); p.Rhd = rx(-17); p.eye = (0, -14); 
        for s, m in (('L', -1), ('R', 1)): p.arm[s] = dict(t=REST_ARM(m) + A(m * .03, .055, -.02), pole=A(m * .7, -1, .7), clav=2)
        return p
    def looku():
        p = cp(BASE); p.hips = p.hips + A(0, -.010, -.030); p.Rh = p.Rh @ rx(7); p.Rs = rx(5); p.Rc = rx(5.5) @ ry(-4); p.Rn = rx(9); p.Rhd = rx(19) @ ry(-5); p.eye = (-3, 12)
        for s, m in (('L', -1), ('R', 1)): p.arm[s] = dict(t=REST_ARM(m) + A(m * .045, .020, .03), pole=A(m * .7, -1, .7), clav=-1); p.curl[s] = .22
        return p
    def hold(tgt, T, a, b):
        P = []
        for t in rngc(T): k = sst(0, a, t) * (1 - sst(T - b, T, t)); q = blend(stand(t, T, .6), tgt, k); br = np.sin(2 * np.pi * t / 3.) * .6 * k; q.Rc = q.Rc @ rx(br); q.Rhd = q.Rhd @ ry(5 * np.sin(2 * np.pi * (t - a) / (T - a)) * k); P.append(q)
        return P
    bake('look_down', hold(lookd(), 4., .9, .9), False, 'in hold-Fenster anhaltbar', hold=[.9, 3.1], speed=0); bake('look_up', hold(looku(), 6., 1.5, 1.3), False, 'Staunen; in hold-Fenster anhaltbar', hold=[1.5, 4.7], speed=0)
    # ---- ladder: rungs 0.30 m, plane 0.42 m ahead, each limb climbs one rung per cycle (careful suited climbing)
    T = 1.4; rise = .30; P = []; vy = rise / T
    def limb(t, t0, sw):  # returns height offset 0..: moving down with the body, swing up during sw seconds
        u = ((t - t0) % T); hold_ = T - sw
        if u < hold_: return rise / 2 - vy * u - vy * sw / 2 * 0, 0.
        w = (u - hold_) / sw; y0 = rise / 2 - vy * hold_; return lerp(y0, rise / 2, sst(0, 1, w)), np.sin(np.pi * w)
    for t in rng(T):
        a = 2 * np.pi * t / T; p = Pose(); p.hips = A(.022 * np.sin(a), -.045 + .010 * np.cos(2 * a), -.03); p.Rh = rx(-4) @ rz(2.5 * np.sin(a)) @ ry(3 * np.sin(a)); p.Rs = rx(-2) @ rz(-1.5 * np.sin(a)); p.Rc = rx(-1) @ ry(-3 * np.sin(a)) @ rz(-1.0 * np.sin(a)); p.Rn = rx(4); p.Rhd = rx(9) @ ry(6 * np.sin(a)); p.eye = (0, 8)
        for s, m, f0, h0 in (('L', -1, 0., T / 2 + .08), ('R', 1, T / 2, .08)):
            y, l = limb(t, f0, .50); p.foot[s] = (rx(4 + 10 * l) @ ry(-m * 4), A(m * .105, .045 + ANK[1] + y + .03 * l, -.235 + .115 * l), 0.); y, l = limb(t, h0, .46); p.arm[s] = dict(t=A(m * .190, 1.455 + y - .02, -.415 + .085 * l), world=True, pole=A(m * 1., -.9, .35), clav=6 + 20 * max(y, 0), hand=(nrm(A(-m * .05, .55 + .3 * l, -.9)), nrm(A(0, -.85, -.5)))); p.curl[s] = 1.0 - .62 * l
        P.append(p)
    bake('climb_ladder', P, True, 'Sprossenabstand 0.30 m, Leiterebene 0.42 m vor der Wurzel; Wurzel mit climb_speed heben, timeScale bis 2 sieht gut aus', climb_speed=vy, rise_per_cycle=rise, rung_spacing=.30, ladder_distance=.42, speed=0)
    # ---- seated (seat pan 0.46 m)
    P = []
    for t in rng(6.):
        a = 2 * np.pi * t / 6; br = np.sin(2 * a); p = Pose(); p.hips = A(0, -.415 + .001 * br, .10); p.Rh = rx(6); p.Rs = rx(-3 + .2 * br); p.Rc = rx(-3 + .5 * br) @ ry(1.2 * np.sin(a)); p.Rn = rx(-1); p.Rhd = rx(-1 - .3 * br) @ ry(6 * np.sin(a + .5)); p.eye = (4 * np.sin(a + .2), -3)
        for s, m in (('L', -1), ('R', 1)): p.foot[s] = roll(m, m * .150, -.335, 0, m * -6.); p.arm[s] = dict(t=A(m * .225, 1.045 + .003 * br, -.330), pole=A(m * .9, -.8, .5), hand=(nrm(A(-m * .15, -.18, -1)), nrm(A(-m * .15, -1, .15)))); p.curl[s] = .36 + .03 * np.sin(a + m); p.knee[s] = .1
        p.tether = rx(-6) @ rz(2); P.append(p)
    bake('sit', P, True, 'Sitzflaeche 0.46 m, Fuesse 0.34 m vor der Wurzel', speed=0, seat_height=.46)
    return CL, META
if __name__ == '__main__':
    import pickle; c = all_clips(); pickle.dump(c, open(WORK + '/clips.pkl', 'wb')); json.dump(dict(fps=FPS, facing='-Z', units='m', clips=c[1]), open(OUT + '/clips.json', 'w'), indent=1, ensure_ascii=False)
