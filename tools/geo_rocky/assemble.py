"""merge per-body entries + site entries into public/assets/bodies/manifest.json (foreign entries are kept)"""
from common import *
import glob
PROJ = 'gnomonic local tangent plane, row0=north, east right; dir=normalize(R*up+x*east+y*north); height above the sphere of radius R'
p = OUT + '/manifest.json'; M = json.load(open(p)) if os.path.exists(p) else {}
for f in sorted(glob.glob(WORK + '/manifest.d/*.json')):
    b = os.path.basename(f)[:-5]; e = json.load(open(f)); old = e['sites']; e['sites'] = []
    for g in sorted(glob.glob(f'{WORK}/site_{b}_*.json')):
        s = json.load(open(g)); s['res'] = s['w']; s['projection'] = PROJ; e['sites'].append(s)
    e['sites'] += [dict(o, res=o['w'], projection=PROJ) for o in old if o['name'] not in [s['name'] for s in e['sites']]]
    M[b] = e
M['_format'] = dict(mapping='equirect, lon -180..180 left to right, lon 0 centre, row 0 = north, pixel-centred', height='gzip little-endian Int16, metres = value*scale + offset, relative to radius', color='KTX2 ETC1S, sRGB, mipmapped, first row north; linear albedo = texture_linear * color.albedoScale')
json.dump(M, open(p, 'w'), indent=1); tot = 0
for b, e in M.items():
    if b[0] == '_' or 'color' not in e: continue
    fs = [e['color']['file'], e['height']['file']] + [s['file'] for s in e['sites']]; sz = [os.path.getsize(f'{OUT}/{f}') if os.path.exists(f'{OUT}/{f}') else -1 for f in fs]; tot += sum(sz); print(f'{b:10s}', [round(s/1e6, 2) for s in sz], [s['name'] for s in e['sites']])
print('total MB', tot/1e6)
