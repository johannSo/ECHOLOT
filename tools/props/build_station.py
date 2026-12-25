"""daedalus_station.glb + dipole_antenna.glb   (Blender: front = -Y, up = +Z, metres)"""
from hard import *
QUICK = '--quick' in sys.argv; REUSE = '--reuse' in sys.argv   # --reuse: keep the baked atlases, only regrade + export; --cabinet: with --reuse, still rebake the cabinet atlas
SIZE = 1024 if QUICK else 2048
s = reset(); r = np.random.RandomState(4)
K = (30, 29, 27, 255); O = (196, 84, 30, 255); W = (232, 226, 212, 255)
rows = dict(
 name=dict(rect=(0, 0, 1024, 190), text=[('DAEDALUS', 170, 20, -20, 'b', K)]),
 sub=dict(rect=(0, 196, 1024, 100), text=[('FERNSEITEN-OBSERVATORIUM  ·  NIEDERFREQUENZ-ARRAY', 44, 22, 2, 'b', K), ('5,9° S   179,4° O      BETRIEB 2068–', 30, 24, 54, 'm', K)]),
 recv=dict(rect=(0, 304, 500, 110), fill=(38, 37, 35, 255), text=[('EMPFÄNGER E-1', 66, 18, 2, 'b', W), ('10 kHz – 40 MHz', 26, 20, 74, 'm', W)]),
 core=dict(rect=(508, 304, 500, 110), fill=O, text=[('SPEICHERKERN', 64, 18, 2, 'b', W), ('ZIEHEN BEI GRÜN', 26, 20, 74, 'm', W)]),
 warn=dict(rect=(0, 424, 500, 180), fill=(214, 160, 40, 255), border=K, bw=6, text=[('VORSICHT', 64, 26, 8, 'b', K), ('RADIATOR 70 °C', 40, 26, 74, 'b', K), ('Abstand halten', 30, 26, 124, 'm', K)]),
 strip=dict(rect=(508, 424, 500, 40), fill=(222, 170, 48, 255), stripes=K),
 rtg=dict(rect=(508, 474, 500, 130), border=(150, 40, 25, 255), bw=6, fill=W, text=[('RADIOISOTOPE Pu-238', 44, 22, 8, 'b', (150, 40, 25, 255)), ('NICHT BERÜHREN  490 °C', 34, 22, 66, 'm', (150, 40, 25, 255))]),
 plate=dict(rect=(0, 614, 500, 250), fill=(176, 176, 172, 255), border=K, text=[('LNF-ARRAY  STATION 1', 40, 22, 14, 'b', K), ('Typ      EK-4/28', 26, 22, 70, 'm', K), ('Serie    0007', 26, 22, 104, 'm', K), ('Masse    1640 kg', 26, 22, 138, 'm', K), ('Bordnetz 28 V=', 26, 22, 172, 'm', K), ('Wartung  2077-03', 26, 22, 206, 'm', K)]),
 instr=dict(rect=(508, 614, 500, 250), fill=(224, 220, 206, 255), border=K, text=[('KERNWECHSEL', 46, 22, 10, 'b', K), ('1 Klappe 110° öffnen', 26, 22, 70, 'm', K), ('2 Anzeige GRÜN abwarten', 26, 22, 106, 'm', K), ('3 Griff drehen, Kern ziehen', 26, 22, 142, 'm', K), ('4 Klappe schließen', 26, 22, 178, 'm', K)]),
 corel=dict(rect=(0, 874, 330, 146), fill=(30, 30, 31, 255), text=[('KERN 03', 62, 16, 2, 'b', W), ('4,1 PB   -180…+90 °C', 20, 18, 74, 'm', W), ('EIGENTUM LNF-ARRAY', 20, 18, 104, 'm', W)]),
 mods=dict(rect=(340, 874, 330, 146), fill=(52, 54, 56, 255), text=[('KORRELATOR', 44, 14, 2, 'b', W), ('A1  A2  B1  B2', 24, 14, 58, 'm', W), ('TAKT  PLL  TEMP', 24, 14, 98, 'm', W)]),
 num=dict(rect=(680, 874, 160, 146), text=[('01', 130, 10, -10, 'b', K)]), hv=dict(rect=(850, 874, 160, 146), fill=(214, 160, 40, 255), border=K, bw=5, text=[('28 V', 62, 24, 10, 'b', K), ('GLEICHSTR.', 26, 16, 92, 'b', K)]))
LB = TMP + '/daedalus_labels.png'; U = label_sheet(LB, rows)
white = white_paint(); whitec = white_paint('whitec', (.62, .605, .57), top=.35, amt=.25); whitep = white_paint('whitep', (.60, .585, .55), top=.35, amt=.25, wear=.0035, bevel=.003)
alu = metal('alu'); alud = metal('alud', (.30, .30, .31), .5, .7); gold = mli('gold', scale=5.5, bump=.03); goldsm = mli('goldsm', scale=12, bump=.012); silver = mli('silver', (.62, .61, .59), .3, .7, scale=4.5, bump=.03); beta = mli('beta', (.60, .585, .54), .85, 0.0, scale=2.2, bump=.014)
black = plain('black', (.028, .028, .030), .55, dust=True, amt=.45); rub = plain('rub', (.05, .05, .05), .8, dust=True); kapt = plain('kapt', (.42, .17, .05), .38, .1, dust=True, amt=.45, top=.35, z1=-.1); copper = plain('copper', (.45, .22, .12), .4, .6, dust=True, amt=.35)
sol = solar(); rad = osr(); lab = labelmat('lab', LB); labw = labelmat('labw', LB, base=(.60, .585, .545), fade=.18); inner = plain('inner', (.055, .056, .058), .5, .2, bevel=.003); rack = plain('rack', (.20, .205, .21), .45, .5); labi = labelmat('labi', LB, dust=False, fade=.05, base=(.2, .2, .2)); goldc = plain('goldc', (.72, .48, .18), .25, .9); red = plain('red', (.42, .055, .03), .5, dust=True, amt=.3)
wire = plain('wire', (.55, .53, .48), .6, dust=True)
S = []; C = []; add = S.append
X, Y, Z0, Z1 = 2.0, 1.5, .70, 3.20
# ---- structure
for x in (-X, X):
    for y in (-Y, Y): add(box('post', (.1, .1, Z1 - Z0), (x, y, (Z0 + Z1) / 2), alu, bevel=.008))
    for z in (Z0, Z1): add(box('bx', (.09, 2 * Y, .09), (x, 0, z), alu, bevel=.008))
