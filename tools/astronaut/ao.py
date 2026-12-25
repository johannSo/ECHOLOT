"""Ambient occlusion with Cycles (cloth folds use the simulated grids). -> work/ao_soft.npy, ao_hard.npy, ao_face.npy"""
import pickle
from common import *
import build, soft_parts as S
from geo import *
R = int(os.environ.get('AO_SIZE', '1024')); SPP = int(os.environ.get('AO_SPP', '24'))
D = pickle.load(open(WORK + '/build.pkl', 'rb')); sc = reset(); bpy = bl(); SZ = build.SIZE
sc.world = bpy.data.worlds.new('w'); sc.world.light_settings.distance = .30
def to_bl(V): return np.c_[V[:, 0], -V[:, 2], V[:, 1]]
def obj(name, V, F, UV):
    F2, U2 = [], []
    for f, u in zip(F.tolist(), UV):
        k = [i for i in range(len(f)) if f[i] not in f[:i]]
        if len(k) > 2: F2.append([f[i] for i in k]); U2 += [u[i] for i in k]
    U2 = np.array(U2); ob = mesh_obj(name, to_bl(V), F2, uvs=np.c_[U2[:, 0], 1 - U2[:, 1]]); return ob
def target(ob, name):
    im = bpy.data.images.new(name, R, R, float_buffer=True, is_data=True); m = bpy.data.materials.new(name); m.use_nodes = True; t = m.node_tree.nodes.new('ShaderNodeTexImage'); t.image = im; m.node_tree.nodes.active = t; ob.data.materials.append(m); return im
objs = {}
for g in ('soft', 'hard'):
    m, N = D[g]['mesh'][0]; parts = D[g]['parts']; Vs, Fs, Us = [], [], []; o = 0
    for k, p in enumerate(parts):
        if p.hi is None:
            sel = m['PID'] == k; f = m['F'][sel]; vi, inv = np.unique(f, return_inverse=True); Vs.append(m['V'][vi]); Fs.append(inv.reshape(-1, 4) + o); Us.append(m['UV'][sel]); o += len(vi); continue
        G = p.hi; nv, nu = G.shape[:2]; jj = np.unique(np.r_[np.arange(0, nv, 3), nv - 1]); ii = np.unique(np.r_[np.arange(0, nu, 3), nu - 1]); Q = G[np.ix_(jj, ii)]; x, y, w, h, rot = p.isl
        cu = np.interp(ii / (nu - 1) * (p.P.shape[1] - 1), np.arange(p.P.shape[1]), p.u) / p.u[-1]; cv = np.interp(jj / (nv - 1) * (p.P.shape[0] - 1), np.arange(p.P.shape[0]), p.v) / p.v[-1]; uu, vv = np.meshgrid(cu, cv)
        px = np.stack([x + .5 + uu * (w - 1), y + .5 + vv * (h - 1)], -1) if not rot else np.stack([x + .5 + vv * (h - 1), y + .5 + uu * (w - 1)], -1); a = np.arange(uu.size).reshape(uu.shape); q = np.stack([a[:-1, :-1], a[:-1, 1:], a[1:, 1:], a[1:, :-1]], -1).reshape(-1, 4)
        if p.flip: q = q[:, ::-1]
        Vs.append(Q.reshape(-1, 3)); Fs.append(q + o); Us.append(px.reshape(-1, 2)[q]); o += uu.size
    ob = obj(g, np.concatenate(Vs), np.concatenate(Fs), np.concatenate(Us) / SZ); objs[g] = (ob, target(ob, g))
h = np.load(WORK + '/head.npz'); T = pickle.load(open(WORK + '/head_topo.pkl', 'rb')); vt = T['vt']; f = T['f'][:9230]; U = np.array([vt[i] for u in T['fuv'][:9230] for i in u]); ob = mesh_obj('face', to_bl(h['X']), f, uvs=U); objs['face'] = (ob, target(ob, 'face'))
sc.cycles.samples = SPP; sc.render.bake.margin = 6; sc.render.bake.use_clear = True
for g, (ob, im) in objs.items():
    if g not in os.environ.get('AO_ONLY', 'soft,hard,face'): continue
    bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob; t = time.time(); bpy.ops.object.bake(type='AO'); a = np.array(im.pixels[:], np.float32).reshape(R, R, 4)[::-1, :, 0]
    from scipy.ndimage import gaussian_filter, median_filter; a = gaussian_filter(median_filter(a, 3), .7); np.save(f'{WORK}/ao_{g}.npy', a); print(g, a.mean(), time.time() - t)
