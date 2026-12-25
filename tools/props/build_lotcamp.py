"""lot_camp.glb: Conamara camp on Europa. derrick (deck around the melt shaft, winch, sheave), gate_l/gate_r (beams under the capsule), shelter (abandoned hab), crate_a, crate_b (open), reel, rtg, dish.
Blender Z up, front -Y (= glTF +Z). Every part has its origin on the ground; shaft centre = derrick origin. Deck top z=.32, capsule centre z=1.75, sheave rope x=y=0."""
from hard import *
from build_mats import tita, paint
SIZE = int(os.environ.get('PROPS_SIZE', 2048)); s = reset(); K = (24, 24, 24, 255); W_ = (238, 236, 228, 255); ICE = (.60, .60, .585)
rows = dict(con=dict(rect=(0, 0, 1000, 130), text=[('CONAMARA 2', 128, 6, -16, 'b', K)]), lot=dict(rect=(0, 140, 420, 170), text=[('LOT', 190, 10, -34, 'b', W_)]), sub=dict(rect=(0, 320, 1000, 60), text=[('Tauchkapsel  Seillast 2,4 t  Europa', 40, 6, 4, 'm', K)]), warn=dict(rect=(430, 140, 560, 170), fill=(214, 160, 40, 255), border=K, bw=7, text=[('OFFENER SCHACHT', 76, 26, 10, 'b', K), ('Leine einhängen', 44, 26, 100, 'm', K)]), strip=dict(rect=(0, 390, 1000, 60), fill=(222, 170, 48, 255), stripes=K), box=dict(rect=(0, 460, 480, 150), text=[('PROBEN', 90, 8, -10, 'b', K), ('nicht kippen', 40, 10, 96, 'm', K)]), hz=dict(rect=(490, 460, 480, 150), fill=(240, 196, 30, 255), border=K, bw=6, text=[('WÄRMEQUELLE', 66, 22, 6, 'b', K), ('Abstand halten', 38, 22, 86, 'm', K)]), tuer=dict(rect=(0, 620, 480, 120), text=[('SCHLEUSE', 100, 8, -10, 'b', K)]))
LB = TMP + '/camp_labels.png'; U = label_sheet(LB, rows, 1024, 760); fr = dict(dust=ICE)
def frost(name, col, rough, met, top=.75, amt=.55, z1=.35, chip=0.0):
    m = Mat(name); P = m.pos(); b = m.noise(P, 2.5, 5, .6); f = m.noise(P, 45, 4); c = m.mix(m.ramp(b, .3, .7), col, tuple(x * .78 for x in col)); r = m.ramp(f, .3, .7, rough - .07, rough + .1); me = met
    run = m.ramp(m.noise(m.map(P, (12, 12, 1.1)), 1, 5, .65), .52, .8, 0, .35); c = m.mix(run, c, tuple(x * .45 + .03 for x in col))
    if chip: ch = m.math('MAXIMUM', m.mul(m.ramp(m.edge(.012), .10, .32), m.ramp(m.noise(P, 20, 5, .65), .5, .58)), m.ramp(m.noise(P, 11, 7, .75), .68, .71, 0, chip)); c = m.mix(ch, c, (.36, .35, .34)); me = m.fmix(ch, met, .8)
    c, r, d = dusted(m, c, r, amt=amt, top=top, dust=ICE, z0=0, z1=z1, cav=.35); return m.done(c, r, m.fmix(d, me, 0), height=f, bump=.0008, bevel=.005)
