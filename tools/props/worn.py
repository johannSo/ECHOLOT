"""Abgenutzte Industrieteile für schuerfer.glb und horchposten.glb: Lack mit Schablonen, Grundierung, Kratzern und Staub, dazu Backen von fein (Schrauben, Nähte, Schilder) auf grob."""
from hard import *
from build_mats import tita
QUICK = '--quick' in sys.argv; SIZE = int(os.environ.get('PROPS_SIZE', 512 if QUICK else 2048)); DUST = (.185, .160, .135); GAP = 4.0   # Abstand der Teile beim Backen
def stencil(key, text, size, col, w, font='b', pad=8, tilt=0):
    """Schriftzug als eigenes Bild; liefert (Datei, Breite, Höhe in m)"""
    F = ImageFont.truetype(FB if font == 'b' else FM, size); x0, y0, x1, y1 = F.getbbox(text); im = Image.new('RGBA', (x1 - x0 + 2 * pad, y1 - y0 + 2 * pad), (*col, 0)); d = ImageDraw.Draw(im); d.text((pad - x0, pad - y0), text, font=F, fill=(*col, 255))
    p = f'{TMP}/st_{key}.png'; im.save(p); return p, w, w * im.height / im.width
def project(m, P, c, items):
    """items: (stencil, Fläche '+x' '-x' '-y' '+y' '+z', Mitte in den beiden Achsen, Deckkraft)"""
    X, Y, Z = m.xyz(P); X = m.math('SUBTRACT', X, m.mul(m.math('FLOOR', m.add(m.mul(X, 1 / GAP), .5)), GAP)); n = m.n('SeparateXYZ'); m.L(m.n('NewGeometry').outputs['Normal'], n.inputs[0])
    for (p, w, h), face, (a, b), k in items:
        s = 1 if face[0] == '+' else -1; ax = 'xyz'.index(face[1]); U, V = ((Y, Z) if ax == 0 else (X, Z) if ax == 1 else (X, Y)); f = s if ax == 0 else -s if ax == 1 else 1
        u = m.add(m.mul(m.math('SUBTRACT', U, a), f / w), .5); v = m.add(m.mul(m.math('SUBTRACT', V, b), 1 / h), .5); q = m.n('CombineXYZ'); m.L(u, q.inputs[0]); m.L(v, q.inputs[1])
        t = m.n('TexImage', extension='CLIP'); t.image = bpy.data.images.load(p, check_existing=True); m.L(q.outputs[0], t.inputs[0]); on = m.math('GREATER_THAN', m.mul(n.outputs[ax], s), .7)
        c = m.mix(m.mul(m.mul(t.outputs[1], on), k), c, t.outputs[0])
    return c
def film(m, P, c, r, me, amt=.5, top=.55, z0=0, z1=1.0, cav=.45, dust=DUST):
    """Staubfilm: unten angeworfen, oben liegen geblieben, in den Ecken gefangen"""
    n = m.add(m.mul(m.noise(P, 4.5, 7, .7), .55), m.mul(m.noise(P, 60, 4, .7), .45)); z = m.xyz(P)[2]; low = m.ramp(m.add(z, m.mul(n, .5)), z0 + .1, z1 + .4, amt, 0); up = m.mul(m.ramp(m.add(m.nz(), m.mul(m.math('SUBTRACT', n, .5), 1.3)), .35, 1.25), top); cv = m.mul(m.ramp(m.ao(.05), .8, .35), cav); g = m.mul(m.ramp(n, .44, .62), amt * .45)
    d = m.math('MAXIMUM', m.math('MAXIMUM', low, up), m.math('MAXIMUM', cv, g)); return m.mix(d, c, m.mix(m.noise(P, 90, 3), tuple(x * .8 for x in dust), tuple(x * 1.2 for x in dust))), m.fmix(d, r, .95), m.fmix(d, me, 0) if not np.isscalar(me) or me else 0.0
def scratches(m, P, k=.5):
    s = None
    for i, (rot, sc) in enumerate((((.3, .2, .1), (2.2, 34, 34)), ((-.5, .1, 1.0), (30, 2.6, 30)), ((.1, 1.2, -.4), (26, 26, 1.8)))):
        e = m.vor(m.map(P, sc, (i * 3.7, i * 1.3, i * 2.1), rot), 1.0, 'DISTANCE_TO_EDGE'); l = m.mul(m.ramp(e, .012, .030, 1, 0), m.ramp(m.noise(P, 5 + i, 4, .6), .54, .62)); s = l if s is None else m.math('MAXIMUM', s, l)
    return m.mul(s, k)
