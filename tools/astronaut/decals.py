"""Own lettering / emblems (PIL, Barlow Condensed OFL). Everything invented, no real insignia."""
from PIL import Image, ImageDraw, ImageFont, ImageFilter
import numpy as np, math
from common import SCRATCH
FD = SCRATCH + '/fonts/'
def font(n, s): return ImageFont.truetype(FD + {'b': 'BarlowCondensed-Bold', 's': 'BarlowCondensed-SemiBold', 'm': 'BarlowCondensed-Medium', 'o': 'B612Mono-Bold', 'r': 'B612Mono-Regular'}[n] + '.ttf', s)
OR, NAVY, OFF, GREY, BLUE = (214, 92, 34), (38, 44, 54), (226, 222, 212), (98, 102, 106), (120, 156, 176)
def text(d, xy, t, f, fill, track=0, anchor='mm'):
    if not track: d.text(xy, t, font=f, fill=fill, anchor=anchor); return
    w = sum(d.textlength(c, font=f) + track for c in t) - track; x = xy[0] - (w / 2 if anchor[0] == 'm' else 0)
    for c in t: d.text((x, xy[1]), c, font=f, fill=fill, anchor='l' + anchor[1]); x += d.textlength(c, font=f) + track
def stitched(d, box, col, r=0, w=5, dash=16, gap=9):
    x0, y0, x1, y1 = box
    for (a, b) in (((x0, y0), (x1, y0)), ((x1, y0), (x1, y1)), ((x1, y1), (x0, y1)), ((x0, y1), (x0, y0))):
        L = math.dist(a, b); n = int(L / (dash + gap))
        for i in range(n): s, e = (i * (dash + gap) + gap / 2) / L, (i * (dash + gap) + gap / 2 + dash) / L; d.line([(a[0] + (b[0] - a[0]) * s, a[1] + (b[1] - a[1]) * s), (a[0] + (b[0] - a[0]) * e, a[1] + (b[1] - a[1]) * e)], fill=col, width=w)
def nametag():
    im = Image.new('RGB', (1024, 300), NAVY); d = ImageDraw.Draw(im); d.rectangle((0, 0, 1023, 299), outline=(58, 64, 74), width=14); stitched(d, (26, 26, 998, 274), (150, 154, 158))
    text(d, (512, 152), 'ARNDT', font('b', 230), OFF, 34); return im
def crewtag():
    im = Image.new('RGB', (900, 620), OFF); d = ImageDraw.Draw(im); d.rectangle((0, 0, 899, 619), outline=(170, 166, 158), width=12); stitched(d, (26, 26, 874, 594), (150, 146, 138))
    d.rectangle((60, 70, 840, 200), fill=OR); text(d, (450, 136), 'EV 1', font('b', 128), OFF, 14); text(d, (450, 300), 'KORMORAN', font('b', 150), NAVY, 12); text(d, (450, 440), 'BLUTGRUPPE 0+', font('s', 90), GREY, 6); text(d, (450, 535), 'DECOMP 29,6 kPa', font('m', 70), GREY, 4); return im
