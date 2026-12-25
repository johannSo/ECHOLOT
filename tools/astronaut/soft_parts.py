"""Turns simulated cloth grids + glove + cap into Patch objects, adds conformal pockets, tags, bands. Skin weights live here too."""
from geo import *
from common import WORK
from skeleton import *
import nat
from scipy.ndimage import gaussian_filter1d
def sst(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)

# ---------------- skin weights: f(P, t) -> {bone: w} ----------------
def W_leg(s):
    def f(P, t):
        k = sst(.56 - .10, .56 + .10, t); h = 1 - sst(0, .16, t); return {'hips': .35 * h, 'thigh_' + s: (1 - k) - .35 * h, 'shin_' + s: k}
    return f
def W_cuff(s): return lambda P, t: (lambda h: {'hips': h, 'thigh_' + s: 1 - h})(.55 * (1 - sst(0, .5, t)))
def W_arm(s): return lambda P, t: (lambda k: {'upperarm_' + s: 1 - k, 'forearm_' + s: k})(sst(.50 - .13, .50 + .13, t))
def W_cap(s): return lambda P, t: (lambda a: {'chest': (1 - a) * .7, 'clavicle_' + s: (1 - a) * .3, 'upperarm_' + s: a})(sst(.10, .78, t))
def W_torso(P, t): h = .30 * sst(.80, 1., t); return {'chest': 1 - h, 'spine': h}
def W_brief(P, t):
    a = sst(1.03, 1.13, P[:, 1]); o = {'spine': a * .8, 'hips': 1 - a * .8}
    for s, m in (('L', -1), ('R', 1)):
        g = .30 * sst(.03, .15, m * P[:, 0]) * (1 - sst(.90, .99, P[:, 1])); o['thigh_' + s] = g; o['hips'] = o['hips'] - g
    return o
def W_boot(s):
    def f(P, t):
        z = P[:, 2]; k = 1 - sst(-.150, -.085, z); a = sst(.135, .20, P[:, 1]); return {'toe_' + s: k * (1 - a), 'foot_' + s: (1 - k) * (1 - a), 'shin_' + s: a * 1.}
    return f
WF = {}
for s in 'LR': WF.update({'leg_' + s: W_leg(s), 'cuff_' + s: W_cuff(s), 'arm_' + s: W_arm(s), 'cap_' + s: W_cap(s), 'boot_' + s: W_boot(s)})
WF.update(torso=W_torso, brief=W_brief, collar=lambda P, t: (lambda a: {'neck': a, 'chest': 1 - a})(sst(1.54, 1.60, P[:, 1])))
def W_band(s, m): return lambda P, t: (lambda g: {'hips': 1 - g, 'thigh_' + s: g})(.35 * sst(-.02, .10, m * P[:, 0] - .09))
WF.update(band_L=W_band('L', -1), band_R=W_band('R', 1))

# ---------------- quilted pads pushed out of the simulated grids ----------------
def pad_shape(name, t, th):
    """returns (mask 0..1, phase coordinate across tucks). th 0=back"""
    if name.startswith('leg'):
        c = np.abs(th - np.pi) / 1.02; y = (t - .565) / .105; m = np.maximum(c ** 3 * 1.0, np.abs(y)); n = 6
    elif name.startswith('arm'):
        c0 = 5.6 if name.endswith('R') else 2 * np.pi - 5.6; d = np.abs((th - c0 + np.pi) % (2 * np.pi) - np.pi) / .95; y = (t - .50) / .15; m = np.maximum(d ** 3, np.abs(y)); n = 5
    else: return None
    return m, y * n / 2