def lack(name, col, rough=.52, wear=.6, primer=(.19, .065, .035), items=(), fade=.35, scr=.6, bevel=.005, dust=True, kante=1.0, **k):
    """gealterter Lack: ausgeblichen, zerkratzt, an Kanten bis auf Grundierung und Stahl abgeplatzt"""
    m = Mat(name); P = m.pos(); b = m.noise(P, 2.2, 6, .62); f = m.noise(P, 55, 4); g = sum(col) / 3; pale = tuple(x * .55 + (g * 1.25 + .05) * .45 for x in col); c = m.mix(m.ramp(b, .32, .7), col, tuple(x * .70 for x in col)); c = m.mix(m.mul(m.ramp(m.add(m.nz(), m.mul(b, .8)), .1, 1.3), fade), c, pale); c = m.mix(m.ramp(m.noise(P, 17, 6, .7), .56, .72, 0, .85 * fade), c, pale)
    c = project(m, P, c, items); run = m.ramp(m.noise(m.map(P, (15, 15, 1.1)), 1, 5, .65), .55, .8, 0, .5); c = m.mix(run, c, tuple(x * .35 + .012 for x in col))
    n1 = m.noise(P, 19, 7, .7); s = scratches(m, P, scr); a0 = m.math('MAXIMUM', m.ramp(m.noise(P, 8, 9, .74), .665 - .02 * wear, .685 - .02 * wear, 0, 1), m.mul(s, .75)); a = m.math('MAXIMUM', a0, m.mul(m.ramp(m.edge(.011), .08, .30, 0, kante), m.ramp(n1, .60 - .20 * wear, .68 - .20 * wear))) if kante else a0
    i = m.math('MAXIMUM', m.mul(m.ramp(m.edge(.006), .12, .34, 0, kante), m.ramp(n1, .70 - .22 * wear, .76 - .22 * wear)) if kante else 0.0, m.math('MAXIMUM', m.ramp(m.noise(P, 8, 9, .74), .70 - .02 * wear, .715 - .02 * wear), m.mul(m.ramp(s, .5, .8), .6))); c = m.mix(a, c, primer); c = m.mix(i, c, (.33, .32, .31)); c = m.mix(m.ramp(m.ao(.06), .75, .3, 0, .75), c, (.035, .032, .03)); r = m.fmix(i, m.fmix(a, m.ramp(f, .3, .7, rough - .06, rough + .12), .8), .38); me = m.mul(i, .85); h = m.add(m.mul(f, .18), m.mul(a0, -.6))
    if dust: c, r, me = film(m, P, c, r, me, **k)
    return m.done(c, r, me, height=h, bump=.0007, bevel=bevel)
def stahl(name, col=(.30, .295, .29), rough=.45, met=.85, oil=.4, bevel=.003, dust=True, pol=.6, **k):
    """blanker oder geschwärzter Stahl mit Ölspuren und blank geriebenen Kanten"""
    m = Mat(name); P = m.pos(); b = m.noise(P, 6, 6, .65); f = m.noise(P, 60, 4); c = m.mix(m.ramp(b, .3, .7), col, tuple(x * .55 for x in col)); o = m.ramp(m.noise(m.map(P, (11, 11, 2)), 1, 5, .65), .5, .75, 0, oil); c = m.mix(o, c, (.022, .018, .014)); e = m.mul(m.ramp(m.edge(.006), .10, .35), pol) if pol else 0.0; c = m.mix(e, c, (.60, .585, .56)); c = m.mix(m.ramp(m.ao(.05), .75, .3, 0, .7), c, (.02, .019, .018)); r = m.fmix(e, m.fmix(o, m.ramp(f, .3, .7, rough - .08, rough + .14), .30), .3); me = m.fmix(o, met, .2)
    if dust: c, r, me = film(m, P, c, r, me, **k)
    return m.done(c, r, me, height=m.add(m.mul(f, .3), m.mul(b, .3)), bump=.0005, bevel=bevel)
