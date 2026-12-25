"""fast clay preview of all parts"""
import sys
from common import *
from geo import *
import hard, soft_parts as S
def bmesh(name, V, F, mat):
    V = np.c_[V[:, 0], -V[:, 2], V[:, 1]]; F = [list(dict.fromkeys(f)) for f in F.tolist()]; F = [f for f in F if len(f) > 2]
    return mesh_obj(name, V, F, mat=mat)
reset(); light_setup('studio', .2)
MT = {k: pbr(k, *v) for k, v in dict(metal=((.6, .6, .62), .35, 1.), fabric=((.78, .77, .74), .9), dark=((.08, .085, .09), .5), orange=((.8, .2, .05), .5), gray=((.2, .21, .22), .8), sole=((.45, .52, .58), .7), skin=((.72, .5, .4), .5)).items()}
G = glass('g'); M = hard.all_hard()
for f in sorted(os.listdir(WORK)):
    if f.startswith('soft_'):
        q = np.load(WORK + '/' + f)['P']; nv, nu = q.shape[:2]; a = np.arange(nv * nu).reshape(nv, nu); b = np.roll(a, -1, 1)
        bmesh(f, q.reshape(-1, 3), np.stack([a[:-1], b[:-1], b[1:], a[1:]], -1).reshape(-1, 4), MT['fabric'])
def mm(p):
    s = p.paint
    return MT['metal' if s.startswith(('metal', 'anod')) else 'dark' if s in ('plastic_dark', 'lens', 'liner', 'neckdam', 'hose', 'knob') else 'orange' if 'orange' in s else 'gray' if s in ('fabric_g', 'strap') else 'sole' if s in ('sole', 'tread') else 'fabric']
for p in M.p:
    nv, nu = p.P.shape[:2]; a = np.arange(nv * nu).reshape(nv, nu); q = np.stack([a[:-1, :-1], a[:-1, 1:], a[1:, 1:], a[1:, :-1]], -1).reshape(-1, 4); bmesh(p.part, p.P.reshape(-1, 3), q, mm(p))
g = np.load(WORK + '/glove.npz'); bmesh('gR', g['V'], g['F'], MT['fabric']); bmesh('gL', g['V'] * A(-1, 1, 1), g['F'][:, ::-1], MT['fabric'])
import pickle; h = np.load(WORK + '/head.npz'); T = pickle.load(open(WORK + '/head_topo.pkl', 'rb'))
X = h['X']; V = np.c_[X[:, 0], -X[:, 2], X[:, 1]]; mesh_obj('face', V, T['f'], mat=MT['skin'])
c = h['cap']; nv, nu = c.shape[:2]; a = np.arange(nv * nu).reshape(nv, nu); bmesh('cap', c.reshape(-1, 3), np.stack([a[:-1, :-1], a[:-1, 1:], a[1:, 1:], a[1:, :-1]], -1).reshape(-1, 4), MT['fabric'])
bpy = bl()
for s in 'LR':
    bpy.ops.mesh.primitive_uv_sphere_add(radius=float(h['eyer'].mean()), location=(h['eye' + s][0], -h['eye' + s][2], h['eye' + s][1]), segments=48, ring_count=24); bpy.context.object.data.materials.append(MT['metal']); bpy.context.object.data.polygons.foreach_set('use_smooth', [True] * len(bpy.context.object.data.polygons))
q = hard.polar(hard.HC, hard.HR, hard.FWD, 0.01, hard.PHI + 2, 20, 48); nv, nu = q.shape[:2]; a = np.arange(nv * nu).reshape(nv, nu); bmesh('bub', q.reshape(-1, 3), np.stack([a[:-1, :-1], a[:-1, 1:], a[1:, 1:], a[1:, :-1]], -1).reshape(-1, 4), G)
for v in (sys.argv[1] if len(sys.argv) > 1 else 'front,side,back').split(','):
    cam = dict(front=((-1.6, 5.2, 1.3), (0, 0, .96), 100), front0=((0, 5.5, 1.1), (0, 0, .96), 100), side=((5.5, .2, 1.2), (0, 0, .96), 100), back=((2.6, -4.8, 1.6), (0, 0, .96), 100),
      head=((-.55, 1.6, 1.75), (0, 0.03, 1.66), 85), headf=((0, 1.9, 1.69), (0, 0, 1.69), 100), chest=((-.4, 1.7, 1.45), (0, 0, 1.36), 70), hand=((1.5, 1.3, 1.0), (.47, .1, .92), 90), foot=((1.2, 1.5, .5), (.05, 0, .12), 80), pack=((1.1, -2.4, 1.8), (0, -.1, 1.45), 80), hip=((1.3, 1.6, 1.2), (.05, 0, 1.0), 70))[v]
    shoot(f'{WORK}/c_{v}.png', cam[0], cam[1], (560, 780) if v in ('front', 'front0', 'side', 'back') else (760, 700), lens=cam[2], samples=10)
