"""contact sheet spec: sheet.py clip n [side|front|q] -> json for shot.cjs ; frames advance in world space, camera follows, grid 0.25 m stays put"""
import sys, json; from common import OUT, SCRATCH
c, n, v = sys.argv[1], int(sys.argv[2]), sys.argv[3] if len(sys.argv) > 3 else 'side'
m = json.load(open(OUT + '/clips.json'))['clips'][c]; L = []
for i in range(n):
    t = m['duration'] * i / (n if m['loop'] else n - 1) * .9999; z = -m.get('speed', 0) * t; z = z if m.get('speed') else 0
    pos = {'side': [5.2, 1.15, z], 'front': [0, 1.2, z - 5.2], 'q': [-3.0, 1.35, z - 4.2]}[v]; L.append(dict(name=f'sh_{i:02d}', clip=c, t=t, rootz=z, rootyaw=m.get('turn_rate_deg', 0) * t * 3.14159 / 180, pos=pos, at=[0, .95, z], w=300, h=440, fov=26, gridOn=True, visor=2.27))
json.dump(L, open(f'{SCRATCH}/sheet.json', 'w')); print(n)