for y in (-Y, Y):
    for z in (Z0, Z1): add(box('by', (2 * X, .09, .09), (0, y, z), alu, bevel=.008))
for x in (-X, X):
    for y in (-Y, Y):
        for z in (Z0, Z1): add(box('cc', (.15, .15, .15), (x, y, z), alud, bevel=.02))
add(box('core', (2 * X - .12, 2 * Y - .12, Z1 - Z0 - .1), (0, 0, (Z0 + Z1) / 2), silver))
# front face: three bays, white honeycomb panels with visible thickness and fasteners
def panel(x0, x1, z0, z1, m=white, y=-Y, t=.035, bz=8):
    add(box('pan', (x1 - x0, t, z1 - z0), ((x0 + x1) / 2, y - math.copysign(t / 2, -y) + (0 if y < 0 else 0), (z0 + z1) / 2), m, bevel=.006))
    yy = y - t if y < 0 else y + t; d = (0, -1, 0) if y < 0 else (0, 1, 0)
    pts = [p for z in (z0 + .035, z1 - .035) for p in rail((x0 + .02, yy, z), (x1 - .02, yy, z), max(3, int((x1 - x0) * 6)))] + [p for x in (x0 + .035, x1 - .035) for p in rail((x, yy, z0 + .06), (x, yy, z1 - .06), bz)]
    add(bolts('bo', pts, d, .009, alud))
panel(-1.93, -.62, 1.92, 3.12); panel(-1.93, -.62, .80, 1.90); panel(-.60, .60, 1.96, 3.12); panel(.62, 1.93, 2.32, 3.12, white, bz=5)
add(foil('fg', [(.62, -Y - .02, .80), (1.93, -Y - .02, .80), (1.93, -Y - .02, 2.30), (.62, -Y - .02, 2.30)], 44, 50, gold, amp=.030, freq=4.2, seed=2, pillow=4, bulge=.03)); add(foil('fl', [(-.60, -Y - .015, .80), (.60, -Y - .015, .80), (.60, -Y - .015, 1.94), (-.60, -Y - .015, 1.94)], 24, 24, gold, amp=.016, freq=5, seed=6))
for z in (1.18, 1.62, 2.02): add(box('strap', (1.33, .006, .035), (1.275, -Y - .075, z), wire, bevel=.002))
add(decal('d1', U['name'], 1.14, 1.14 * 190 / 1024, (-1.275, -Y - .0375, 2.72), FACE['-y'], labw)); add(decal('d2', U['sub'], 1.14, 1.14 * 100 / 1024, (-1.275, -Y - .0375, 2.52), FACE['-y'], labw)); add(decal('d3', U['plate'], .30, .15, (-1.70, -Y - .0375, 1.72), FACE['-y'], lab)); add(decal('d4', U['num'], .22, .2, (1.72, -Y - .0375, 2.98), FACE['-y'], labw)); add(decal('d5', U['hv'], .15, .137, (-1.70, -Y - .0375, 1.02), FACE['-y'], lab))
# grab rails, connector panel, louvre vent, cable gland
def grab(a, b, d, off=.07):
    a, b, d = Vector(a), Vector(b), Vector(d); e = (b - a).normalized() * .04; add(tube('gr', [a, a + d * off * .7, a + d * off + e, b + d * off - e, b + d * off * .7, b], .012, alu, n=8, sub=2))
    for p in (a, b): add(cyl('gf', p, p + d * .012, .026, alud, n=10))