steel = frost('steel', (.36, .365, .37), .45, .85); dark = frost('dark', (.10, .10, .105), .5, .6, top=.6); yel = frost('yel', (.62, .36, .04), .45, 0, chip=.7); org = frost('org', (.62, .16, .035), .45, 0, chip=.5); wh = frost('wh', (.62, .61, .58), .5, 0, top=.8, chip=.25); blk = frost('blk', (.03, .03, .033), .6, 0, top=.4); chrome = metal('chr', (.6, .6, .6), .2, 1, dust=False); cab = frost('cab', (.62, .22, .03), .5, 0, top=.5); gls = plain('gls', (.012, .016, .02), .12); foil_ = mli('foil', scale=3.2, bump=.02, dust=ICE, amt=.4, top=.6); lab = labelmat('lab', LB, dust=False, base=(.60, .59, .56), fade=.12); laby = labelmat('laby', LB, dust=False, base=(.60, .34, .04), fade=.12)
def tread():
    m = Mat('tread'); P = m.xyz(m.pos()); a = m.math('SINE', m.mul(m.add(P[0], P[1]), 78)); b = m.math('SINE', m.mul(m.math('SUBTRACT', P[0], P[1]), 78)); h = m.ramp(m.mul(a, b), .25, .6); c = m.mix(h, (.20, .20, .205), (.40, .40, .40)); c, r, d = dusted(m, c, .45, amt=0, top=.0, dust=ICE, cav=.0); n = m.ramp(m.noise(m.pos(), 2.2, 6, .65), .42, .62); c = m.mix(m.mul(n, m.fmix(h, .92, .45)), c, ICE); return m.done(c, m.fmix(n, .42, .85), m.fmix(n, .8, .0), height=h, bump=.004)
trd = tread()
def beam(a, b, h=.16, w=.10, t=.014, m=steel):
    """I-section between two points (horizontal)"""
    a = Vector(a); b = Vector(b); L = (b - a).length; ang = math.atan2(b.y - a.y, b.x - a.x); c = (a + b) / 2; R = (0, 0, ang); return [box('b', (L, w, t), (c.x, c.y, c.z + h / 2 - t / 2), m, rot=R, bevel=.003), box('b', (L, w, t), (c.x, c.y, c.z - h / 2 + t / 2), m, rot=R, bevel=.003), box('b', (L, t, h - 2 * t), tuple(c), m, rot=R)]
def label(k, w, loc, face, m=lab): x0, y0, x1, y1 = U[k]; return decal(k, U[k], w, w * (y1 - y0) * 760 / ((x1 - x0) * 1024), loc, FACE[face] if isinstance(face, str) else face, m)

# ---------------------------------------------------------------- derrick
A = []; add = A.append; O = 1.72; E_ = 2.78; Z = .32
for q in (O + .05, E_ - .05):
    for a, b in (((-E_, q), (E_, q)), ((-E_, -q), (E_, -q)), ((q, -E_), (q, E_)), ((-q, -E_), (-q, E_))): A += beam((*a, Z - .10), (*b, Z - .10))
def plate(x0, x1, y0, y1): add(box('p', (x1 - x0 - .012, y1 - y0 - .012, .012), ((x0 + x1) / 2, (y0 + y1) / 2, Z - .006), trd, bevel=.002)); add(bolts('pb', [(x, y, Z) for x in (x0 + .05, x1 - .05) for y in (y0 + .05, y1 - .05)], (0, 0, 1), .012, dark))
for k in range(4): a = -E_ + k * E_ / 2; plate(a, a + E_ / 2, -E_, -O); plate(a, a + E_ / 2, O, E_)
for k in range(3): a = -O + k * 2 * O / 3; plate(-E_, -O, a, a + 2 * O / 3); plate(O, E_, a, a + 2 * O / 3)
for x, y in ((-1, -1), (1, -1), (1, 1), (-1, 1)): # jack feet into the ice
    p = Vector((x * (E_ - .05), y * (E_ - .05), 0)); add(cyl('jk', p + Vector((x * .16, y * .16, -.35)), p + Vector((x * .16, y * .16, .52)), .035, chrome, n=14)); add(lathe('jp', [(0, .05), (.05, .05), (.17, .02), (.18, 0), (.18, -.03), (0, -.03)], 24, dark, loc=(p.x + x * .16, p.y + y * .16, .0))); add(box('js', (.16, .16, .20), (p.x + x * .12, p.y + y * .12, Z - .10), yel, bevel=.01)); add(cyl('jh', p + Vector((x * .16 - .1, y * .16, .50)), p + Vector((x * .16 + .1, y * .16, .50)), .010, chrome, n=8))
