"""Schilder-Auflagen der englischen Fassung → public/assets/labels_en/. Aus drei gleich großen Bildern (Original, deutsche Gegenprobe, englisch)
wird das Original plus Schriftunterschied, und davon bleiben nur die geänderten 16-px-Blöcke samt Nachbarblock deckend; der Rest ist durchsichtig.
src/render/labelsEn.ts zeichnet sie beim Laden über die ausgelieferte Textur. usage: overlay.py <scratch>   (Ordner siehe JOBS)
Vorher: tools/cockpit/labels_en.py, tools/astronaut/labels_en.py, tools/props/labels_en.py, tools/ship/labels_en.py, je einmal deutsch und englisch."""
import os, shutil, sys; import numpy as np; from PIL import Image; from scipy import ndimage as ni
HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.abspath(HERE + '/../../public/assets/labels_en'); os.makedirs(OUT, exist_ok=True); Image.MAX_IMAGE_PIXELS = None
rgb = lambda p: np.asarray(Image.open(p).convert('RGB')).astype(np.int16)
def overlay(name, orig, de, en, size=None, q=88):
    o, d, e = rgb(orig), rgb(de), rgb(en); r = np.clip(o + e - d, 0, 255).astype(np.uint8); k = np.abs(e - d).max(-1) > 1; im = Image.fromarray(r); n = size or r.shape[0]
    if n != r.shape[0]: f = r.shape[0] // n; im = im.resize((n, n), Image.LANCZOS); k = k.reshape(n, f, n, f).any((1, 3))
    b = ni.binary_dilation(k.reshape(n // 16, 16, n // 16, 16).any((1, 3)), np.ones((3, 3))); a = np.repeat(np.repeat(b, 16, 0), 16, 1); im.putalpha(Image.fromarray((a * 255).astype(np.uint8)))
    p = f'{OUT}/{name}.webp'; im.save(p, quality=q, method=6, alpha_quality=100); print(f'{name:22} {n} deckend {a.mean() * 100:5.2f} %  {os.path.getsize(p) / 1024:7.1f} KB')
def jobs(S):
    P, K, C = S + '/props/out', S + '/en/tex/pr/out', S + '/cdtv/bl/out'; A = S + '/en/tex/as_'; H = S + '/en/tex/hu_'; full = lambda n, p: (shutil.copy(p, f'{OUT}/{n}.webp'), print(f'{n:22} ganz {os.path.getsize(p) / 1024:.1f} KB'))
    full('panel_base', S + '/en/tex/ck_en/panel_base.webp')
    for n, f in (('suit_display', 'suit_display'), ('scanner_screen', 'scan_screen')): Image.open(f'{A}en/{f}.png').convert('RGB').save(f'{OUT}/{n}.webp', quality=92, method=6); print(n, os.path.getsize(f'{OUT}/{n}.webp') // 1024, 'KB')
    for t, q in (('color', 88), ('normal', 92)): [overlay(f'suit_hard_{t}{x}', f'{A}de/suit_hard_{t}.png', f'{A}de/suit_hard_{t}.png', f'{A}en/suit_hard_{t}.png', z, q) for x, z in (('', None), ('_1k', 1024))]
    overlay('suit_scan_color', A + 'de/suit_scan_color.png', A + 'de/suit_scan_color.png', A + 'en/suit_scan_color.png')
    for x, z in (('', None), ('_lod', 1024)): overlay('hull_base' + x, H + 'de/hull_base.png', H + 'de/hull_base.png', H + 'en/hull_base.png', z)
    overlay('hull_orm', H + 'de/hull_orm.png', H + 'de/hull_orm.png', H + 'en/hull_orm.png', 2048, 86)
    for n, o in (('capsule', P), ('capint', P), ('nereus', P), ('knocker', P), ('lotcamp', C)): overlay(n + '_color', f'{o}/{n}_color.png', f'{K}/{n}_lab_de.png', f'{K}/{n}_lab_en.png')
    for n in ('daedalus', 'cabinet'): calm(n, P, K); overlay(n + '_graded', f'{P}/{n}_graded.png', f'{K}/{n}_de_graded.png', f'{K}/{n}_en_graded.png')
def calm(n, P, K):   # Station und Schrank laufen nach dem Backen noch durch calm() aus build_station.py: gleiche Abstimmung auf beide Fassungen
    s = open(HERE + '/../props/build_station.py').read(); a = s.index('def calm(n):'); g = {'np': np, 'Image': Image, 'TMP': K}; exec(s[a:s.index('def atlas(')], g); shutil.copy(f'{P}/{n}_orm.png', f'{K}/{n}_orm.png'); o = rgb(f'{P}/{n}_color.png'); d, e = rgb(f'{K}/{n}_lab_de.png'), rgb(f'{K}/{n}_lab_en.png')
    for l, x in (('de', o), ('en', np.clip(o + e - d, 0, 255))): Image.fromarray(x.astype(np.uint8)).save(f'{K}/{n}_{l}_color.png'); shutil.copy(f'{K}/{n}_orm.png', f'{K}/{n}_{l}_orm.png'); g['calm'](f'{n}_{l}')
    print(n, 'Gegenprobe calm(): größte Abweichung', np.abs(rgb(f'{K}/{n}_de_graded.png') - rgb(f'{P}/{n}_graded.png')).max())
if __name__ == '__main__': jobs(os.path.abspath(sys.argv[1]))