def mission():
    S = 1024; im = Image.new('RGB', (S, S), (208, 204, 194)); d = ImageDraw.Draw(im); c = S / 2
    d.ellipse((14, 14, S - 14, S - 14), fill=NAVY); d.ellipse((14, 14, S - 14, S - 14), outline=OR, width=34); d.ellipse((150, 150, S - 150, S - 150), fill=(24, 30, 42), outline=(150, 160, 166), width=6)
    # echo rings, outward from a small sun
    for k, r in enumerate((60, 118, 182, 252, 326)): d.arc((330 - r, 640 - r, 330 + r, 640 + r), -78, 18, fill=tuple(int(a * (1 - k * .13)) for a in BLUE), width=11)
    d.ellipse((300, 610, 360, 670), fill=OR)
    # diving cormorant
    body = [(702, 262), (668, 300), (640, 352), (610, 410), (560, 470), (505, 520), (470, 566), (452, 610), (446, 640), (470, 618), (505, 590), (560, 560), (618, 520), (662, 462), (690, 400), (704, 340), (724, 300), (762, 288), (724, 268)]
    d.polygon(body, fill=OFF); d.polygon([(612, 416), (520, 372), (420, 356), (330, 372), (430, 392), (500, 424), (560, 474)], fill=OFF); d.polygon([(650, 480), (690, 540), (704, 620), (690, 700), (664, 610), (622, 548), (600, 532)], fill=OFF)
    d.ellipse((706, 276, 716, 286), fill=NAVY)
    def ring(t, r, a0, f, fill, flip=False):
        w = [d.textlength(ch, font=f) + 12 for ch in t]; tot = sum(w); a = a0 - tot / 2 / r * (1 if not flip else -1)
        for ch, ww in zip(t, w):
            a += ww / 2 / r * (1 if not flip else -1); g = Image.new('L', (200, 200), 0); ImageDraw.Draw(g).text((100, 100), ch, font=f, fill=255, anchor='mm')
            g = g.rotate(-math.degrees(a) + (180 if flip else 0), resample=3); im.paste(Image.new('RGB', (200, 200), fill), (int(c + r * math.sin(a) - 100), int(c - r * math.cos(a) - 100)), g); a += ww / 2 / r * (1 if not flip else -1)
    ring('KORMORAN', 418, 0, font('b', 118), OFF); ring('ECHOLOT 2080', 418, math.pi, font('s', 88), BLUE, True)
    return im
def lab():
    im = Image.new('RGB', (900, 760), (44, 58, 72)); d = ImageDraw.Draw(im); d.rectangle((0, 0, 899, 759), outline=OR, width=26); stitched(d, (48, 48, 852, 712), (120, 126, 130))
    d.arc((250, 130, 650, 530), 200, 340, fill=OFF, width=22); d.arc((310, 200, 590, 480), 200, 340, fill=OFF, width=18); d.ellipse((424, 330, 476, 382), fill=OR); d.line((450, 382, 450, 470), fill=OFF, width=16); d.line((330, 478, 570, 478), fill=OFF, width=16)
    text(d, (450, 570), 'HORCHPOSTEN', font('b', 112), OFF, 8); text(d, (450, 660), 'DARMSTADT', font('s', 82), BLUE, 16); return im
def checklist():
    im = Image.new('RGB', (900, 760), (216, 212, 200)); d = ImageDraw.Draw(im); d.rectangle((0, 0, 899, 96), fill=OR); text(d, (40, 50), 'EVA 1  ·  AUSSTIEG', font('b', 78), OFF, 3, 'lm')
    for i, (a, b) in enumerate((('ANZUGDRUCK', '29,6'), ('O2 PRIMÄR', 'AUF'), ('CO2 WÄSCHER', 'EIN'), ('VISIER', 'ZU'), ('LEINE', 'FREI'), ('LAMPEN', 'PRÜF'), ('RÜCKKEHR O2', '30 %'))):
        y = 150 + i * 84; d.rectangle((40, y - 22, 84, y + 22), outline=NAVY, width=6); text(d, (110, y), a, font('s', 66), NAVY, 2, 'lm'); d.text((860, y), b, font=font('b', 66), fill=GREY, anchor='rm'); d.line((40, y + 42, 860, y + 42), fill=(180, 176, 166), width=3)
    d.line((60, 128, 78, 172), fill=(60, 80, 140), width=8); return im
def dcu():
    """front face 220 x 170 mm @ 8 px/mm; origin centre; labels are mirrored on purpose? kept readable for the crewmate, like the display"""
    W, H = 1760, 1360; im = Image.new('RGBA', (W, H), (0, 0, 0, 0)); d = ImageDraw.Draw(im); X = lambda x: (x + 110) * 8; Y = lambda y: (85 - y) * 8
    def t(x, y, s, sz=5.5, f='b', col=NAVY): text(d, (X(x), Y(y)), s, font(f, int(sz * 8 * 1.25)), col, 4)
    for i, s in enumerate(('PUMPE', 'FAN', 'O2', 'LICHT')): t(-50 + i * 21.5, -34.5, s, 5.0)
    t(46, 53.5, 'TEMP', 5.5); t(50, -36, 'WARN', 5.5, col=OR); t(46, 9.5, 'KALT  WARM', 4.3)
    for k in range(-5, 6): a = math.radians(k * 25); d.line((X(46 + 16.5 * math.sin(a)), Y(30 + 16.5 * math.cos(a)), X(46 + 19 * math.sin(a)), Y(30 + 19 * math.cos(a))), fill=NAVY + (255,), width=9)
    d.rounded_rectangle((X(-68), Y(54), X(21), Y(8)), 20, outline=NAVY + (255,), width=8)
    return im