T = 5.75; foot = lambda sx, sy: Vector((sx * 2.42, sy * 2.42, Z)); top = lambda sx, sy: Vector((sx * .34, sy * .34, T)); at = lambda sx, sy, z: foot(sx, sy).lerp(top(sx, sy), (z - Z) / (T - Z))
for sx in (-1, 1):
    for sy in (-1, 1):
        a, b = foot(sx, sy), top(sx, sy); add(cyl('leg', a, b, .065, yel, n=18)); add(lathe('fl', [(0, .03), (.14, .03), (.14, 0), (0, 0)], 20, dark, loc=a)); add(bolts('fb', [a + Vector((.115 * math.cos(q), .115 * math.sin(q), .03)) for q in np.arange(8) * .7854], (0, 0, 1), .014, steel)); d = (b - a).normalized()
        for z in (2.45, 4.1): c = at(sx, sy, z); add(lathe('cp', [(.065, -.10), (.088, -.095), (.088, -.012), (.095, -.012), (.095, .012), (.088, .012), (.088, .095), (.065, .10)], 18, yel, loc=c, axis=d))
sides = (((-1, 1), (1, 1)), ((-1, -1), (-1, 1)), ((1, 1), (1, -1)), ((1, -1), (-1, -1)))
for i, (p, q) in enumerate(sides):
    zs = (2.45, 4.1, 5.2) if i < 3 else (4.1, 5.2)
    for z in zs: add(cyl('hz', at(*p, z), at(*q, z), .032, steel, n=12))
    for z0, z1 in ((Z + .1, 2.45), (2.45, 4.1), (4.1, 5.2)) if i in (1, 2) else ((2.45, 4.1), (4.1, 5.2)) if i == 0 else ((4.1, 5.2),):
        add(cyl('dg', at(*p, z0), at(*q, z1), .022, steel, n=10)); add(cyl('dg', at(*q, z0), at(*p, z1), .022, steel, n=10)); add(lathe('kn', [(0, .03), (.07, .03), (.07, -.03), (0, -.03)], 12, dark, loc=(at(*p, (z0 + z1) / 2) + at(*q, (z0 + z1) / 2)) / 2, axis=(1, 0, 0) if i in (1, 2) else (0, 1, 0)))
