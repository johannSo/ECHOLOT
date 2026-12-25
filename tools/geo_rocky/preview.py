"""Contact sheet: lit globes of the generated data next to a spacecraft photo. usage: preview.py out.png id lon lat [refimg]..."""
from common import *
def cell(b, lo, la, sun=(-50, 10), size=440, exag=1., raw=False):
    A = np.load(f'{WORK}/{b}_prev.npy').astype(F); h = np.load(f'{WORK}/{b}_height.npy'); R = json.load(open(f'{WORK}/manifest.d/{b}.json'))['radius']; return shade_globe(A, h, R, lo, la, sun, size, exag)
def ref(p, size):
    a = cv2.imread(f'{IMG}/{p}.jpg')[..., ::-1]; s = size/max(a.shape[:2]); a = cv2.resize(a, None, fx=s, fy=s, interpolation=cv2.INTER_AREA); o = np.zeros((size, size, 3), np.uint8); o[:a.shape[0], :a.shape[1]] = a[:size, :size]; return o
if __name__ == '__main__':
    out, S = sys.argv[1], 440; rows = []
    for spec in sys.argv[2:]:
        p = spec.split(':'); r = []
        for q in p[1:]:
            if q.startswith('PIA'): r.append(ref(q, S))
            else: v = [float(x) for x in q.split(',')]; r.append(cell(p[0], v[0], v[1], (v[2], v[3]) if len(v) > 3 else (-50, 10), S))
        rows.append(np.hstack(r))
    w = max(r.shape[1] for r in rows); save_png(out, np.vstack([np.pad(r, ((0, 0), (0, w-r.shape[1]), (0, 0))) for r in rows]))
