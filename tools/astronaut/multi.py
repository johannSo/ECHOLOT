"""one sheet with several clips: multi.py out clip:n:view ..."""
import sys, json, subprocess, os, glob
from common import SCRATCH, WORK
L = []; D = os.path.dirname(os.path.abspath(__file__))
for f in glob.glob(WORK + '/sh_*.png'): os.remove(f)
for k, a in enumerate(sys.argv[2:]):
    c, n, v = a.split(':'); subprocess.run([sys.executable, D + '/sheet.py', c, n, v], stdout=subprocess.DEVNULL); q = json.load(open(SCRATCH + '/sheet.json'))
    for s in q: s['name'] = f'sh_{k}_{s["name"][3:]}'; s['w'], s['h'] = 270, 400
    L += q
json.dump(L, open(SCRATCH + '/sheet.json', 'w')); r = subprocess.run([D + '/shot.sh', 'sheet.json'], capture_output=True, text=True); print(r.stdout[-500:])
rows = []
for k in range(len(sys.argv) - 2): o = f'{WORK}/row_{k}.png'; subprocess.run(['montage'] + sorted(glob.glob(f'{WORK}/sh_{k}_*.png')) + ['-tile', 'x1', '-geometry', '+1+1', o]); rows.append(o)
subprocess.run(['convert'] + rows + ['-append', f'{WORK}/{sys.argv[1]}.png'])