# crown: frame, sheave, hook light
for y in (-.34, .34): A += beam((-.5, y, T + .05), (.5, y, T + .05), .18, .12)
for x in (-.36, .36): A += beam((x, -.45, T + .05), (x, .62, T + .05), .14, .10)
for x in (-.085, .085): add(box('ck', (.03, .52, .62), (x, .28, T + .28), yel, bevel=.012)); 
add(lathe('shv', [(0, .05), (.06, .05), (.06, .03), (.24, .022), (.30, .045), (.305, .04), (.275, 0), (.305, -.04), (.30, -.045), (.24, -.022), (.06, -.03), (.06, -.05), (0, -.05)], 40, dark, loc=(0, .28, T + .36), axis=(1, 0, 0))); add(cyl('ax', (-.14, .28, T + .36), (.14, .28, T + .36), .035, chrome, n=14))
add(tube('rp', [(0, .28 - .28 * math.cos(a), T + .36 + .28 * math.sin(a)) for a in np.linspace(.0, 2.65, 14)] + [(0, 2.95, 1.13)], .013, cab, n=8)); add(cyl('rp2', (0, 0, T + .36), (0, 0, 3.05), .013, cab, n=8))
add(lathe('trm', [(.013, .34), (.03, .30), (.045, .10), (.045, .02), (.06, .0), (.06, -.03), (0, -.03)], 16, steel, loc=(0, 0, 3.02)))
# winch skid behind the deck
Y = 3.35
for x in (-.75, .75): A += beam((x, Y - .55, .12), (x, Y + .75, .12), .18, .12)
for y in (Y - .45, Y + .65): A += beam((-.85, y, .12), (.85, y, .12), .14, .10)
add(lathe('drum', [(0, .52), (.10, .52), (.10, .47), (.46, .47), (.47, .46), (.47, .435), (.30, .43)] + [(.335 + .012 * abs(math.sin(k * 1.5708)) + (.02 if abs(k - 24) < 12 else 0), .42 - k * .84 / 48) for k in range(49)] + [(.30, -.43), (.47, -.435), (.47, -.46), (.46, -.47), (.10, -.47), (.10, -.52), (0, -.52)], 44, None, loc=(0, Y, .82), axis=(1, 0, 0)))
dr = A[-1]; dr.data.materials.append(dark); dr.data.materials.append(cab); [setattr(p, 'material_index', 1) for p in dr.data.polygons if abs(p.center.x) < .425 and (Vector((0, p.center.y - Y, p.center.z - .82)).length > .32)]
for x in (-.62, .62): add(mesh('brk', [(x + dx, Y + y, z) for dx in (-.03, .03) for y, z in ((-.42, .20), (.42, .20), (.12, .98), (-.12, .98))], [(0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)], yel)); add(lathe('br', [(0, .05), (.11, .05), (.11, -.05), (0, -.05)], 20, dark, loc=(x, Y, .82), axis=(1, 0, 0)))
add(lathe('mot', [(0, .56), (.13, .56), (.15, .53), (.15, .10), (.19, .08), (.19, 0), (0, 0)], 28, org, loc=(.68, Y, .82), axis=(1, 0, 0))); [add(lathe('mf', [(.15, 0), (.172, 0), (.172, .012), (.15, .012)], 28, org, loc=(.82 + k * .045, Y, .82), axis=(1, 0, 0))) for k in range(8)]; add(box('gb', (.26, .42, .46), (-.80, Y, .80), org, bevel=.03, seg=2)); add(bolts('gbb', [(-.935, Y + y, .80 + z) for y in (-.16, .16) for z in (-.18, 0, .18)], (-1, 0, 0), .014, steel))
# control post on the left front corner, rails, step, cables, floodlights
cx, cy = -2.45, -1.2; add(box('cpp', (.07, .07, .95), (cx, cy, Z + .47), steel, bevel=.006)); add(box('cp', (.16, .44, .56), (cx, cy, Z + 1.12), wh, bevel=.02, seg=2)); add(box('cps', (.012, .34, .20), (cx + .084, cy, Z + 1.25), blk, bevel=.004)); add(box('cpg', (.006, .30, .16), (cx + .091, cy, Z + 1.25), gls)); [add(cyl('bt', (cx + .08, cy - .13 + k * .085, Z + 1.02), (cx + .10, cy - .13 + k * .085, Z + 1.02), .020, (org, dark, dark, yel)[k], n=14)) for k in range(4)]; add(label('sub', .40, (cx, cy - .222, Z + 1.30), '-y')); add(tube('cpc', [(cx, cy, Z + .85), (cx - .12, cy + .1, Z + .3), (cx - .28, cy + .4, .06), (-3.1, 1.2, .02), (-2.6, 2.9, .03), (-1.2, 3.5, .10), (-.93, Y, .55)], .016, blk, n=8, sub=6))
for sx in (-1, 1):
    X = sx * (E_ - .06); pts = [(X, y) for y in (-.75, .55, 1.75)] if sx < 0 else [(X, y) for y in (-2.0, -.75, .55, 1.75)]
    for x, y in pts: add(cyl('rl', (x, y, Z), (x, y, Z + 1.05), .021, yel, n=12)); add(lathe('rf', [(0, .012), (.05, .012), (.05, 0), (0, 0)], 12, dark, loc=(x, y, Z)))
    for z in (.55, 1.05): add(tube('rt', [(*pts[0], Z + z), (*pts[-1], Z + z)], .021 if z > 1 else .014, yel, n=10))