grab((-.75, -Y - .035, .95), (-.75, -Y - .035, 1.75), (0, -1, 0)); grab((-1.8, -Y - .035, 2.30), (-1.0, -Y - .035, 2.30), (0, -1, 0)); grab((.80, -Y - .035, 2.42), (1.6, -Y - .035, 2.42), (0, -1, 0))
add(box('cp', (.62, .05, .36), (-1.18, -Y - .055, 1.15), alud, bevel=.006))
for i in range(8):
    x = -1.42 + (i % 4) * .16; z = 1.23 - (i // 4) * .17; add(lathe('cn', [(0, 0), (.040, 0), (.040, .03), (.032, .03), (.032, .055), (.0, .055)], 12, goldc if i % 3 else black, loc=(x, -Y - .08, z), axis=(0, -1, 0)))
for i in range(7): add(box('lv', (.46, .05, .012), (.02, -Y - .045, 2.92 - i * .045), white, rot=(-.7, 0, 0)))
add(box('lvb', (.52, .02, .36), (.02, -Y - .036, 2.79), black))
# left side: large gold blanket with seams, right side: radiator; back: silver blanket + boxes
for j in range(2):
    y0 = -1.44 + j * 1.45; add(foil('fL', [(-X - .02, y0 + 1.42, .80), (-X - .02, y0, .80), (-X - .02, y0, 3.10), (-X - .02, y0 + 1.42, 3.10)], 42, 60, gold, amp=.036, freq=3.4, seed=10 + j, pillow=4, bulge=.035))
for z in (1.35, 1.95, 2.55): add(box('strapL', (.006, 2.9, .03), (-X - .085, 0, z), wire))
add(box('radp', (.05, 2.72, 2.1), (X + .035, 0, 2.02), alu, bevel=.006)); add(mesh('rads', [(X + .062, -1.32, 1.02), (X + .062, 1.32, 1.02), (X + .062, 1.32, 3.02), (X + .062, -1.32, 3.02)], [(0, 1, 2, 3)], rad, uv=[(0, 0), (33, 0), (33, 25), (0, 25)]))
for y in (-.88, -.44, 0, .44, .88): add(box('hp', (.012, .03, 2.0), (X + .064, y, 2.02), alud, bevel=.003))
add(decal('d6', U['warn'], .40, .144, (X + .054, 1.1, .92), FACE['+x'], lab)); add(decal('d6b', U['strip'], 2.4, .06, (X + .064, 0, 1.0), FACE['+x'], lab))
for j in range(2):
    x0 = X - .06 - j * 1.95; add(foil('fB', [(x0, Y + .02, .80), (x0 - 1.92, Y + .02, .80), (x0 - 1.92, Y + .02, 3.10), (x0, Y + .02, 3.10)], 48, 50, silver, amp=.040, freq=3.0, seed=20 + j, pillow=3, bulge=.03))
add(box('eb1', (.9, .32, .7), (.9, Y + .18, 1.45), white, bevel=.015)); add(box('eb2', (.5, .26, .5), (-.1, Y + .15, 1.35), black, bevel=.012)); add(foil('fe', [(-.55, Y + .06, 1.0), (-1.45, Y + .06, 1.0), (-1.45, Y + .30, 1.9), (-.55, Y + .30, 1.9)], 10, 10, goldsm, amp=.02, seed=31)); add(box('eb3', (.9, .3, .9), (-1.0, Y + .14, 1.4), goldsm, bevel=.03))
for i in range(5): add(tube('cb%d' % i, [(.5 + i * .09, Y + .34, 1.25), (.5 + i * .09, Y + .44, 1.05), (.5 + i * .07, Y + .22, .74 + .02 * i), (.4 + i * .06, Y + .10, .45), (.35 + i * .06, Y + .30, .06), (.3 + i * .1, Y + .8, .03)], .014, kapt if i % 2 else rub, n=6, sub=4))
# roof
add(box('roof', (2 * X - .1, 2 * Y - .1, .05), (0, 0, Z1 + .04), whitec, bevel=.01)); add(bolts('rb', rail((-1.9, -1.4, Z1 + .065), (1.9, -1.4, Z1 + .065), 16) + rail((-1.9, 1.4, Z1 + .065), (1.9, 1.4, Z1 + .065), 16), (0, 0, 1), .011, alud))
zR = Z1 + .065
# HGA dish on azimuth/elevation gimbal, aimed at the L2 relay
dp = Vector((1.15, .55, zR + .78)); dd = Vector((.35, .45, .83)).normalized(); Rm = frame(dd); add(cyl('gb', (1.15, .55, zR), (1.15, .55, zR + .30), .10, alu, n=16)); add(cyl('gb2', (1.15, .55, zR + .30), (1.15, .55, zR + .42), .13, alud, n=16)); add(box('gy', (.34, .07, .30), (1.15, .55, zR + .56), alu, bevel=.01)); add(cyl('gax', (.95, .55, zR + .68), (1.35, .55, zR + .68), .045, alud, n=12))
par = [(x, x * x / (4 * .32)) for x in np.linspace(0, .62, 9)]; add(lathe('dish', par + [(.632, .305), (.628, .29)] + [(x, x * x / (4 * .32) - .014) for x in np.linspace(.61, .0, 6)], 40, whitec, loc=dp, axis=dd))
for a in range(3): q = a * 2.094; p = dp + Rm @ Vector((.45 * math.cos(q), .45 * math.sin(q), .16)); add(cyl('ds', p, dp + dd * .34, .008, whitec, n=6))
add(lathe('feed', [(0, 0), (.05, 0), (.05, .09), (.03, .12), (0, .12)], 14, alud, loc=dp + dd * .30, axis=dd)); add(cyl('dback', dp - dd * .10, dp - dd * .01, .09, alud, n=14, r2=.15))
# UHF quad helix, two whips, star trackers, camera mast, retroreflector tray, sun sensor, handling eyes
add(cyl('uh', (-1.5, .9, zR), (-1.5, .9, zR + .06), .13, alu, n=18)); add(tube('uhx', [(-1.5 + .07 * math.cos(a), .9 + .07 * math.sin(a), zR + .06 + .035 * a) for a in np.linspace(0, 18, 70)], .006, goldc, n=5)); add(cyl('uhm', (-1.5, .9, zR), (-1.5, .9, zR + .72), .018, whitec, n=8))
for x, y, h in ((1.8, -1.25, 1.5), (-1.8, -1.2, 1.2)): add(cyl('whb', (x, y, zR), (x, y, zR + .14), .03, black, n=10)); add(cyl('wh', (x, y, zR + .1), (x, y, zR + h), .007, alu, n=6, r2=.004))
for y in (-.2, .18):
    d = Vector((-.55, .15 if y > 0 else -.15, .82)).normalized(); p = Vector((-1.55, y, zR + .16)); add(box('stb', (.2, .2, .22), (-1.55, y, zR + .10), goldsm, bevel=.01)); add(lathe('st', [(0, .02), (.05, .02), (.05, 0), (.075, 0), (.10, .30), (.092, .30), (.055, .05), (0, .05)], 18, black, loc=p, axis=d))
add(box('cmb', (.16, .16, .05), (-.55, -1.15, zR + .025), alu, bevel=.006)); add(cyl('cm', (-.55, -1.15, zR), (-.55, -1.15, zR + .95), .028, alu, n=10)); add(box('cmh', (.40, .10, .09), (-.55, -1.15, zR + 1.0), whitec, bevel=.012))
for x in (-.70, -.40): add(box('cam', (.09, .17, .10), (x, -1.19, zR + 1.0), whitec, bevel=.008)); add(lathe('cl', [(0, .0), (.024, .0), (.034, .05), (.030, .05), (.022, .01), (0, .01)], 14, black, loc=(x, -1.275, zR + 1.0), axis=(0, -1, 0)))
add(tube('cmc', [(-.53, -1.12, zR + .95), (-.50, -1.10, zR + .6), (-.52, -1.11, zR + .3), (-.45, -1.0, zR + .03), (-.2, -.6, zR + .02), (0, .1, zR + .02), (.4, .5, zR + .02)], .009, kapt, n=5, sub=4))
add(box('lrt', (.42, .42, .05), (.25, -.95, zR + .09), alu, rot=(.12, 0, .3), bevel=.006))
for i in range(5):
    for j in range(5): a, b = (i - 2) * .075, (j - 2) * .075; q = Euler((.12, 0, .3)).to_matrix() @ Vector((a, b, .026)) + Vector((.25, -.95, zR + .09)); add(lathe('lr', [(.028, 0), (.028, .006), (.022, .006), (0, -.0)], 8, goldc if (i + j) % 7 else black, loc=q, axis=(Euler((.12, 0, .3)).to_matrix() @ Vector((0, 0, 1)))))
for i in range(3): add(box('rbx%d' % i, (.34, .26, .16 + .05 * i), (-.4 + i * .40, 1.0, zR + .1), (white, black, goldsm)[i], bevel=.01))
for x in (-1.85, 1.85):
    for y in (-1.38, 1.38): add(tube('eye', [(x - .05, y, zR), (x - .05, y, zR + .09), (x, y, zR + .13), (x + .05, y, zR + .09), (x + .05, y, zR)], .012, red, n=6, sub=3))
# underside: tanks + two descent nozzles (cargo lander heritage), legs
for x in (-.75, .75):
    add(lathe('tank', [(.40 * math.cos(a), .40 * math.sin(a) * .8) for a in np.linspace(-1.57, 1.57, 9)], 20, goldsm, loc=(x, .45, Z0 - .12))); add(lathe('noz', [(.05, .02), (.06, -.05), (.10, -.14), (.17, -.30), (.162, -.30), (.09, -.13), (.0, -.05)], 20, alud, loc=(x, -.55, Z0 - .02)))
for sx in (-1, 1):
    for sy in (-1, 1):
        hip = Vector((sx * X, sy * Y, Z0 + .55)); foot = Vector((sx * 2.75, sy * 2.2, .10)); k = hip.lerp(foot, .48)
        add(cyl('leg1', hip, k, .060, whitec, n=14)); add(cyl('leg1c', k - (foot - hip).normalized() * .05, k + (foot - hip).normalized() * .03, .072, alud, n=14)); add(cyl('leg2', k, foot, .042, alu, n=12)); add(foil_wrap(hip, k, .064, goldsm) if False else cyl('legw', hip.lerp(k, .15), hip.lerp(k, .85), .068, goldsm, n=14))
        for q in ((sx * X, sy * (Y - 1.0), Z0), (sx * (X - 1.1), sy * Y, Z0)): add(cyl('leg3', q, k.lerp(foot, .35), .024, alu, n=8)); add(cyl('lj', Vector(q) - Vector((0, 0, .05)), Vector(q) + Vector((0, 0, .05)), .045, alud, n=10))
        add(lathe('pad', [(0, .115), (.07, .115), (.09, .075), (.27, .045), (.33, .07), (.345, .07), (.30, .005), (0, -.02)], 26, alu, loc=(foot.x, foot.y, 0))); add(lathe('ball', [(0, .16), (.05, .145), (.06, .11), (.05, .08)], 12, alud, loc=(foot.x, foot.y, 0)))
# solar wing on single-axis tracker, left
T = .62; Rs = Euler((T, 0, 0)).to_matrix(); base = Vector((-X, .35, 2.95))
add(cyl('sb', base, base + Vector((-.32, 0, 0)), .07, alud, n=14)); add(cyl('sb2', base + Vector((-.3, 0, 0)), base + Vector((-.55, 0, 0)), .045, alu, n=12)); hub = base + Vector((-.55, 0, 0))
for sy in (-.75, .75): add(cyl('yk', hub, hub + Rs @ Vector((-.45, sy, 0)), .018, alu, n=8))
for i in range(2):
    c = hub + Vector((-.45 - .80 - i * 1.64, 0, 0)); q = lambda x, y, z: c + Rs @ Vector((x, y, z)); a, b = .79, 1.15
    add(box('sp%d' % i, (2 * a, 2 * b, .026), tuple(c), whitec, rot=(T, 0, 0), bevel=.003)); add(mesh('sc%d' % i, [q(-a + .02, -b + .02, .0145), q(a - .02, -b + .02, .0145), q(a - .02, b - .02, .0145), q(-a + .02, b - .02, .0145)], [(0, 1, 2, 3)], sol, uv=[(0, 0), (1, 0), (1, 1), (0, 1)]))
    for y in (-.7, 0, .7): add(box('sr', (2 * a, .035, .035), tuple(q(0, y, -.03)), alu, rot=(T, 0, 0)))
    if i == 0:
        for y in (-.8, .8): add(cyl('hg', q(-a - .06, y, 0), q(-a + .02, y, 0), .022, alud, n=8))
add(tube('sw', [base + Vector((-.05, -.05, -.04)), hub + Vector((.1, -.08, -.16)), hub + Rs @ Vector((-.3, -.1, -.10)), hub + Rs @ Vector((-.9, -.1, -.07)), hub + Rs @ Vector((-2.4, -.1, -.07))], .011, kapt, n=6, sub=4))
# receiving mast: triangular lattice, guys, crossed inverted-V dipoles + preamp
mb = Vector((4.7, 2.1, 0)); H = 6.4; tri = [Vector((.16 * math.cos(a), .16 * math.sin(a), 0)) for a in (0.5, 2.594, 4.689)]
for t in tri: add(cyl('ml', mb + t + Vector((0, 0, .1)), mb + t + Vector((0, 0, H)), .013, alu, n=6))
nb = 15
for i in range(nb):
    z0 = .15 + i * (H - .2) / nb; z1 = z0 + (H - .2) / nb
    for k in range(3): add(cyl('md', mb + tri[k] + Vector((0, 0, z0)), mb + tri[(k + 1) % 3] + Vector((0, 0, z1)), .006, alu, n=4, cap=False)); add(cyl('mh', mb + tri[k] + Vector((0, 0, z0)), mb + tri[(k + 1) % 3] + Vector((0, 0, z0)), .006, alu, n=4, cap=False))
for k in range(3): a = .5 + k * 2.094; f = mb + Vector((.85 * math.cos(a), .85 * math.sin(a), .03)); add(cyl('mt', f, mb + tri[k] + Vector((0, 0, .75)), .017, alu, n=8)); add(lathe('mp', [(0, .05), (.03, .05), (.05, .02), (.15, .012), (.16, -.01), (0, -.03)], 16, alud, loc=(f.x, f.y, 0)))
for k in range(3): a = 1.55 + k * 2.094; e = mb + Vector((3.0 * math.cos(a), 3.0 * math.sin(a), 0)); add(cyl('guy', mb + Vector((0, 0, H * .78)), e, .0035, wire, n=4, cap=False)); add(cyl('stk', e + Vector((0, 0, -.1)), e + Vector((.05 * math.cos(a), .05 * math.sin(a), .22)), .014, red, n=7))
top = mb + Vector((0, 0, H)); add(box('pre', (.30, .30, .22), tuple(top + Vector((0, 0, .08))), goldsm, bevel=.02)); add(lathe('pc', [(0, .14), (.12, .10), (.20, .0), (.19, -.01), (0, .0)], 18, whitec, loc=top + Vector((0, 0, .19))))
for k in range(4): a = .785 + k * math.pi / 2; d = Vector((math.cos(a) * .86, math.sin(a) * .86, -.36)).normalized(); p0 = top + Vector((0, 0, .12)) + d * .14; add(cyl('dpb', p0, p0 + d * .20, .028, black, n=10)); add(cyl('dp', p0 + d * .15, p0 + d * 2.7, .0125, copper if False else alu, n=7, r2=.009)); add(cyl('dpe', p0 + d * 2.7, p0 + d * 2.74, .018, red, n=7)); add(cyl('dpg', p0 + d * 1.5, mb + Vector((0, 0, H - 1.7)), .0025, wire, n=3, cap=False))
# RTG, dug in at a distance, fins + frame
rb = Vector((-3.4, 4.6, 0)); add(box('rf', (.9, .9, .05), tuple(rb + Vector((0, 0, .16))), alu, bevel=.008))
for x in (-.4, .4):
    for y in (-.4, .4): add(cyl('rl', rb + Vector((x, y, .16)), rb + Vector((x * 1.25, y * 1.25, 0)), .02, alu, n=8)); add(lathe('rfp', [(0, .03), (.09, .012), (.09, -.02), (0, -.03)], 12, alud, loc=tuple(rb + Vector((x * 1.25, y * 1.25, 0)))))
add(lathe('rc', [(0, 0), (.17, 0), (.19, .03), (.19, .60), (.16, .66), (.05, .68), (0, .68)], 28, black, loc=tuple(rb + Vector((0, 0, .19)))))
for k in range(8): a = k * math.pi / 4 + .2; add(box('rfin', (.24, .012, .54), tuple(rb + Vector((math.cos(a) * .30, math.sin(a) * .30, .52))), whitec, rot=(0, 0, a), bevel=.003))
add(decal('d7', U['rtg'], .40, .104, tuple(rb + Vector((0, -.4615, .163))), FACE['-y'], lab)) if False else add(box('rtgp', (.42, .012, .12), tuple(rb + Vector((0, -.47, .24))), alu)); add(decal('d7', U['rtg'], .40, .104, tuple(rb + Vector((0, -.478, .24))), FACE['-y'], lab))
# ---- cables on the ground (own node so the engine can drape it)
CB = []
def ground_cable(pts, w=.05, flat=True, m=None, seed=0):
    P = [Vector((p[0], p[1], 0)) for p in pts]; Q = []
    for i in range(len(P) - 1):
        a, b, c, d = P[max(i - 1, 0)], P[i], P[i + 1], P[min(i + 2, len(P) - 1)]; n = max(4, int((c - b).length / .22))
        for k in range(n): t = k / n; Q.append(.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    Q.append(P[-1]); q = np.array(Q); wob = fbm(q * 1.1 + seed * 3, 3) * .28; lift = np.maximum(0, fbm(q * 2.1 + seed * 7, 3)) * .07 + .008
    q[:, 0] += wob; q[:, 1] += np.roll(wob, 9); q[:, 2] = lift
    if not flat: CB.append(tube('gc', q, w, m or rub, n=6)); return
    t = np.gradient(q, axis=0); t[:, 2] = 0; t /= np.linalg.norm(t, axis=1, keepdims=True); n = np.stack([-t[:, 1], t[:, 0], 0 * t[:, 0]], 1); tw = fbm(q * 1.7 + seed * 5, 2) * .55; n = n * np.cos(tw)[:, None] + np.array([0, 0, 1]) * np.sin(tw)[:, None]; L = q - n * w / 2; Rr = q + n * w / 2; L[:, 2] = np.maximum(L[:, 2], .004); Rr[:, 2] = np.maximum(Rr[:, 2], .004); h = np.array([0, 0, .005])
    v = np.concatenate([L, Rr, Rr + h, L + h]); N = len(q); f = []
    for i in range(N - 1):
        for a in range(4): b = (a + 1) % 4; f.append((a * N + i, b * N + i, b * N + i + 1, a * N + i + 1))
    CB.append(mesh('gc', v, f, m or kapt))
B0 = (.45, Y + .75)
ground_cable([B0, (1.4, 2.7), (3.0, 2.2), (4.5, 2.2)], seed=1); ground_cable([(.55, Y + .8), (1.7, 3.1), (3.2, 2.6), (4.6, 2.3)], .016, False, seed=2); ground_cable([(.35, Y + .8), (-1.0, 3.4), (-2.3, 4.1), (-3.3, 4.4)], .02, False, seed=3)
ground_cable([(.4, Y + .85), (.2, 4.5), (1.1, 7.5), (.6, 11), (1.0, 15)], seed=4); ground_cable([(.6, Y + .85), (3.0, 4.6), (6.6, 6.6), (10.5, 7.2), (14, 9)], seed=5); ground_cable([(.3, Y + .85), (-1.8, 6.0), (-5.0, 8.0), (-9, 9.0), (-13, 11.5)], seed=6)
# ---- receiver cabinet (own atlas): shell, interior, door, core
cy0 = -Y - .02; D = .36; CX, CZ = 0.0, 1.36; w, h = .92, .96; add = C.append; yf = cy0 - D
for sx in (-1, 1): add(box('cs', (.03, D, h), (CX + sx * (w / 2 - .015), cy0 - D / 2, CZ), whitec, bevel=.005))
for sz in (-1, 1): add(box('ct', (w, D, .03), (CX, cy0 - D / 2, CZ + sz * (h / 2 - .015)), whitec, bevel=.005))
add(box('cback', (w - .04, .02, h - .04), (CX, cy0 - .02, CZ), inner))
for sx in (-1, 1): add(box('lip', (.022, .012, h - .05), (CX + sx * (w / 2 - .042), yf + .015, CZ), rub))
for sz in (-1, 1): add(box('lip2', (w - .06, .012, .022), (CX, yf + .015, CZ + sz * (h / 2 - .042)), rub))
add(box('hood', (w + .10, .14, .018), (CX, yf + .03, CZ + h / 2 + .012), whitec, rot=(.12, 0, 0), bevel=.004)); add(decal('lr', U['recv'], .40, .088, (CX - .22, yf - .0455, CZ + h / 2 + .06) if False else (CX + w / 2 + .002, cy0 - D / 2, CZ + .36), FACE['+x'], lab))
# rack: left column of modules, right column core bay
for i, (hh, m) in enumerate(((.20, rack), (.13, black), (.20, rack), (.13, alud), (.16, rack))):
    z = CZ + .42 - sum((.20, .13, .20, .13, .16)[:i]) - i * .012 - hh / 2; x = CX - .20; add(box('mod', (.42, .20, hh), (x, cy0 - .12, z), m, bevel=.004)); yq = cy0 - .222
    for sx in (-1, 1): add(tube('mh', [(x + sx * .185, yq, z - hh * .28), (x + sx * .185, yq - .035, z - hh * .28), (x + sx * .185, yq - .035, z + hh * .28), (x + sx * .185, yq, z + hh * .28)], .006, alu, n=6)); add(bolts('mb', [(x + sx * .20, yq, z + s2 * (hh / 2 - .015)) for s2 in (-1, 1)], (0, -1, 0), .006, alud))
    if i in (0, 2): add(decal('ml', U['mods'], .20, .0885, (x - .05, yq - .001, z + .03), FACE['-y'], labi)); [add(lathe('lk', [(0, 0), (.007, 0), (.007, .008), (0, .010)], 8, goldc, loc=(x - .13 + k * .035, yq, z - .06), axis=(0, -1, 0))) for k in range(7)]
    if i in (1, 3): [add(lathe('sma', [(0, 0), (.016, 0), (.016, .012), (.010, .012), (.010, .035), (0, .035)], 10, goldc, loc=(x - .13 + k * .065, yq, z), axis=(0, -1, 0))) for k in range(5)]; [add(tube('smac', [(x - .13 + k * .065, yq - .035, z), (x - .13 + k * .065, yq - .075, z - .02), (x - .12 + k * .05, yq - .06, z - .11), (x - .08 + k * .03, yq - .03, z - .17)], .006, (kapt, rub, copper)[k % 3], n=6, sub=4)) for k in range(5)]
    if i == 4: [add(cyl('fan', (x - .1 + k * .2, yq + .002, z), (x - .1 + k * .2, yq - .006, z), .055, black, n=20)) for k in range(2)]
bx, bz = CX + .245, CZ + .06; add(box('bayl', (.30, .02, .50), (bx, cy0 - .05, bz), rack, bevel=.004))
for sx in (-1, 1): add(box('gr', (.018, .24, .36), (bx + sx * .118, cy0 - .15, bz), alu, bevel=.004)); 
for sz in (-1, 1): add(box('gt', (.254, .24, .018), (bx, cy0 - .15, bz + sz * .182), alu, bevel=.004))
add(decal('cl', U['core'], .22, .0484, (bx, cy0 - .2715, bz + .225), FACE['-y'], labi)); add(box('clb', (.236, .01, .06), (bx, cy0 - .265, bz + .225), black)); add(box('ctl', (.254, .17, .13), (bx, cy0 - .12, bz - .30), rack, bevel=.006)); add(lathe('knob', [(0, 0), (.026, 0), (.024, .022), (.0, .024)], 16, black, loc=(bx - .07, cy0 - .205, bz - .30), axis=(0, -1, 0))); add(lathe('knob2', [(0, 0), (.012, 0), (.010, .03), (.0, .032)], 10, red, loc=(bx + .0, cy0 - .205, bz - .30), axis=(0, -1, 0)))
for k in range(4): add(tube('int', [(CX - .4 + k * .2, cy0 - .04, CZ - .46), (CX - .3 + k * .18, cy0 - .24 - .02 * k, CZ - .43), (CX + .0 + k * .1, cy0 - .26, CZ - .41), (bx, cy0 - .10, bz - .35)], .009, (kapt, rub)[k % 2], n=6, sub=5))
# door
door = []; hx = CX - w / 2 + .01; add = door.append; yd = yf - .02
add(box('dp', (w - .01, .035, h - .01), (CX, yd - .005, CZ), whitec, bevel=.012, seg=2)); add(box('dst', (w - .16, .014, h - .16), (CX, yd - .028, CZ), whitep, bevel=.005, seg=2)); add(box('dins', (w - .14, .03, h - .14), (CX, yd + .025, CZ), goldsm, bevel=.012)); add(decal('di', U['instr'], .40, .20, (CX + .10, yd + .0415, CZ + .16), FACE['+y'], labi)); add(decal('dl', U['recv'], .52, .1144, (CX - .10, yd - .0365, CZ + .25), FACE['-y'], lab)); add(decal('dl2', U['strip'], .74, .03, (CX, yd - .0365, CZ - .36), FACE['-y'], lab)); add(decal('dl3', U['hv'], .12, .11, (CX + .28, yd - .0365, CZ + .25), FACE['-y'], lab))
for z in (-.30, 0, .30): add(cyl('hin', (hx - .012, yd + .0, CZ + z - .05), (hx - .012, yd + .0, CZ + z + .05), .014, alud, n=10))
add(tube('dh', [(CX + .34, yd - .03, CZ - .13), (CX + .34, yd - .075, CZ - .11), (CX + .34, yd - .085, CZ), (CX + .34, yd - .075, CZ + .11), (CX + .34, yd - .03, CZ + .13)], .013, red, n=8, sub=4))
for z in (-.26, .30): add(box('lat', (.05, .03, .09), (CX + .415, yd - .035, CZ + z), alud, bevel=.006))
add(bolts('db', rail((CX - .40, yd - .023, CZ + .445), (CX + .40, yd - .023, CZ + .445), 9) + rail((CX - .40, yd - .023, CZ - .445), (CX + .40, yd - .023, CZ - .445), 9), (0, -1, 0), .008, alud))
# storage core
cor = []; add = cor.append; cc = Vector((bx, cy0 - .19, bz)); add(box('kb', (.212, .22, .336), tuple(cc), black, bevel=.012, seg=2))
for i in range(9): add(box('kf', (.218, .008, .30), tuple(cc + Vector((0, .09 - i * .018, 0))), alud, bevel=.002))
add(box('kfr', (.224, .014, .348), tuple(cc + Vector((0, -.112, 0))), alu, bevel=.006)); add(decal('kl', U['corel'], .165, .073, tuple(cc + Vector((0, -.1205, -.115))), FACE['-y'], labi)); add(tube('kh', [cc + Vector((-.065, -.118, .125)), cc + Vector((-.065, -.165, .122)), cc + Vector((.065, -.165, .122)), cc + Vector((.065, -.118, .125))], .010, red, n=8)); add(box('kw', (.13, .006, .048), tuple(cc + Vector((0, -.120, .018))), inner, bevel=.002)); add(bolts('ks', [cc + Vector((x, -.119, z)) for x in (-.098, .098) for z in (-.16, 0, .16)], (0, -1, 0), .007, goldc))
glow = [box('g', (.0095, .004, .034), tuple(cc + Vector((-.054 + i * .012, -.1245, .018))), None) for i in range(10)]
led = [lathe('l', [(0, 0), (.010, 0), (.010, .008), (.006, .012), (0, .013)], 12, None, loc=(bx + .07, cy0 - .205, bz - .275), axis=(0, -1, 0)), lathe('l2', [(0, 0), (.010, 0), (.010, .008), (.006, .012), (0, .013)], 12, None, loc=(CX - w / 2 + .07, yd - .036, CZ - .23), axis=(0, -1, 0))]
# ---- groups
for o in S + C + CB + door + cor + glow + led: assert o.data is not None
st = join(S, 'station'); cb = join(CB, 'cables'); cab = join(C, 'cabinet'); dr = join(door, 'cabinet_door'); co = join(cor, 'core'); gl = join(glow, 'core_glow'); l1 = led[0]; l1.name = 'status_led'; l2 = led[1]; l2.name = 'door_led'
log('tris', {o.name: ntris(o) for o in (st, cb, cab, dr, co, gl)})
scale = {}
unwrap([st, cb], angle=60, margin=.0012, boost=dict(lab=1.7, labw=1.35, silver=.8, alud=.9)); a = REUSE or bake([st, cb], 'daedalus', SIZE, samples=(4, 4, 4) if QUICK else (6, 6, 6), orm_size=min(1024, SIZE), margin=4)
unwrap([cab, dr, co], angle=60, margin=.0022, boost=dict(lab=1.9, labi=2.4, inner=.6, goldsm=.8)); b = (REUSE and '--cabinet' not in sys.argv) or bake([cab, dr, co], 'cabinet', SIZE, samples=(4, 4, 4) if QUICK else (8, 8, 8), orm_size=min(1024, SIZE), margin=5)
def calm(n):
    """grade: flatten 10-40 cm tone blotches (camouflage look from afar) per material class, keep creases, seams, dust edges and print"""
    from scipy import ndimage as ndi
    c = np.asarray(Image.open(f'{TMP}/{n}_color.png').convert('RGB'), np.float32) / 255; c = c ** 2.2; o_ = np.asarray(Image.open(f'{TMP}/{n}_orm.png').convert('RGB').resize(c.shape[1::-1], Image.BILINEAR), np.float32) / 255; L = c.mean(-1); met = o_[..., 2] > .30; warm = c[..., 0] > 1.45 * c[..., 2]; ink = L < .012
    for m, p, sg in ((met & warm & ~ink, .86, 3.2), (met & ~warm & ~ink, .90, 3.2), (~met & (L > .22), .75, 5)):
        w = m.astype(np.float32); lb = ndi.gaussian_filter(L * w, sg) / np.maximum(ndi.gaussian_filter(w, sg), 1e-4); M = float(np.median(L[m])); g = np.clip((M / np.maximum(lb, 1e-3)) ** p, .45, 2.2); cb_ = np.stack([ndi.gaussian_filter(c[..., q] * w, sg) / np.maximum(ndi.gaussian_filter(w, sg), 1e-4) for q in range(3)], -1); hue = cb_ / np.maximum(lb, 1e-3)[..., None]; hm = np.median(c[m], 0) / M; k_ = (g[..., None] * (hm / np.maximum(hue, .05)) ** (p * .7)); c = np.where(m[..., None], c * k_, c)
    Image.fromarray((np.clip(c, 0, 1) ** (1 / 2.2) * 255).astype(np.uint8)).save(f'{TMP}/{n}_graded.png')
def atlas(n, d):
    if d is not True: [save(v, f'{TMP}/{n}_{k}.png') for k, v in d.items()]
    calm(n); r = {k: bpy.data.images.load(f'{TMP}/{n}_{f}.png') for k, f in (('color', 'graded'), ('orm', 'orm'), ('normal', 'normal'))}; r['orm'].colorspace_settings.name = r['normal'].colorspace_settings.name = 'Non-Color'; return r
# lift the blanket straps clear of the foil (after unwrapping, so the packing stays identical to the bake)
v = verts(st); m = (np.abs(v[:, 1] + Y + .075) < .0045) & (np.abs(v[:, 0] - 1.275) < .67) & (np.min([np.abs(v[:, 2] - z) for z in (1.18, 1.62, 2.02)], 0) < .02); v[m, 1] -= .019
m2 = (np.abs(v[:, 0] + X + .085) < .0045) & (np.abs(v[:, 1]) < 1.46) & (np.min([np.abs(v[:, 2] - z) for z in (1.35, 1.95, 2.55)], 0) < .02); v[m2, 0] -= .021; set_verts(st, v); log('straps', int(m.sum()), int(m2.sum()))
a, b = atlas('daedalus', a), atlas('cabinet', b)
assign([st, cb], pbr('daedalus', a['color'], a['orm'], a['normal'])); assign([cab, dr, co], pbr('cabinet', b['color'], b['orm'], b['normal'])); drop_uv([st, cb, cab, dr, co])
assign([gl], pbr('core_glow', base=(.02, .05, .03, 1), rough=.3, emit=(.25, 1.0, .55, 1), emit_strength=3.0)); assign([l1, l2], pbr('status_led', base=(.05, .02, .01, 1), rough=.3, emit=(1.0, .42, .12, 1), emit_strength=3.0))
def origin(o, p, parent=None):
    p = Vector(p); o.data.transform(Matrix.Translation(-p)); o.location = p
    if parent: o.parent = parent; o.location = p - parent.location
origin(dr, (hx - .012, yd, CZ)); origin(l2, (hx + .072, yd - .03, CZ - .23), dr); origin(co, cc + Vector((0, -.11, 0))); origin(gl, cc + Vector((0, -.11, 0)), co)
empty('core_anchor', co.location); empty('cabinet_stand', (CX + .1, yf - .95, 0)); empty('mast_top', top)
# colliders
bm = [box('c', (4.1, 3.1, 2.7), (0, 0, 1.95)), box('c', (w, D, h), (CX, cy0 - D / 2, CZ)), box('c', (.45, .45, 6.4), tuple(mb + Vector((0, 0, 3.2)))), box('c', (.95, .95, .9), tuple(rb + Vector((0, 0, .45)))), box('c', (3.4, 2.4, .05), tuple(hub + Vector((-2.1, 0, 0))), rot=(T, 0, 0))] + [cyl('c', (sx * X, sy * Y, Z0 + .3), (sx * 2.75, sy * 2.2, 0), .1, n=5, r2=.3) for sx in (-1, 1) for sy in (-1, 1)]
col = join(bm, 'collider_station'); cm = bpy.data.materials.new('collider'); assign([col], cm)
# door clip: latch settle, swing, damped stop
dr.rotation_mode = 'XYZ'; act = bpy.data.actions.new('cabinet_open'); dr.animation_data_create(); dr.animation_data.action = act
for fr, an in ((0, 0), (4, 1.5), (8, .8), (20, -28), (34, -78), (46, -108), (52, -113), (58, -110.5), (64, -111)): dr.rotation_euler = (0, 0, math.radians(-abs(an) if an not in (1.5,) else 0)); dr.keyframe_insert('rotation_euler', index=2, frame=fr)
tr = dr.animation_data.nla_tracks.new(); tr.name = 'cabinet_open'; tr.strips.new('cabinet_open', 0, act); dr.animation_data.action = None; s.render.fps = 30; s.frame_set(0); dr.rotation_euler = (0, 0, 0)
export('daedalus_station', anim=True, q=84, nq=87)
