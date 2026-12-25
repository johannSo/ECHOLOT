"""Eisweider (eur_grazer): SDF body with 7 pairs of tube feet, feeding hem and papillae -> marching cubes -> GLB.
Usage: python build_grazer.py <out_dir_raw> ; needs numpy, scipy, scikit-image. Unit length 1 m, forward +Z, feet up (+Y, towards the ice at y=0).
Custom attribute _ARIG = ((foot id+1)/16, weight along limb, kind/8 [0 body 1 foot 2 papilla 3 hem 5 gut], thickness/0.2 m)
"""
import sys, json, struct, numpy as np
from skimage import measure
from scipy.spatial import cKDTree
out = sys.argv[1]; rng = np.random.default_rng(5)
CY = -0.215                                   # body axis height below the ice
def smin(a, b, k): h = np.clip(.5 + .5 * (b - a) / k, 0, 1); return b * (1 - h) + a * h - k * h * (1 - h)
def capsule(P, a, b, ra, rb):
    ab = b - a; t = np.clip(((P - a) @ ab) / (ab @ ab), 0, 1); return np.linalg.norm(P - a - t[..., None] * ab, axis=-1) - (ra + (rb - ra) * t), t
def bez(p0, p1, p2, n): t = np.linspace(0, 1, n)[:, None]; return (1 - t) ** 2 * p0 + 2 * t * (1 - t) * p1 + t * t * p2
limbs = []   # (kind, id, pts, radii)
for i in range(7):
    z = -0.36 + 0.118 * i + (0.02 if i == 0 else 0)
    for sd in (-1, 1):
        spread = 0.125 + 0.035 * np.sin(np.pi * (i + .5) / 7); j = rng.normal(0, .006, 3)
        p0 = np.array([sd * spread * .75, CY + .055, z]); p2 = np.array([sd * (spread + .075), -.006, z + .012]) + j * [1, 0, 1]
        p1 = np.array([sd * (spread + .095), CY + .10, z - .012])
        limbs.append((1, i * 2 + (sd > 0), bez(p0, p1, p2, 9), np.array([.052, .045, .039, .034, .030, .0275, .026, .026, .028])))
for (x, z, ln, lx, lz, r) in [(.05, .24, .42, .10, .16, .0135), (-.055, .20, .36, -.13, .10, .0125), (.02, -.24, .22, .05, -.16, .0115)]:
    p0 = np.array([x, CY - .15, z]); p2 = p0 + [lx, -ln, lz]; p1 = p0 + [-lx * .5, -ln * .62, -lz * .4]
    limbs.append((2, 0, bez(p0, p1, p2, 11), r * np.array([2.2, 1.7, 1.35, 1.2, 1.05, .95, .85, .75, .66, .56, .45])))
for k in range(30):                            # small soft warts along the flanks and belly (thin cones)
    a = np.pi + (rng.random() - .5) * 2.1; z = rng.uniform(-.36, .33); R = .188 * np.sin(np.pi * np.clip(.055 + (z + .43) / .82 * .885, 0, 1)) ** .52
    dr = np.array([np.sin(a), np.cos(a), 0]); p0 = np.array([0, CY, z]) + dr * R * .93; ln = rng.uniform(.035, .06); limbs.append((2, 1, bez(p0, p0 + dr * ln * .7, p0 + dr * (ln + .02) + [0, 0, -.015], 5), np.array([.017, .013, .010, .0075, .005])))
for k in range(13):                            # feeding hem: a fan of short soft lobes around the front, pressed to the ice
    a = (k - 6) / 6 * 1.35; dr = np.array([np.sin(a), 0, np.cos(a)])
    p0 = np.array([0, CY + .055, .345]) + dr * .055; p2 = np.array([0, -.012, .375]) + dr * (.115 + .012 * (k % 2)); p1 = p0 + dr * .075 + [0, .05, 0]
    limbs.append((3, k, bez(p0, p1, p2, 7), np.array([.026, .023, .020, .018, .018, .0195, .021])))