for x in (-1.6, -.5, .6, 1.6): add(cyl('rl', (x, E_ - .06, Z), (x, E_ - .06, Z + 1.05), .021, yel, n=12))
for z in (.55, 1.05): add(cyl('rt', (-1.6, E_ - .06, Z + z), (1.6, E_ - .06, Z + z), .021 if z > 1 else .014, yel, n=10))
add(box('st', (1.3, .30, .03), (0, -E_ - .20, .16), trd, bevel=.004)); [add(box('sts', (.02, .34, .20), (x, -E_ - .18, .10), yel, bevel=.004)) for x in (-.65, .65)]
for sx in (-1, 1):
    p = at(sx, -1, 3.35); d = Vector((-sx * .42, .42, -1)).normalized(); c = p + Vector((-sx * .16, .10, -.05)); add(cyl('fla', p, c, .018, steel, n=8)); add(lathe('flb', [(0, -.10), (.07, -.10), (.13, -.02), (.145, .05), (.15, .055), (.15, .07), (.135, .07), (.12, .055), (0, .05)], 28, dark, loc=c, axis=d)); add(tube('flc', [c - d * .08, at(sx, -1, 2.9) + Vector((-sx * .08, .02, 0)), at(sx, -1, 1.5) + Vector((-sx * .07, 0, 0)), at(sx, -1, .5) + Vector((-sx * .07, 0, 0))], .009, blk, n=6, sub=4))
sg = Vector((1.72, -E_ + .02, Z)); [add(cyl('sg', sg + Vector((x, 0, 0)), sg + Vector((x, 0, 1.0)), .018, steel, n=10)) for x in (-.30, .30)]; add(box('sgp', (.78, .018, .27), tuple(sg + Vector((0, -.022, .92))), dark, bevel=.004)); add(label('warn', .76, tuple(sg + Vector((0, -.033, .92))), '-y')); add(label('strip', 2.6, (0, -E_ - .006, Z - .10), '-y')); add(label('lot', .42, (-.937, Y, .80), '-x', laby))
g = [join(beam((0, -1.80, .24), (0, 1.80, .24), .13, .16) + [box('gr', (.12, 3.2, .02), (0, 0, .315), blk, bevel=.004)], n) for n in ('gate_l', 'gate_r')]; g[0].location.x = -.72; g[1].location.x = .72
der = join(A, 'derrick')
# ---------------------------------------------------------------- shelter
A = []; add = A.append; R = 1.22; L = 1.75; C = 1.92; xf_ = lambda p: p
def shell(r0, a0, a1, m, n=30, x0=-L, x1=L, seg=1):
    v = [(x, r0 * math.sin(a), C + r0 * math.cos(a)) for x in np.linspace(x0, x1, seg + 1) for a in np.linspace(a0, a1, n)]; f = [(i * n + k, i * n + k + 1, (i + 1) * n + k + 1, (i + 1) * n + k) for i in range(seg) for k in range(n - 1)]; o = mesh('sh', v, f, m); smooth_angle(o, 40); return o
add(lathe('hull', [(0, -L - .42), (.45, -L - .40), (.86, -L - .28), (1.10, -L - .10), (R, -L + .02), (R, L - .02), (1.10, L + .10), (.86, L + .22), (.80, L + .24), (0, L + .24)], 56, wh, loc=(0, 0, C), axis=(1, 0, 0)))
for x in (-L, -.58, .58, L): add(lathe('rib', [(R - .01, -.05), (R + .045, -.045), (R + .045, .045), (R - .01, .05)], 56, steel, loc=(x, 0, C), axis=(1, 0, 0)))
fo = shell(R + .03, 1.95, 4.33, foil_, 26, seg=14); v = verts(fo); rs = np.random.RandomState(3); v += rs.normal(0, .010, v.shape); set_verts(fo, v); add(fo)
for x in (-1.15, 0): # portholes
    for sy in (-1, 1):
        a = 1.28; d = Vector((0, sy * math.sin(a), math.cos(a))); p = Vector((x, 0, C)) + d * R; add(lathe('pw', [(.27, -.02), (.27, .035), (.24, .045), (.20, .040), (.19, .012), (0, .02)], 32, None, loc=p, axis=d)); o = A[-1]; o.data.materials.append(dark); o.data.materials.append(gls); [setattr(q, 'material_index', 1) for q in o.data.polygons if (Vector(q.center) - p).cross(d).length < .188]; add(bolts('pwb', [p + d * .036 + frame(d) @ Vector((.255 * math.cos(q), .255 * math.sin(q), 0)) for q in np.arange(12) * .5236], d, .012, steel))