def matt(name, col, rough=.75, bevel=.002, dust=True, **k):
    m = Mat(name); P = m.pos(); f = m.noise(P, 40, 5); c = m.mix(m.ramp(m.noise(P, 6, 5), .3, .7), col, tuple(x * .6 for x in col)); r = m.ramp(f, .3, .7, rough - .08, rough + .1); me = 0.0
    if dust: c, r, me = film(m, P, c, r, 0.0, **k)
    return m.done(c, r, me, height=f, bump=.0005, bevel=bevel)
def streifen(name, a=(.58, .34, .03), b=(.025, .024, .023), w=.05, **k):
    """Warnschraffur, abgegriffen"""
    m = Mat(name); P = m.pos(); X, Y, Z = m.xyz(P); s = m.math('GREATER_THAN', m.math('FRACT', m.mul(m.add(m.add(X, Y), Z), 1 / (2 * w))), .5); c = m.mix(s, a, b); n1 = m.noise(P, 16, 7, .72); e = m.math('MAXIMUM', m.mul(m.ramp(m.edge(.010), .08, .3), m.ramp(n1, .44, .52)), m.math('MAXIMUM', m.ramp(n1, .60, .63), m.mul(scratches(m, P, .8), .8))); c = m.mix(e, c, (.25, .22, .20)); c, r, me = film(m, P, c, m.fmix(e, .55, .4), m.mul(e, .7), **k); return m.done(c, r, me, height=m.ramp(n1, .60, .63, 0, -1), bump=.0006, bevel=.004)
def bar(name, a, b, w, h, mat, w2=None, h2=None, up=(0, 0, 1)):
    """Vierkantträger zwischen zwei Punkten (ohne Stirnflächen, wenn sie ohnehin stecken)"""
    a = Vector(a); b = Vector(b); d = (b - a).normalized(); x = Vector(up).cross(d); x = (Vector((1, 0, 0)) if x.length < .05 else x.normalized()); y = d.cross(x); v = []
    for p, ww, hh in ((a, w, h), (b, w2 or w, h2 or h)): v += [p + x * sx * ww / 2 + y * sy * hh / 2 for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    return mesh(name, v, [(0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7), (3, 2, 1, 0), (4, 5, 6, 7)], mat)
def prisma(name, prof, x0, x1, mat, bevel=0, taper=None):
    """Profil in (y, z), gegen den Uhrzeigersinn von +x gesehen, über x ausgezogen"""
    bm = bmesh.new(); A = [bm.verts.new((x0, y, z)) for y, z in prof]; B = [bm.verts.new((x1, y, z)) for y, z in prof]; n = len(prof); bm.faces.new(A[::-1]); bm.faces.new(B); [bm.faces.new((A[i], A[(i + 1) % n], B[(i + 1) % n], B[i])) for i in range(n)]
    if bevel: bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bmesh.ops.bevel(bm, geom=bm.edges[:], offset=bevel, segments=1, affect='EDGES')
    return _bm_(name, bm, mat)
def _bm_(name, bm, mat):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); m = bpy.data.meshes.new(name); bm.to_mesh(m); bm.free(); m.materials.append(mat); return link(bpy.data.objects.new(name, m))
def naht(pts, mat, w=.0045, closed=True, up=None):
    """dunkle Fuge auf einer Fläche (nur für das Backen)"""
    P = [Vector(p) for p in pts]; return [cyl('n', P[i], P[(i + 1) % len(P)], w / 2, mat, n=4, cap=False) for i in range(len(P) - (0 if closed else 1))]