h = 0.0085
xs = [np.arange(a, b, h) for a, b in ((-.29, .29), (-.70, .03), (-.56, .56))]
G = np.stack(np.meshgrid(*xs, indexing='ij'), -1); sh = G.shape[:3]; P = G.reshape(-1, 3)
def body(P):
    z = P[:, 2]; t = np.clip((z + .43) / .82, 0, 1)
    r = .188 * np.power(np.clip(np.sin(np.pi * np.clip(.055 + t * .885, 0, 1)), 0, 1), .52) * (1 - .10 * t)
    folds = .0032 * np.sin(z * 74 + 1.5 * np.sin(P[:, 0] * 14)) + .0035 * np.sin(z * 31 + 2 * P[:, 0] * 9 + 1)
    q = np.stack([P[:, 0] / 1.06, (P[:, 1] - CY) / .92], -1); zc = np.clip(z, -.43, .39)
    return np.sqrt((q ** 2).sum(-1) + (z - zc) ** 2) - r - folds
d = body(P).astype(np.float32)
for kind, i, pts, rad in limbs:
    lo = pts.min(0) - .09; hi = pts.max(0) + .09; m = np.all((P > lo) & (P < hi), 1); dl = np.full(m.sum(), 9.)
    for a, b, ra, rb in zip(pts[:-1], pts[1:], rad[:-1], rad[1:]): dl = smin(dl, capsule(P[m], a, b, ra, rb)[0], .006)
    if kind == 1:                              # sucker disc
        e = pts[-1]; q = P[m] - e; R2 = np.array([.036, .009, .036]); k0 = np.linalg.norm(q / R2, axis=1); k1 = np.linalg.norm(q / R2 ** 2, axis=1); dl = smin(dl, k0 * (k0 - 1) / np.maximum(k1, 1e-6), .012)   # true ellipsoid distance, neighbouring feet must not fuse
    d[m] = smin(d[m], dl, .045 if kind == 1 else (.022 if i == 0 else .012) if kind == 2 else .016)
V, F, N, _ = measure.marching_cubes(d.reshape(sh), 0, spacing=(h,) * 3); V += [x[0] for x in xs]; F = F[:, ::-1]
print('mc', len(V), len(F))
# rig weights
kindA = np.zeros(len(V)); idA = -np.ones(len(V)); wA = np.zeros(len(V)); best = np.full(len(V), 1e9); thick = np.full(len(V), .13)
for kind, i, pts, rad in limbs:
    n = 60; s = np.linspace(0, 1, n); dense = np.stack([np.interp(s, np.linspace(0, 1, len(pts)), pts[:, c]) for c in range(3)], -1); rr = np.interp(s, np.linspace(0, 1, len(rad)), rad)
    dist, k = cKDTree(dense).query(V); sd = dist / rr[k]; w = s[k]; ok = (sd < 1.75) & (dist < best)
    fall = np.clip((1.75 - sd) / .7, 0, 1); fall = fall * fall * (3 - 2 * fall); best[ok] = dist[ok]; kindA[ok] = kind; idA[ok] = i; wA[ok] = (w * fall)[ok]; thick[ok] = (rr[k] * 2 * fall + .13 * (1 - fall))[ok]