# airlock end (+x) with ladder
add(lathe('dr', [(.66, 0), (.66, .06), (.60, .09), (.56, .09), (.54, .06), (.50, .10), (.20, .15), (0, .16)], 40, wh, loc=(L + .23, 0, C), axis=(1, 0, 0))); add(tube('dw', [(L + .42, .20 * math.cos(a), C + .20 * math.sin(a)) for a in np.arange(16) * .3927], .016, org, n=8, closed=True)); [add(cyl('dws', (L + .40, 0, C), (L + .42, .20 * math.cos(a), C + .20 * math.sin(a)), .010, steel, n=8)) for a in (0, 2.094, 4.189)]; add(cyl('dwh', (L + .36, 0, C), (L + .44, 0, C), .035, steel, n=14)); [add(box('dh', (.10, .10, .22), (L + .28, .66, C + z), steel, bevel=.01)) for z in (-.25, .25)]
add(box('pl', (.75, 1.3, .03), (L + .62, 0, .98), trd, bevel=.004)); [add(cyl('ls', (L + .98, y, .98), (L + 1.35, y, .0), .022, yel, n=10)) for y in (-.28, .28)]; [add(cyl('lr', (L + .98 + .37 * t, -.28, .98 * (1 - t)), (L + .98 + .37 * t, .28, .98 * (1 - t)), .016, steel, n=10)) for t in (.25, .5, .75)]; [add(cyl('plr', (L + .95, y, .98), (L + .95, y, 1.95), .02, yel, n=10)) for y in (-.62, .62)]; [add(cyl('pls', (L + .95, y, .97), (L + .1, y * .7, .85), .02, steel, n=8)) for y in (-.6, .6)]
for sx in (-1, 1): # cradle and legs
    for sy in (-1, 1):
        a = Vector((sx * 1.2, sy * .85, C - .88)); b = Vector((sx * 1.42, sy * 1.45, -.05 if (sx, sy) != (-1, 1) else -.12)); add(cyl('lg', a, a.lerp(b, .62), .05, steel, n=14)); add(cyl('lg2', a.lerp(b, .5), b, .034, chrome, n=12)); add(lathe('lp', [(0, .07), (.05, .06), (.20, .02), (.21, -.02), (0, -.03)], 24, dark, loc=(b.x, b.y, b.z + .02))); add(cyl('lb', Vector((sx * .4, sy * .85, C - .88)), a.lerp(b, .55), .024, steel, n=10))