def rund(r, n, c, d, a0=0): R = frame(d); return [Vector(c) + R @ Vector((r * math.cos(a0 + k * 6.28318 / n), r * math.sin(a0 + k * 6.28318 / n), 0)) for k in range(n)]
def akku(front='-y'):
    """Batterie des Schürfers: Boden auf z=0, Griff oben, Buchsen nach -y. Liefert (grob, fein)"""
    st = [(stencil('akku_v', '48 V', 90, (226, 220, 204), .085), '-y', (-.075, .165), .9), (stencil('akku_n', 'NORDKOLK', 90, (226, 220, 204), .15), '+x', (0, .13), .85), (stencil('akku_n', 'NORDKOLK', 90, (226, 220, 204), .15), '-x', (0, .13), .85), (stencil('akku_s', 'S-117', 90, (226, 220, 204), .10), '+y', (0, .13), .85)]
    p = lack('akku', PETROL, items=st, wear=.8, amt=.25, z1=.1, top=.6); blk = matt('akku_blk', (.03, .03, .032)); ste = stahl('akku_st', dust=True, amt=.2); red = matt('akku_rot', (.40, .04, .025), .5); mes = stahl('akku_ms', (.60, .38, .14), .35, .9, amt=.2)
    A = [box('a', (.33, .19, .20), (0, 0, .112), p, bevel=.012), box('as', (.345, .205, .022), (0, 0, .011), blk), box('ad', (.345, .205, .020), (0, 0, .205), blk), tube('ag', [(-.10, 0, .21), (-.095, 0, .262), (-.07, 0, .275), (.07, 0, .275), (.095, 0, .262), (.10, 0, .21)], .010, ste, n=6), cyl('ap', (.065, -.094, .10), (.065, -.128, .10), .020, blk, n=8), cyl('ap', (.120, -.094, .10), (.120, -.128, .10), .020, red, n=8)]
    H = [bolts('b', [(x, y, .215) for x in (-.155, 0, .155) for y in (-.085, .085)], (0, 0, 1), .006, ste), bolts('b', [(x, -.0955, z) for x in (-.15, .02, .15) for z in (.04, .185)], (0, -1, 0), .005, ste)] + [box('r', (.012, .006, .13), (x, .096, .11), p) for x in np.linspace(-.13, .13, 9)] + [cyl('ps', (.065, -.12, .10), (.065, -.1295, .10), .010, mes, n=12), cyl('ps', (.120, -.12, .10), (.120, -.1295, .10), .010, mes, n=12), box('lv', (.05, .003, .016), (-.075, -.0955, .075), blk)] + [box('ll', (.008, .003, .010), (-.093 + k * .012, -.0975, .075), matt('akku_l%d' % k, ((.03, .20, .05), (.03, .20, .05), (.10, .09, .07), (.10, .09, .07))[k], .4, dust=False)) for k in range(4)]
    return A, H
PETROL = (.045, .165, .160)
def fein_backen(parts, prefix, orm, samples=(6, 6, 8), ext=.009, maxd=.025, margin=.0022, angle=60, boost=None):
    """parts: [(grobes Objekt, [feine Zusatzteile])]. Entfaltet alle zusammen, backt fein auf grob, liefert Bilder. Teile stehen beim Backen auseinander, damit sie sich nicht beschatten."""
    lo = [o for o, _ in parts]; unwrap(lo, angle=angle, margin=margin, boost=boost); L = []; S = []
    for i, (o, h) in enumerate(parts):
        for q, dst in [(o, L), (o, S)] + [(q, S) for q in h]: d = dup(q, 'x'); d.parent = None; d.matrix_world = Matrix.Identity(4); d.data.transform(Matrix.Translation((i * GAP, 0, 0))); dst.append(d)
        for q in h: bpy.data.objects.remove(q)
    L = join(L, 'grob'); S = join(S, 'fein'); log('backen', ntris(L), 'fein', ntris(S)); hid = [o for o in bpy.context.scene.objects if o not in (L, S)]
    for o in hid: o.hide_render = True
    kw = dict(orm_size=min(orm, SIZE), margin=4, sources=[S], extrusion=ext, maxd=maxd); sm = (2, 2, 2) if QUICK else samples; im = bake([L], prefix, SIZE, passes=('color', 'orm'), samples=sm[:2], **kw)
    for m in Mat.reg.values():   # für die Normalkarte zählt nur die Oberfläche: Farbknoten abklemmen, sonst rechnet Cycles sie mit
        for q in ('Base Color', 'Roughness', 'Metallic', 'Emission Color'): [m.t.links.remove(l) for l in list(m.p.inputs[q].links)]
    im.update(bake([L], prefix, SIZE, passes=('normal',), samples=sm[2:], **kw)); [save(v, f'{TMP}/{prefix}_{k}.png') for k, v in im.items()]
    for o in hid: o.hide_render = False
    bpy.data.objects.remove(L); bpy.data.objects.remove(S); return im