def load(name):
    G = np.load(f'{WORK}/soft_{name}.npz')['P']; nv, nu = G.shape[:2]
    t = np.linspace(0, 1, nv)[:, None].repeat(nu, 1); th = (np.arange(nu) / nu * 2 * np.pi)[None].repeat(nv, 0)
    ps = pad_shape(name, t, th)
    if ps:
        N = grid_n(G); m, ph = ps; k = 1 - sst(.93, 1.0, m); tuck = np.abs(np.sin(ph * np.pi)) ** .55
        S = smooth(G, 7, 7); G = G * (1 - .72 * k[..., None]) + S * .72 * k[..., None]; G = G + N * (k * (.0035 + .0045 * tuck))[..., None]
    r = {'arm': (32, .74), 'cap': (14, .90), 'cuff': (13, .90), 'torso': (24, .94)}.get(name.split('_')[0])
    if r:                                          # hem return: the last mesh row folds inward so the sleeve never shows an open edge
        n = int(round(nv / r[0])); c = G[-n].mean(0); k = np.clip((np.arange(n) / (n - 1)), 0, 1)[:, None, None]; ring = G[-n:].copy(); base = G[-n:].mean(1, keepdims=True); G[-n:] = base + (ring - base) * (1 - (1 - r[1]) * k); G[-n:] -= (base - base[:1]) * k * .6
    return G
def grid_n(G):
    du = np.roll(G, -1, 1) - np.roll(G, 1, 1); dv = np.gradient(G, axis=0); N = nrm(np.cross(du, dv))
    if (N * (G - G.mean(1, keepdims=True))).sum() < 0: N = -N
    return N
def smooth(G, sv, su):
    S = gaussian_filter1d(gaussian_filter1d(G, sv, axis=0, mode='nearest'), su, axis=1, mode='wrap'); return S
HI = {}
def hi(name):
    if name not in HI: HI[name] = load(name)
    return HI[name]

def low(name, nv, nu, blur=1.0, **k):
    G = hi(name); NV, NU = G.shape[:2]; S = smooth(G, blur * NV / nv * .30, blur * NU / nu * .30); S[0] = G[0]; S[-1] = G[-1]
    J, I = np.meshgrid(np.linspace(0, NV - 1, nv + 1), np.linspace(0, NU, nu + 1), indexing='ij'); P = nat.bilin(S, I.ravel(), J.ravel()).reshape(nv + 1, nu + 1, 3)
    c = P.mean(1, keepdims=True); fl = (np.cross(np.gradient(P, axis=1), np.gradient(P, axis=0)) * (P - c)).sum() < 0
    return Patch(P, name.split('_')[0], 'fabric', group='soft', hi=np.concatenate([G, G[:, :1]], 1), flip=fl, name=name, weights=name, **k)

def conform(name, th1, th0, t0, t1, h, nv, nu, part, paint, bulge=0., rnd=.006, sm=6, taper=0., lift=.0, **k):
    """rectangular cloth patch hugging garment <name>, raised by h (m). th decreasing/increasing decides reading direction"""
    G = smooth(hi(name), sm, sm); N = smooth(grid_n(G), sm, sm); NV, NU = G.shape[:2]
    a = np.linspace(0, 1, nv + 1); b = np.linspace(0, 1, nu + 1); 
    A_ = np.r_[0, a, 1]; B_ = np.r_[0, b, 1]; V, U = np.meshgrid(A_, B_, indexing='ij'); edge = np.zeros_like(U); edge[0] = edge[-1] = 1; edge[:, 0] = edge[:, -1] = 1
    Uu = .5 + (U - .5) * (1 - taper * V); pu = (th0 + (th1 - th0) * Uu) / (2 * np.pi) * NU; pv = (t0 + (t1 - t0) * V) * (NV - 1)
    P = nat.bilin(G, pu.ravel(), pv.ravel()).reshape(U.shape + (3,)); n = nrm(nat.bilin(N, pu.ravel(), pv.ravel())).reshape(P.shape)
    H = np.where(edge > 0, -.004, h + bulge * np.sin(np.pi * U) * np.sin(np.pi * np.clip(V, .0, 1)) + lift)
    P = P + n * H[..., None]
    # pull inner border ring inwards for a rounded hem
    c = P.mean((0, 1)); fl = (np.cross(np.gradient(P, axis=1), np.gradient(P, axis=0)) * n).sum() < 0
    par = name
    return Patch(P, part, paint, group=k.pop('group', 'soft'), flip=fl, weights=('conf', par, th0, th1, t0, t1), **k)

