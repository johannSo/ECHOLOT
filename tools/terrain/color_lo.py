"""Fernsicht-Karten: public/assets/bodies/<id>/color_lo.webp (1024x512, sRGB der wahren linearen Albedo) aus den Zwischenständen von tools/geo_rocky.
Aufruf: python color_lo.py [id ...]   GEO_WORK = Arbeitsordner mit <id>_prev.npy (float16, H x W x 3, lineare Albedo)"""
import glob, os, sys
import cv2, numpy as np
W = os.environ.get('GEO_WORK', '/tmp/claude-0/s/517651535684/scratchpad/geo_rocky'); OUT = os.path.join(os.path.dirname(__file__), '..', '..', 'public', 'assets', 'bodies')
# Sättigung und Farbkorrektur wie im Geländematerial (src/world/looks.ts), damit Fernkugel und Gelände gleich aussehen
LOOK = {'moon': (.55, 1, 1, 1), 'mercury': (.55, 1, 1, 1), 'io': (1, 1.2, .93, .95), 'europa': (.65, 1, 1, 1), 'ganymede': (.55, 1, 1, 1), 'callisto': (.55, 1, 1, 1), 'enceladus': (.45, 1, 1, 1), 'miranda': (.55, 1, 1, 1), 'triton': (1.6, 1, 1, 1)}
ids = sys.argv[1:] or sorted(os.path.basename(f)[:-9] for f in glob.glob(W + '/*_prev.npy'))
for b in ids:
    a = np.nan_to_num(np.load(f'{W}/{b}_prev.npy').astype('f4')).clip(0, 1); a = cv2.resize(a, (1024, 512), interpolation=cv2.INTER_AREA)
    if b in LOOK: k = LOOK[b]; a = a * np.array(k[1:], 'f4'); l = (a @ np.array([.2126, .7152, .0722], 'f4'))[..., None]; a = (l + (a - l) * k[0]).clip(0, 1)
    s = np.where(a <= .0031308, a * 12.92, 1.055 * np.maximum(a, 1e-9) ** (1 / 2.4) - .055); os.makedirs(f'{OUT}/{b}', exist_ok=True)
    f = f'{OUT}/{b}/color_lo.webp'; cv2.imwrite(f, np.round(s[..., ::-1] * 255).astype('u1'), [cv2.IMWRITE_WEBP_QUALITY, 90]); print(b, a.mean((0, 1)).round(3), os.path.getsize(f) // 1024, 'KB')
