"""clay preview of the soft grids"""
import sys, glob
from common import *
reset(); light_setup('studio', .18); m = pbr('m', (.78, .77, .74), .85)
sel = sys.argv[2].split(',') if len(sys.argv) > 2 else None
for p in sorted(glob.glob(WORK + '/soft_*.npz')):
    n = os.path.basename(p)[5:-4]
    if sel and n not in sel: continue
    G = np.load(p)['P']; nv, nu = G.shape[:2]; a = np.arange(nv * nu).reshape(nv, nu); b = np.roll(a, -1, 1)
    F = np.stack([a[:-1], b[:-1], b[1:], a[1:]], -1).reshape(-1, 4)
    V = G.reshape(-1, 3); V = np.c_[V[:, 0], -V[:, 2], V[:, 1]]
    mesh_obj(n, V, F, mat=m)
h = (0, 0, 1.0)
v = sys.argv[1] if len(sys.argv) > 1 else 'full'
if v == 'full':
    shoot(WORK + '/s_a.png', (-2.6, 5, 1.2), (0, 0, .93), (480, 720), lens=95, samples=12)
    shoot(WORK + '/s_b.png', (4.5, -3.2, 1.2), (0, 0, .93), (480, 720), lens=95, samples=12)
else:
    x, y, z, d = map(float, v.split(',')); shoot(WORK + '/s_c.png', (x - .5 * d, y + .8 * d, z + .1), (x, y, z), (800, 600), lens=60, samples=16)
