"""Last step before assemble.py: requantise heights so that the step suits the pixel spacing (slope error < 0.2 %, < 0.6 % on the small bodies).
Global grids come from the float arrays in WORK, insets from their Int16 files. Idempotent."""
from common import *
import glob
G = dict(moon=5, mars=8, mercury=5, io=5, europa=2, ganymede=5, callisto=5, titan=2, enceladus=2, miranda=2, triton=2, phobos=.3, deimos=.2, mimas=3, tethys=3, dione=3, rhea=4, iapetus=4, ariel=3, umbriel=3, titania=4, oberon=4, charon=3, pluto=4, ceres=4)
S = dict(damascus=.1, conamara=.05, candor=.4, raditladi=.2, verona=.4, daedalus=.2, ligeia=.05, southcap=.05)
def write(p, h, s, off):
    v = np.round((h-off)/s); assert np.abs(v).max() < 32760
    with open(p, 'wb') as f: f.write(gzip.compress(v.astype('<i2').tobytes(), 9, mtime=0))
    return float(np.abs(v*s+off-h).max())
for b, s in G.items():
    j = f'{WORK}/manifest.d/{b}.json'; e = json.load(open(j)); h = np.load(f'{WORK}/{b}_height.npy'); k = e['height']; assert h.shape == (k['h'], k['w'])
    off = float(round(k['offset'])); er = write(f'{OUT}/{k["file"]}', h, s, off); k.update(scale=s, offset=off); json.dump(e, open(j, 'w'))
    print(f'{b:10s} max err {er:.2f} m', os.path.getsize(f'{OUT}/{k["file"]}'))
for j in sorted(glob.glob(WORK+'/site_*_*.json')):
    e = json.load(open(j)); s = S[e['name']]
    if abs(e['scale']-s) < 1e-9: continue
    p = f'{OUT}/{e["file"]}'; h = np.frombuffer(gzip.decompress(open(p, 'rb').read()), '<i2').astype(np.float64)*e['scale']+e['offset']
    er = write(p, h, s, e['offset']); e['scale'] = s; json.dump(e, open(j, 'w')); print(f'{e["name"]:10s} max err {er:.3f} m', os.path.getsize(p))