thick = np.where(kindA == 0, .13, thick)
nm = -N if np.mean(np.einsum('ij,ij->i', N, V - V.mean(0))) < 0 else N
fn = np.cross(V[F[:, 1]] - V[F[:, 0]], V[F[:, 2]] - V[F[:, 0]])
if np.mean(np.einsum('ij,ij->i', fn, nm[F[:, 0]])) < 0: F = F[:, ::-1]   # counter-clockwise seen from outside
rig = np.stack([(idA + 1) / 16, wA, kindA / 8, thick / .2], -1).astype('f4')   # normalised for quantisation
# gut: a tube with bends, stuffed with grazed mat, drawn as the opaque core
def tube(pts, rad, nr=9):
    pts = np.asarray(pts); T = np.gradient(pts, axis=0); T /= np.linalg.norm(T, axis=1)[:, None]; U = np.cross(T, [1, 0, .01]); U /= np.linalg.norm(U, axis=1)[:, None]; W = np.cross(T, U)
    a = np.linspace(0, 2 * np.pi, nr + 1); n = U[:, None] * np.cos(a)[None, :, None] + W[:, None] * np.sin(a)[None, :, None]; v = pts[:, None] + n * rad[:, None, None]
    i = np.arange((len(pts) - 1) * nr); r, c = i // nr, i % nr; A = r * (nr + 1) + c; q = np.stack([A, A + 1, A + nr + 1, A + 1, A + nr + 2, A + nr + 1], -1).reshape(-1, 3)
    return v.reshape(-1, 3), n.reshape(-1, 3), (q if np.einsum('ij,ij->i', np.cross(v.reshape(-1, 3)[q[:, 1]] - v.reshape(-1, 3)[q[:, 0]], v.reshape(-1, 3)[q[:, 2]] - v.reshape(-1, 3)[q[:, 0]]), n.reshape(-1, 3)[q[:, 0]]).mean() > 0 else q[:, ::-1]), np.repeat(np.linspace(0, 1, len(pts)), nr + 1)
s = np.linspace(0, 1, 74); zz = np.interp(s, [0, .42, .52, .78, .88, 1], [.33, -.27, -.31, .10, .12, -.40]); xx = .035 * np.sin(s * 9) + np.interp(s, [0, .45, .55, .85, 1], [0, .04, -.045, -.05, 0]) + .010 * np.sin(s * 60)
yy = CY + np.interp(s, [0, .45, .55, .85, 1], [.03, -.035, -.045, -.02, .0]) + .008 * np.sin(s * 47)
gv, gn, gf, gs = tube(np.stack([xx, yy, zz], -1), np.interp(s, [0, .06, .4, .55, .9, 1], [.012, .026, .036, .034, .026, .010]) * (1 + .16 * np.sin(s * 71) * np.sin(s * 23)))
def glb(path, meshes):
    buf = b''; acc = []; views = []; ms = []
    def add(a, target, typ, ct, mm=False):
        nonlocal buf
        b = a.tobytes(); views.append(dict(buffer=0, byteOffset=len(buf), byteLength=len(b), target=target)); buf += b + b'\0' * (-len(b) % 4)
        e = dict(bufferView=len(views) - 1, componentType=ct, count=len(a), type=typ)
        if mm: e.update(min=a.min(0).tolist(), max=a.max(0).tolist())
        acc.append(e); return len(acc) - 1
    for name, v, n, f, r in meshes:
        at = dict(POSITION=add(v.astype('f4'), 34962, 'VEC3', 5126, True), NORMAL=add(n.astype('f4'), 34962, 'VEC3', 5126), _ARIG=add(r.astype('f4'), 34962, 'VEC4', 5126))
        ms.append(dict(name=name, primitives=[dict(attributes=at, indices=add(f.astype('u4').reshape(-1), 34963, 'SCALAR', 5125))]))
    j = json.dumps(dict(asset=dict(version='2.0', generator='echolot build_grazer.py'), scene=0, scenes=[dict(nodes=list(range(len(ms))))], nodes=[dict(mesh=i, name=m['name']) for i, m in enumerate(ms)], meshes=ms, accessors=acc, bufferViews=views, buffers=[dict(byteLength=len(buf))])).encode()
    j += b' ' * (-len(j) % 4); open(path, 'wb').write(struct.pack('<III', 0x46546C67, 2, 28 + len(j) + len(buf)) + struct.pack('<II', len(j), 0x4E4F534A) + j + struct.pack('<II', len(buf), 0x004E4942) + buf)
glb(f'{out}/grazer_raw.glb', [('body', V, nm, F, rig), ('gut', gv, gn, gf, np.stack([gs * 0, gs, gs * 0 + 5 / 8, gs * 0], -1))])
