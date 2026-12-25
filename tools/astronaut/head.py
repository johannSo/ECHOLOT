"""Mika's head from the ICT FaceKit light model (MIT). -> work/head.npz : face mesh + morph deltas, cap grid, eyes, lash strips"""
from common import *
import bpy
from mathutils.bvhtree import BVHTree
from mathutils import Vector
from geo import nrm, frame, A
def rim(th):      # opening half angle by clock angle (0 = up): brow line .. temples .. jaw
    c, s = np.cos(th), np.abs(np.sin(th)); up = np.clip(c, 0, 1); dn = np.clip(-c, 0, 1)
    return 77 - 27 * up ** 1.5 - 14 * dn ** 1.2 - 2 * s
def main():
    I = DL + '/ict/'
    o = load_obj(I + 'generic_neutral_mesh.obj'); N = o['v']; ids = [load_verts(I + f'identity{i:03d}.obj') - N for i in range(30)]
    rng = np.random.default_rng(3); W = [np.zeros(30)] + [rng.normal(size=30) * .75 for _ in range(9)]
    w = W[7] * .80 + W[1] * .16; w[8:] *= .9                      # androgynous blend
    V = N + sum(w[i] * ids[i] for i in range(30))
    ex = lambda n: load_verts(I + n + '.obj') - N
    # lived-in asymmetry + relaxed mouth, a trace of squint
    V = V + .10 * ex('browInnerUp_L') + .10 * ex('browOuterUp_L') + .06 * ex('browDown_R') + .10 * ex('mouthSmile_L') + .06 * ex('mouthSmile_R') + .10 * ex('eyeSquint_L') + .14 * ex('eyeSquint_R') + .05 * (ex('eyeBlink_L') + ex('eyeBlink_R')) + .03 * ex('eyeBlink_R')
    mor = {'blink': .95 * (ex('eyeBlink_L') + ex('eyeBlink_R')), 'brow': .75 * (ex('browInnerUp_L') + ex('browInnerUp_R')) + .5 * (ex('browOuterUp_L') + ex('browOuterUp_R')),
           'mouth_open': .20 * ex('jawOpen')}
    # sphere fits of the eyeballs
    def fit(P):
        a = np.c_[2 * P, np.ones(len(P))]; x = np.linalg.lstsq(a, (P ** 2).sum(1), rcond=None)[0]; return x[:3], np.sqrt(x[3] + x[:3] @ x[:3])
    scl = {'L': V[21451:22221], 'R': V[23021:23791]}; eyes = {}
    for s, P in scl.items():
        c, r = fit(P[P[:, 2] < np.percentile(P[:, 2], 80)]); eyes[s] = (c, r)
    mid = (eyes['L'][0] + eyes['R'][0]) / 2; TGT = A(0, 1.688, -.066)
    T = lambda p: (np.asarray(p) - A(0, mid[1], mid[2])) * A(-1, 1, -1) * .0100 + TGT
    D = lambda d: d * A(-1, 1, -1) * .0100
    print({s: (T(c).round(4), round(r, 3)) for s, (c, r) in eyes.items()}, 'cornea z', scl['L'][:, 2].max() - eyes['L'][0][2])
    X = T(V); print('head bounds', X[:11248].min(0), X[:11248].max(0))
    F = [f for f in o['f'][:11144]]; bvh = BVHTree.FromPolygons([Vector(p) for p in X[:11248]], F)
    HO = A(0, 1.705, .012)                                        # cap polar origin
    fw = nrm(A(0, -.10, -1)); Fr = frame(fw)
    nu, nv = 56, 22; th = np.linspace(0, 2 * np.pi, nu + 1); C = np.zeros((nv, nu + 1, 3)); lab = np.zeros((nv, nu + 1, 2))
    for i, t in enumerate(th):
        r0 = rim(t); ph = np.radians(r0 + (180 - r0) * np.linspace(0, 1, nv) ** 1.15)
        for j, p in enumerate(ph):
            d = np.sin(p) * (np.cos(t) * Fr[2] + np.sin(t) * Fr[0]) + np.cos(p) * Fr[1]
            hit = bvh.ray_cast(Vector(HO + d * .30), Vector(-d), .30)[0]; r = np.linalg.norm(np.array(hit) - HO) if hit else .11
            C[j, i] = d; lab[j, i] = (min(r, .118), 0)
    R = lab[..., 0]
    from scipy.ndimage import gaussian_filter, maximum_filter
    R2 = np.concatenate([R[:, -9:-1], R, R[:, 1:9]], 1); R2 = gaussian_filter(maximum_filter(R2, (3, 3)), (1.6, 1.8)); R = R2[:, 8:-8]; R[:, -1] = R[:, 0]
    ear = np.stack([np.exp(-(((HO + C * R[..., None]) - X_e) ** 2).sum(2) / (2 * .023 ** 2)) for X_e in (X[:11248][np.argmin(X[:11248][:, 0])] + A(.006, 0, 0), X[:11248][np.argmax(X[:11248][:, 0])] - A(.006, 0, 0))]).max(0)
    off = .0042 + .010 * np.clip(ear * 1.6, 0, 1); off[0] *= .15; off[1] *= .8
    cap = HO + C * (R + off)[..., None]
    np.savez(WORK + '/head.npz', X=X, cap=cap, capear=ear, **{'m_' + k: D(d) for k, d in mor.items()}, eyeL=T(eyes['L'][0]), eyeR=T(eyes['R'][0]), eyer=np.array([eyes['L'][1], eyes['R'][1]]) * .01, HO=HO, Fr=Fr)
    import pickle; pickle.dump(dict(f=o['f'][:11144], fuv=o['fuv'][:11144], vt=o['vt'], lash=(o['f'][25304:26384], o['fuv'][25304:26384])), open(WORK + '/head_topo.pkl', 'wb'))
if __name__ == '__main__': main()
