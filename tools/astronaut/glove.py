"""EVA glove from the CC0 MakeHuman base mesh hand: inflated, smoothed, re-posed. -> work/glove.npz (starboard hand, port = mirror)"""
from common import *
import gzip, json
from skeleton import *
D = DL + '/mpfb2/src/mpfb/data/'
def rot_between(a, b):
    a = a / np.linalg.norm(a); b = b / np.linalg.norm(b); v = np.cross(a, b); c = a @ b; K = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]]); return np.eye(3) + K + K @ K / (1 + c)
def target(V, path, w):
    for l in gzip.open(D + 'targets/macrodetails/' + path + '.target.gz', 'rt'):
        p = l.split()
        if len(p) == 4 and p[0].isdigit(): V[int(p[0])] += w * np.array([float(x) for x in p[1:]])
o = load_obj(D + '3dobjs/base.obj'); V = o['v'].copy()
for s in ('female', 'male'):
    target(V, f'caucasian-{s}-young', .5); target(V, f'universal-{s}-young-averagemuscle-averageweight', .5)
vg = json.load(open(D + 'mesh_metadata/basemesh_vertex_groups.json'))
def grp(n):
    r = []
    for a in vg[n]: r += list(range(a[0], a[1] + 1)) if isinstance(a, list) else [a]
    return r
jn = lambda n: V[grp(n)].mean(0)
W = json.load(open(D + 'rigs/standard/weights.default.json'))['weights']
names = {'wrist.R': 'hand', 'lowerarm02.R': 'fore', 'lowerarm01.R': 'fore'}
for i in range(1, 5): names[f'metacarpal{i}.R'] = 'hand'
fn = ['thumb', 'index', 'middle', 'ring', 'pinky']
for i in range(5):
    for k in range(3): names[f'finger{i + 1}-{k + 1}.R'] = f'{fn[i]}{k + 1}'
bones = ['fore', 'hand'] + [f'{a}{k}' for a in fn for k in (1, 2, 3)]
w = np.zeros((len(V), len(bones)))
for k, b in names.items():
    for i, x in W[k]: w[i, bones.index(b)] += x
hand = w[:, 1:].sum(1) > .35
F = [(f, u) for f, u in zip(o['f'], o['fuv']) if all(hand[i] for i in f) and max(f) < 13380]
use = np.unique([i for f, _ in F for i in f]); re_ = {a: k for k, a in enumerate(use)}
T = lambda p: np.asarray(p) * np.array([-1, 1, -1]) * .1
P = T(V[use]); joints = {}
for i in range(5):
    for k in range(4): joints[f'{fn[i]}{k + 1}'] = T(jn(f'joint-r-finger-{i + 1}-{k + 1}'))
wr = T(jn('joint-r-hand')) if 'joint-r-hand' in vg else T(jn('joint-r-wrist'))
Fi = [[re_[i] for i in f] for f, _ in F]; w = w[use]
tris = np.array([[f[0], f[i], f[i + 1]] for f in Fi for i in range(1, len(f) - 1)])
def vnorm(P):
    n = np.cross(P[tris[:, 1]] - P[tris[:, 0]], P[tris[:, 2]] - P[tris[:, 0]]); N = np.zeros_like(P); [np.add.at(N, tris[:, k], n) for k in range(3)]; return N / np.linalg.norm(N, axis=1, keepdims=True)