def packback():
    """back of the pack, local x,y in mm, 440 x 780 @ 3 px/mm, viewed from behind"""
    W, H = 1320, 2340; im = Image.new('RGBA', (W, H), (0, 0, 0, 0)); d = ImageDraw.Draw(im); X = lambda x: (x + 220) * 3; Y = lambda y: (390 - y) * 3
    d.rectangle((X(-178), Y(268), X(178), Y(236)), fill=OR); d.rectangle((X(-178), Y(230), X(178), Y(222)), fill=NAVY)
    text(d, (X(0), Y(192)), 'KORMORAN', font('b', 150), NAVY, 22)
    text(d, (X(0), Y(120)), 'SUBLIMATOR  ·  NICHT ABDECKEN', font('s', 36), OR, 4); text(d, (X(0), Y(-262)), 'H2O      DATEN      O2', font('b', 46), NAVY, 4)
    text(d, (X(0), Y(62)), 'LEBENSERHALTUNG  PLSS-4', font('b', 44), GREY, 4); text(d, (X(0), Y(36)), '8 H  ·  PRIMÄR 21 MPa  ·  RESERVE 40 MIN', font('m', 30), GREY, 3)
    for sx in (-1, 1): d.polygon([(X(sx * 112), Y(-218)), (X(sx * 98), Y(-240)), (X(sx * 84), Y(-218))], fill=OR)
    text(d, (X(0), Y(-222)), 'WARTUNG  4×  90°', font('s', 32), GREY, 3); return im
def packside():
    """z,y mm 200 x 780 @ 3"""
    im = Image.new('RGBA', (600, 2340), (0, 0, 0, 0)); d = ImageDraw.Draw(im); d.rectangle((470, 366, 520, 2150), fill=OR); 
    v = Image.new('RGBA', (1100, 170), (0, 0, 0, 0)); text(ImageDraw.Draw(v), (550, 85), 'EV 1  ARNDT', font('b', 170), NAVY, 18); im.paste(v.rotate(90, expand=True), (90, 1080)); return im
def display():
    im = Image.new('RGB', (512, 256), (3, 6, 8)); d = ImageDraw.Draw(im); C = (237, 230, 214); B = (143, 183, 201); O = (255, 122, 51)
    d.text((14, 8), 'ANZUG', font=font('r', 26), fill=B); d.text((498, 8), 'EV1', font=font('r', 26), fill=B, anchor='ra'); d.line((14, 44, 498, 44), fill=(60, 74, 82), width=2)
    for i, (a, b, u) in enumerate((('O2', '97', '%'), ('DRUCK', '29,6', 'kPa'), ('CO2', '0,2', 'kPa'))):
        y = 78 + i * 46; d.text((14, y), a, font=font('r', 28), fill=B, anchor='lm'); d.text((286, y), b, font=font('o', 38), fill=C, anchor='rm'); d.text((298, y + 3), u, font=font('r', 22), fill=B, anchor='lm')
    d.rectangle((400, 60, 498, 190), outline=(60, 74, 82), width=2)
    pts = [(404 + i * 2, 128 - (44 * math.exp(-((i % 24 - 9) / 1.2) ** 2) - 16 * math.exp(-((i % 24 - 12) / 1.2) ** 2) + 9 * math.exp(-((i % 24 - 18) / 2.4) ** 2))) for i in range(46)]; d.line(pts, fill=O, width=3)
    d.rectangle((14, 214, 498, 238), outline=(60, 74, 82), width=2); d.rectangle((17, 217, 17 + int(478 * .93), 235), fill=O); return im
if __name__ == '__main__':
    from common import WORK
    for n, f in (('nametag', nametag), ('crewtag', crewtag), ('mission', mission), ('lab', lab), ('checklist', checklist), ('dcu', dcu), ('packback', packback), ('packside', packside), ('display', display)): f().save(f'{WORK}/decal_{n}.png')