add(box('ec', (.9, .30, .50), (-.62, -1.30, C - .15), wh, bevel=.02, seg=2)); add(box('ecr', (.7, .02, .34), (-.62, -1.46, C - .15), dark, bevel=.004)); [add(box('ecl', (.66, .012, .012), (-.62, -1.472, C - .28 + k * .045), steel)) for k in range(7)]
add(tube('pip', [(-1.6, -.62, C + 1.09), (-.5, -.62, C + 1.09), (.2, -.62, C + 1.09), (.9, -.75, C + 1.0), (1.5, -.95, C + .82)], .026, steel, n=10, sub=4)); add(cyl('mst', (-1.35, .2, C + 1.18), (-1.52, .28, C + 2.75), .022, steel, n=10, r2=.012)); [add(cyl('msb', (-1.35 - .11 * t, .2 + .05 * t, C + 1.18 + 1.57 * t), (-1.35 - .11 * t + .22, .2 + .05 * t, C + 1.18 + 1.57 * t), .006, steel, n=6)) for t in (.7, .8, .9)]; add(box('bx', (.55, .7, .24), (.55, .1, C + 1.28), wh, bevel=.03, seg=2))
add(label('con', 1.45, (.80, -R * math.sin(1.18) - .006, C + R * math.cos(1.18)), (1.18, 0, 0))); add(label('con', 1.45, (.80, R * math.sin(1.18) + .006, C + R * math.cos(1.18)), (1.18, 0, math.pi))); add(label('tuer', .55, (L + .247, 0, C + .73), '+x'))
sh = join(A, 'shelter')
# ---------------------------------------------------------------- small things
def crate(name, w, d, h, m, lid=0, inner=False):
    A = []; add = A.append; add(box('c', (w, d, h - .06), (0, 0, (h - .06) / 2 + .03), m, bevel=.018, seg=2)) if not inner else A.extend([box('c', (w, d, .04), (0, 0, .06), m, bevel=.008), *(box('c', (w, .035, h - .08), (0, y * (d / 2 - .018), h / 2), m, bevel=.006) for y in (-1, 1)), *(box('c', (.035, d - .07, h - .08), (x * (w / 2 - .018), 0, h / 2), m, bevel=.006) for x in (-1, 1)), box('fo', (w - .08, d - .08, h * .45), (0, 0, h * .25 + .06), blk, bevel=.01)])
    for x in (-1, 1):
        for y in (-1, 1): add(box('cc', (.07, .07, h - .02), (x * (w / 2 - .02), y * (d / 2 - .02), h / 2), steel, bevel=.012))
        add(tube('h', [(x * w / 2, -.11, h * .62), (x * (w / 2 + .05), -.09, h * .60), (x * (w / 2 + .05), .09, h * .60), (x * w / 2, .11, h * .62)], .012, blk, n=8, sub=3))
    for x in np.linspace(-w * .28, w * .28, 3): add(box('r', (.035, d + .014, h - .10), (x, 0, h / 2), m, bevel=.004))
    M = Matrix.Translation((0, d / 2, h)) @ Matrix.Rotation(-lid, 4, 'X') @ Matrix.Translation((0, -d / 2, 0))
    for o in (box('l', (w + .02, d + .02, .07), (0, 0, .02), m, bevel=.016, seg=2), box('l2', (w * .8, d * .7, .012), (0, 0, .06), dark, bevel=.003)): o.data.transform(M); add(o)
    [add(box('la', (.05, .02, .09), (x, -d / 2 - .014, h - .05), chrome, bevel=.004)) for x in (-w * .16, w * .16)]; return A
A = crate('a', 1.0, .62, .56, wh); A.append(label('box', .34, (-.02, -.322, .27), '-y')); ca = join(A, 'crate_a')
A = crate('b', 1.25, .66, .46, org, lid=1.95, inner=True); [A.append(cyl('tb', (-.42 + k * .17, -.12, .30), (-.42 + k * .17, .16, .33), .045, (chrome, wh)[k % 2], n=16)) for k in range(6)]; cb = join(A, 'crate_b')
A = [lathe('fl', [(.09, z), (.55, z), (.56, z + .012), (.56, z + .028), (.55, z + .04), (.09, z + .04)], 40, yel) for z in (0, .42)] + [lathe('w', [(.16, .04)] + [(.40 + .010 * abs(math.sin(k * 1.5708)) + .05 * math.sin(k * .2) ** 2, .04 + .38 * k / 22) for k in range(23)] + [(.16, .42)], 40, cab), lathe('hb', [(.09, .0), (.09, .46), (.06, .46), (.06, 0)], 20, steel)] + [box('sp', (.40, .05, .012), (.30 * math.cos(a), .30 * math.sin(a), .468), steel, rot=(0, 0, a), bevel=.003) for a in np.arange(6) * 1.0472] + [tube('end', [(.44, .1, .30), (.60, .35, .20), (.85, .55, .03), (1.35, .60, .015), (1.7, .95, .015), (2.3, .85, .015)], .013, cab, n=8, sub=6)]; rl = join(A, 'reel')
A = [lathe('co', [(0, .92), (.15, .92), (.17, .90), (.17, .34), (.15, .32), (0, .32)], 28, dark), box('ct', (.22, .22, .10), (0, 0, .98), wh, bevel=.02), *(box('fin', (.24, .010, .54), (.285 * math.cos(a), .285 * math.sin(a), .62), blk, rot=(0, 0, a), bevel=.002) for a in np.arange(10) * .6283), *(cyl('l', (.14 * math.cos(a), .14 * math.sin(a), .34), (.48 * math.cos(a), .48 * math.sin(a), -.03), .018, steel, n=10) for a in np.arange(3) * 2.0944 + .3), *(lathe('p', [(0, .03), (.07, .02), (.08, -.02), (0, -.02)], 14, dark, loc=(.48 * math.cos(a), .48 * math.sin(a), 0)) for a in np.arange(3) * 2.0944 + .3), label('hz', .20, (0, -.112, .98), '-y')]; rt = join(A, 'rtg')
A = [lathe('di', [(0, 0), (.15, .008), (.35, .045), (.55, .115), (.70, .19), (.715, .19), (.56, .105), (.35, .030), (.15, -.008), (0, -.015)], 48, wh), *(cyl('st', (.62 * math.cos(a), .62 * math.sin(a), .15), (.04 * math.cos(a), .04 * math.sin(a), .52), .009, steel, n=8) for a in np.arange(3) * 2.0944), lathe('fe', [(0, .60), (.045, .58), (.05, .50), (.03, .46), (0, .46)], 18, dark), lathe('hu', [(0, -.015), (.13, -.012), (.13, -.12), (.07, -.16), (0, -.16)], 24, dark), cyl('ar', (0, 0, -.15), (.05, 0, -.62), .03, steel, n=12)]; di = join(A, 'dish')
objs = [der, *g, sh, ca, cb, rl, rt, di]; pos = [None, None, None, (9, 0, 0), (14, 0, 0), (14, 3, 0), (14, 6, 0), (17, 0, 0), (17, 4, .7)]
for o, p in zip(objs, pos):
    if p: o.location = p