import scipy.sparse as sp
n = len(P); E = np.concatenate([[(f[k], f[(k + 1) % len(f)]) for k in range(len(f))] for f in Fi]); E = np.unique(np.sort(E, 1), axis=0)
Ad = sp.coo_matrix((np.ones(len(E) * 2), (np.r_[E[:, 0], E[:, 1]], np.r_[E[:, 1], E[:, 0]])), (n, n)).tocsr(); deg = np.asarray(Ad.sum(1)).ravel()
Lp = lambda X: (Ad @ X) / deg[:, None]
# boundary ring at the wrist stays
from collections import Counter
ec = Counter(tuple(sorted((f[k], f[(k + 1) % len(f)]))) for f in Fi for k in range(len(f))); bd = np.unique([i for e, c in ec.items() if c == 1 for i in e])
sc = 0.194 / np.linalg.norm(joints['middle4'] - wr); print('scale', sc, 'verts', n, 'faces', len(Fi), 'boundary', len(bd))
P = (P - wr) * sc; joints = {k: (v - wr) * sc for k, v in joints.items()}
fing = w[:, 2:].sum(1); tip = w[:, [bones.index(f + '3') for f in fn]].sum(1)
Nn = vnorm(P); 
if (Nn * (P - P.mean(0))).sum() < 0: Nn = -Nn; print('flip normals')
S = P.copy()
for _ in range(3): S = S * .4 + Lp(S) * .6
infl = (.0058 + .0008 * tip)[:, None]; Q = S + vnorm(S) * infl
for _ in range(2): Q = Q * .55 + Lp(Q) * .45
Q += vnorm(Q) * .0011
# align
a = joints['middle1'] - 0; R1 = rot_between(a, FORE_DIR); Q = Q @ R1.T; joints = {k: R1 @ v for k, v in joints.items()}
# roll: palm normal toward body/back
kn = joints['index1'] - joints['pinky1']; pn = np.cross(FORE_DIR, kn); pn /= np.linalg.norm(pn); print('knuckle dir', kn, 'palm n', pn)
ang = float(os.environ.get('ROLL', '0')); 
Q = Q + WR; joints = {k: v + WR for k, v in joints.items()}
# two-island unwrap (palm / back) along the silhouette like a sewn glove
import bpy, bmesh
reset(); quad = [list(f) for f in Fi]; ob = mesh_obj('g', Q, quad); me = ob.data
Nf = np.array([p.normal[:] for p in me.polygons]); 
axis = -pn if (vnorm(Q)[:, 0] * 0).sum() else pn
# local side test: normal against finger-plane axis; thumb uses its own axis
tj = joints['thumb4'] - joints['thumb1']; tj /= np.linalg.norm(tj); ta = np.cross(tj, np.cross(axis, tj)); ta /= np.linalg.norm(ta)
wt = w[:, 2:5].sum(1); fw_ = np.array([wt[f].mean() for f in quad]); ax_f = axis[None] * (1 - fw_[:, None]) + ta[None] * fw_[:, None]
side = (Nf * ax_f).sum(1) > 0
adj = {}
for k, f in enumerate(quad):
    for a_ in range(len(f)): adj.setdefault(tuple(sorted((f[a_], f[(a_ + 1) % len(f)]))), []).append(k)
for _ in range(12):      # majority filter -> clean seam
    c = side.astype(float) * 1.01; n_ = np.ones(len(quad))
    for e in adj.values():
        if len(e) == 2: c[e[0]] += side[e[1]]; c[e[1]] += side[e[0]]; n_[e[0]] += 1; n_[e[1]] += 1
    side = c / n_ > .5
# keep one component per side
import scipy.sparse.csgraph as cg
L = [(a_, b_) for a_, b_ in (e for e in adj.values() if len(e) == 2) if side[a_] == side[b_]]; L = np.array(L)
nc, lab = cg.connected_components(sp.coo_matrix((np.ones(len(L)), (L[:, 0], L[:, 1])), (len(quad),) * 2), False); sizes = np.bincount(lab); 
for c_ in np.argsort(sizes)[:-2]: side[lab == c_] = ~side[lab == c_]
key = {tuple(sorted(e.vertices)): e.index for e in me.edges}
for e, fs in adj.items():
    if len(fs) == 2 and side[fs[0]] != side[fs[1]]: me.edges[key[e]].use_seam = True
bpy.context.view_layer.objects.active = ob; ob.select_set(True); bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.unwrap(method='ANGLE_BASED', margin=0.0); bpy.ops.object.mode_set(mode='OBJECT')
uvl = np.empty(len(me.loops) * 2); me.uv_layers.active.data.foreach_get('uv', uvl); uvl = uvl.reshape(-1, 2)
FU = []; k = 0
for f in quad: FU.append([uvl[k + j] for j in range(len(f))]); k += len(f)
FU = np.array([f if len(f) == 4 else f + [f[-1]] for f in FU])
F4 = np.array([f if len(f) == 4 else f + [f[-1]] for f in quad])
for sd in (False, True):   # scale each island to metres
    m_ = side == sd; p3 = Q[F4[m_]]; a3 = np.linalg.norm(np.cross(p3[:, 2] - p3[:, 0], p3[:, 3] - p3[:, 1]), axis=1).sum(); q2 = FU[m_]; d1 = q2[:, 2] - q2[:, 0]; d2 = q2[:, 3] - q2[:, 1]; a2 = np.abs(d1[:, 0] * d2[:, 1] - d1[:, 1] * d2[:, 0]).sum(); FU[m_] *= (a3 / a2) ** .5
    print('side', sd, m_.sum(), 'uv m', np.ptp(FU[m_].reshape(-1, 2), 0))
np.savez(WORK + '/glove.npz', V=Q, F=F4, FU=FU, side=side, w=w, bones=bones, jn=list(joints), jp=np.array(list(joints.values())), bd=bd, axis=pn)