class MeshPart:
    def __init__(s, V, F, UV, part, paint, group, W, dens=1., **data):
        s.V, s.F, s.part, s.paint, s.group, s.W, s.dens, s.data = V, F, part, paint, group, W, dens, data
        s.uv0 = UV.reshape(-1, 2).min(0); s.wh = tuple(np.ptp(UV.reshape(-1, 2), 0)); s.UV = (UV - s.uv0) / np.array(s.wh); s.hi = None; s.bone = None; s.weights = None; s.keep = False

def all_soft():
    M = Model()
    for s, m in (('L', -1), ('R', 1)):
        f = lambda p: A(p[0] * m, p[1], p[2])
        M.add(low('leg_' + s, 40, 30, lod=(3, 2)), low('cuff_' + s, 13, 30, lod=(2, 2)), low('arm_' + s, 32, 24, lod=(3, 2)), low('cap_' + s, 14, 28, lod=(2, 2)))
        # hip bearing band: tilted ring hugging brief / cuff union
        from scipy.spatial import cKDTree
        cl = np.concatenate([hi('cuff_' + s).reshape(-1, 3), hi('brief').reshape(-1, 3)]); H = f(HIP) + A(m * .004, -.012, 0)
        ax = nrm(A(m * .56, -.83, .0)); F = frame(ax, (0, 0, 1)); th = np.linspace(0, 2 * np.pi, 37); rows = []
        rel = cl - H
        for w_ in (-.0135, -.0125, .0125, .0135):
            hgt = rel @ ax; sel = np.abs(hgt - w_) < .007; q = rel[sel]; a = np.arctan2(q @ F[0], q @ F[2]); r = np.hypot(q @ F[0], q @ F[2]); R = np.zeros(37)
            ok = r < .19; a, r = a[ok], r[ok]
            for i, t in enumerate(th):
                d = np.abs((a - t + np.pi) % (2 * np.pi) - np.pi) < .10; R[i] = np.percentile(r[d], 97) if d.any() else .125
            R[:-1] = gaussian_filter1d(R[:-1], 1.2, mode='wrap'); R[-1] = R[0]; rows.append(H + ax * w_ + (R + (.0045 if abs(w_) < .013 else -.004))[:, None] * (np.cos(th)[:, None] * F[2] + np.sin(th)[:, None] * F[0]))
        rows = np.array(rows); fl = (np.cross(np.gradient(rows, axis=1), np.gradient(rows, axis=0)) * (rows - rows.mean((0, 1)))).sum() < 0
        M.add(Patch(rows, 'hipband', 'fabric_g', group='soft', flip=fl, weights='band_' + s, stitched=True, lod=(1, 2)))
        # glove + gauntlet
        g = np.load(WORK + '/glove.npz'); V = g['V'].copy(); Fq = g['F']; UV = g['FU'].copy(); B = [str(b) for b in g['bones']]; W = g['w'].copy(); W[:, 1] += W[:, 0]; W[:, 0] = 0; W /= W.sum(1, keepdims=True)
        W = {('hand_' if b == 'hand' else b + '_') + s: W[:, i] for i, b in enumerate(B) if i}; sd = g['side']
        if m < 0: V = V * A(-1, 1, 1); Fq = Fq[:, ::-1]; UV = UV[:, ::-1]
        for k in (False, True): M.p.append(MeshPart(V, Fq[sd == k], UV[sd == k], 'glove', 'glove', 'soft', W, dens=1.5, palm=not k, side=s, joints=dict(zip([str(x) for x in g['jn']], g['jp'] * A(m, 1, 1)))))
        w, D = f(WR), nrm(f(FORE_DIR)); F = frame(D, (0, 0, 1)); th = np.linspace(0, 2 * np.pi, 27); rows = []
        for h_, rx, rz in ((-.030, .0475, .0475), (-.012, .0485, .0485), (.006, .0465, .0480), (.022, .0425, .0480), (.036, .0390, .0490), (.0375, .0350, .046)):   # local z (F[2]) ~ thumb axis
            rows.append(w + D * h_ + np.cos(th)[:, None] * F[2] * rz + np.sin(th)[:, None] * F[0] * rx)
        P = np.array(rows); fl = (np.cross(np.gradient(P, axis=1), np.gradient(P, axis=0)) * (P - P.mean(1, keepdims=True))).sum() < 0
        M.add(Patch(P, 'gauntlet', 'glove_cuff', group='soft', flip=fl, bone='hand_' + s, dens=1.4))
    M.add(low('torso', 24, 48, lod=(2, 2)), low('brief', 18, 40, lod=(2, 2)))
    pi = np.pi
    # -- conformal add-ons. torso theta: 0 back, pi/2 = +x (starboard), pi = front, 3pi/2 port
    M.add(conform('torso', 3.375, 2.905, .212, .269, .0068, 3, 10, 'nametag', 'nametag', sm=14, dens=2.2, group='hard'))
    M.add(conform('torso', 2.72, 2.42, .185, .265, .0045, 2, 5, 'crewtag', 'crewtag', sm=9, dens=2.0, group='hard'))
    M.add(conform('cap_L', 3 * pi / 2 + .48, 3 * pi / 2 - .30, .42, .80, .0052, 5, 6, 'patch_mission', 'patch_mission', dens=2.0, group='hard'))
    M.add(conform('cap_R', pi / 2 + .32, pi / 2 - .40, .44, .74, .0052, 4, 6, 'patch_lab', 'patch_lab', dens=2.0, group='hard'))
    M.add(conform('cuff_R', pi / 2 + .72, pi / 2 - .52, .36, .98, .016, 5, 7, 'pocket', 'pocket', bulge=.010, lift=.0))
    M.add(conform('cuff_R', pi / 2 + .76, pi / 2 - .56, .30, .56, .021, 2, 7, 'pocketflap', 'pocketflap', bulge=.006))
    M.add(conform('leg_L', 3 * pi / 2 + .55, 3 * pi / 2 - .66, .33, .455, .012, 4, 7, 'pocket', 'pocket', bulge=.006))
    M.add(conform('leg_L', 3 * pi / 2 + .58, 3 * pi / 2 - .69, .315, .365, .016, 2, 7, 'pocketflap', 'pocketflap', bulge=.003))
    # forearm checklist / data cuff, port side
    M.add(conform('arm_L', 4.05, 2.75, .70, .86, .0075, 3, 6, 'checklist', 'checklist', dens=1.6, group='hard'))
    M.add(conform('arm_L', 4.12, 2.68, .685, .71, .0100, 1, 6, 'checkstrap', 'fabric_g'), conform('arm_L', 4.12, 2.68, .85, .875, .0100, 1, 6, 'checkstrap', 'fabric_g'))
    # comm cap + neck seal
    h = np.load(WORK + '/head.npz'); c = h['cap']; fl = (np.cross(np.gradient(c, axis=1), np.gradient(c, axis=0)) * (c - h['HO'])).sum() < 0
    M.add(Patch(c, 'commcap', 'commcap', group='soft', flip=fl, bone='head', dens=1.25, ear=h['capear'], lod=(2, 2)))
    M.add(lathe([(.0725, 1.500), (.0685, 1.535), (.0655, 1.556), (.0660, 1.575), (.0640, 1.590), (.0610, 1.5925), (.0585, 1.588)], A(0, 0, .012), A(0, 1, 0), 'collar', 32, paint='collar', group='soft', weights='collar', dens=1.2))
    # microphone booms
    E = [c[np.unravel_index(np.argmax(h['capear'] * (np.sign(c[..., 0]) == sg)), h['capear'].shape)] for sg in (-1, 1)]
    for sg, e in zip((-1, 1), E):
        mth = A(sg * .020, 1.612, -.128)
        M.add(tube(bez([e + A(sg * .002, -.012, -.010), e + A(-sg * .002, -.042, -.050), mth + A(sg * .022, .000, .022), mth], 12), [.0024] * 9 + [.0026, .0045, .0050], 'mic', 7, paint='plastic_dark', group='soft', bone='head'))
    return M