[log(o.name, ntris(o)) for o in objs]
if '--quick' in sys.argv: sys.exit()
unwrap(objs, angle=60, margin=.0018, boost=dict(lab=2.2, laby=1.8, tread=1.2, chr=.8)); im = bake(objs, 'lotcamp', SIZE, samples=(6, 6, 6), orm_size=min(1024, SIZE), margin=4); [save(v_, f'{TMP}/lotcamp_{k_}.png') for k_, v_ in im.items()]; assign(objs, pbr('lot_camp', im['color'], im['orm'], im['normal'], double=True)); drop_uv(objs)
for o, p in zip(objs, pos): o.location = (0, 0, 0)
g[0].location.x = -.72; g[1].location.x = .72
# colliders
c = [box('c', (2 * E_, E_ - O, .3), (0, y * (E_ + O) / 2, Z - .15)) for y in (-1, 1)] + [box('c', (E_ - O, 2 * O, .3), (x * (E_ + O) / 2, 0, Z - .15)) for x in (-1, 1)] + [box('c', (1.3, .4, .16), (0, -E_ - .2, .08))] + [cyl('c', foot(a, b), at(a, b, 3), .09, n=6) for a in (-1, 1) for b in (-1, 1)] + [box('c', (.06, 4.0 if x > 0 else 2.6, 1.1), (x * (E_ - .06), 0 if x > 0 else .5, Z + .55)) for x in (-1, 1)] + [box('c', (3.3, .06, 1.1), (0, E_ - .06, Z + .55)), box('c', (2.3, .95, 1.35), (.1, Y, .67)), box('c', (.2, .46, 1.4), (cx, cy, Z + .7)), box('c', (.8, .05, 1.1), (1.72, -E_ + .02, Z + .5))]
cd = join(c, 'collider_derrick'); cs = join([cyl('c', (-L - .3, 0, C), (L + .3, 0, C), R + .04, n=12), box('c', (.75, 1.3, .06), (L + .62, 0, .97))] + [cyl('c', (sx * 1.2, sy * .85, C - .88), (sx * 1.42, sy * 1.45, 0), .06, n=5) for sx in (-1, 1) for sy in (-1, 1)], 'collider_shelter'); [assign([o], bpy.data.materials.new('collider')) for o in (cd, cs)]
export('lot_camp', tex=SIZE, q=88)
