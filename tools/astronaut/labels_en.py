"""Englische Aufnäher, Rucksack-, Brust- und Gerätebeschriftung: malt suit_hard und scanner mit dem vorhandenen Maler neu, nur die Wörter sind übersetzt.
usage: ASTRO_SCRATCH=<ordner mit work/ aus deliver.sh all> ASTRO_SIZE=2048 labels_en.py <out> [de]   ("de" = Gegenprobe zur ausgelieferten Fassung)
Danach tools/labels/overlay.py: nur die geänderten Felder werden ausgeliefert."""
import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import common; from common import *
SRC, OUT_ = common.WORK, sys.argv[1]; DE = 'de' in sys.argv[2:]; os.makedirs(OUT_, exist_ok=True)
import decals, nat; from PIL import Image, ImageDraw, ImageFont
T = {} if DE else {
  'BLUTGRUPPE 0+': 'BLOOD GROUP O+', 'DECOMP 29,6 kPa': 'DECOMP 29.6 kPa', 'HORCHPOSTEN': 'LISTENING POST', 'EVA 1  ·  AUSSTIEG': 'EVA 1  ·  EGRESS', 'ANZUGDRUCK': 'SUIT PRESSURE', '29,6': '29.6', 'O2 PRIMÄR': 'O2 PRIMARY', 'AUF': 'OPEN', 'CO2 WÄSCHER': 'CO2 SCRUBBER', 'EIN': 'ON',
  'VISIER': 'VISOR', 'ZU': 'SHUT', 'LEINE': 'TETHER', 'FREI': 'CLEAR', 'LAMPEN': 'LAMPS', 'PRÜF': 'TEST', 'RÜCKKEHR O2': 'RETURN AT O2', 'PUMPE': 'PUMP', 'LICHT': 'LIGHT', 'WARN': 'WARN', 'KALT  WARM': 'COLD  WARM', 'SUBLIMATOR  ·  NICHT ABDECKEN': 'SUBLIMATOR  ·  DO NOT COVER',
  'H2O      DATEN      O2': 'H2O       DATA       O2', 'LEBENSERHALTUNG  PLSS-4': 'LIFE SUPPORT  PLSS-4', '8 H  ·  PRIMÄR 21 MPa  ·  RESERVE 40 MIN': '8 H  ·  PRIMARY 21 MPa  ·  RESERVE 40 MIN', 'WARTUNG  4×  90°': 'SERVICE  4×  90°', 'ANZUG': 'SUIT', 'DRUCK': 'PRESS', '0,2': '0.2', '30 %': '30%',
  'HORCHER 3': 'LISTENER 3', 'SPEKTRAL  ·  AKUSTIK': 'SPECTRAL  ·  ACOUSTIC', 'HORCHER': 'LISTENER', 'BEREIT': 'READY' }
_t, _d = decals.text, ImageDraw.ImageDraw.text
def text(d, xy, t, f, fill, track=0, anchor='mm'):
    e = T.get(t, t); w = lambda s, g: d.textlength(s, font=g) + track * len(s); a, b = w(t, f), w(e, f); lim = a * 1.12 if len(t) > 6 else a * 1.6
    if b > lim: f = ImageFont.truetype(f.path, int(f.size * lim / b))
    _t(d, xy, e, f, fill, track, anchor)
def draw(s, xy, t, *a, **k): return _d(s, xy, T.get(t, t), *a, **k)
decals.text = text; ImageDraw.ImageDraw.text = draw
if __name__ == '__main__':
    import paint; paint.WORK = OUT_; op = paint.pickle.load; src = dict(hard='build.pkl', scan='build_scan.pkl'); cur = ['hard']; o_ = open
    paint.open = lambda f, m='r': o_(SRC + '/' + src[cur[0]], m); ao = np.load(SRC + '/ao_hard.npy')
    if ao.shape[0] != paint.SIZE: ao = np.asarray(Image.fromarray(ao.astype(np.float32)).resize((paint.SIZE,) * 2, Image.BILINEAR))
    paint.run('hard', ao); decals.display().save(OUT_ + '/suit_display.png'); print('suit', flush=True)
    import scanner; cur[0] = 'scan'; paint.SIZE = scanner.SZ; paint.run('scan', np.full((scanner.SZ,) * 2, .85, np.float32)); scanner.screen().save(OUT_ + '/scan_screen.png'); print('scanner')
