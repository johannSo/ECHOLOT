"""schuerfer.glb: herrenloser Prospektionsroboter der (erfundenen) Firma Nordkolk, sechs Räder an Schwinge und Wippe, Hydraulikhammer, Horchtrichter aus sechs Blättern.
Blender: vorn = +Y, rechts = +X, Z oben (glTF: vorn = -Z). Knoten: rumpf (Kinder hammer, trichter > halter_i > blatt_i, lampe, batterie, a_schlag, a_lampe), rad_L1..R3, fuss_1..4 (VL, VR, HL, HR).
usage: [PROPS_WORK=..] [THREADS=2] build_schuerfer.py [--quick]"""
from worn import *
s = reset(); W_ = (226, 220, 204); K_ = (20, 20, 20)
ST = [(stencil('firma', 'NORDKOLK', 200, W_, .36), '+x', (-.36, .775), .85), (stencil('firma', 'NORDKOLK', 200, W_, .36), '-x', (-.36, .775), .85), (stencil('sub', 'PROSPEKTION', 90, W_, .36, 'm'), '+x', (-.36, .706), .7), (stencil('sub', 'PROSPEKTION', 90, W_, .36, 'm'), '-x', (-.36, .706), .7),
      (stencil('nr', 'S-117', 200, W_, .17), '+z', (-.17, -.13), .8), (stencil('nr', 'S-117', 200, W_, .13), '-y', (-.225, .78), .85)]
STW = [(stencil('nr2', '117', 260, W_, .15), '+x', (.27, .72), .9), (stencil('nr2', '117', 260, W_, .15), '-x', (.27, .72), .9)]
pt = lack('petrol', PETROL, items=ST, amt=.42, z1=.75, wear=.75); ptw = lack('wange', PETROL, items=STW, amt=.3, z1=.6, wear=.9); sr = streifen('warn', amt=.35, z1=.5, top=.5); fr = stahl('rahmen', (.085, .082, .08), .55, .55, amt=.7, z1=.5, top=.65); st = stahl('stahl', (.30, .295, .285), amt=.5, z1=.4); chrom = stahl('chrom', (.62, .61, .60), .16, 1, oil=.25, amt=.12, top=.1, cav=.2); blk = matt('gummi', (.028, .027, .027), amt=.35, top=.5); fuge = matt('fuge', (.008, .008, .008), .9, dust=False); mes = stahl('messing', (.60, .36, .13), .34, .92, oil=.35, amt=.22, top=.35, cav=.3); mesd = stahl('messing_d', (.34, .20, .08), .5, .8, oil=.7, amt=.1, top=.1)
kab = matt('kabel', (.36, .11, .02), .6, amt=.3, top=.4); glas = matt('glas', (.012, .014, .016), .15, dust=True, amt=.1, top=.3); weiss = matt('schild', (.50, .49, .45), .6, amt=.2, top=.2); kern = [matt('kern%d' % i, c, .85, amt=.2, top=.3) for i, c in enumerate(((.20, .17, .14), (.30, .16, .09), (.10, .095, .09), (.34, .32, .29)))]
blech = lack('blech', PETROL, wear=.9, kante=0, amt=.3, z1=.5, top=.8)   # dünnes Blech: die Kantenprobe schlüge überall an
HY = .275; TZ = .905; TY = .20; AX = 1.315; PITCH = math.radians(7)       # Hammerachse, Oberkante Turm, Drehkranz, Trichterachse
A = []; H = []; add = A.append; fx = H.append; fl = H.extend
# ---- Rahmen, Wanne, Aufbau
for x in (-.235, .235): add(box('lh', (.07, 1.30, .085), (x, -.03, .505), fr))
for y in (.60, .12, -.66): add(box('qt', (.40, .06, .07), (0, y, .505), fr))
HP = [(-.60, .555), (-.045, .555), (.055, .640), (.055, .800), (-.015, .860), (-.565, .860), (-.625, .790), (-.625, .600)]; X = .30
add(prisma('hull', HP, -X, X, pt, bevel=.014)); add(box('unter', (.40, .60, .06), (0, -.31, .53), fr))
for sx in (-1, 1): # Fugen, Klappen, Schrauben, Lüftung an den Flanken
    x = sx * (X + .0005); fl(naht([(x, -.575, .62), (x, -.575, .83), (x, -.145, .83), (x, -.145, .62)], fuge)); fl([bolts('sb', [(x, y, z) for y in (-.558, -.36, -.162) for z in (.637, .815)], (sx, 0, 0), .0075, st), box('kl', (.010, .07, .016), (sx * (X + .004), -.36, .640), st, bevel=.003), box('kl2', (.004, .10, .035), (sx * X, -.36, .640), fuge)])
    for k in range(7): fx(box('lam', (.008, .012, .13), (sx * (X + .001), -.118 + k * .021, .725), fuge)); fx(box('lam2', (.012, .008, .13), (sx * (X + .003), -.107 + k * .021, .725), pt))
# Deck: Klappe, Kühlrippen, Kernkasten mit Bohrkernen, Halter
fl(naht([(-.28, -.18, .8605), (-.05, -.18, .8605), (-.05, .0, .8605), (-.28, .0, .8605)], fuge)); fx(bolts('db', [(x, y, .8605) for x in (-.27, -.06) for y in (-.17, -.01)], (0, 0, 1), .007, st)); fl([box('dl', (.20, .010, .008), (.16, -.165 + k * .022, .862), fuge) for k in range(8)])
add(box('kk', (.44, .20, .030), (0, -.42, .872), fr))
for y in (-.515, -.325): add(box('kr', (.44, .012, .075), (0, y, .915), fr))
for i, (y, m, x0, x1) in enumerate(((-.488, 0, -.205, .205), (-.442, 1, -.205, .205), (-.396, None, -.205, -.02), (-.352, 2, -.205, .205))):
    add(cyl('kr', (x0, y, .912), (x1, y, .912), .021, kern[m] if m is not None else kern[3], n=8))
    fl([lathe('kb', [(.0225, -.008), (.0225, .008)], 14, st, loc=(x, y, .912), axis=(1, 0, 0)) for x in (x0 + .02, x1 - .02)])
# Batterieträger hinten
add(box('bt', (.38, .20, .018), (0, -.735, .535), fr)); [add(bar('bh', (x, -.62, .60), (x, -.83, .545), .016, .03, fr)) for x in (-.182, .182)]
# ---- Turm: zwei Wangen, Hydraulikzylinder, Speicher, Drehkranz
WP = [(.03, .47), (.52, .47), (.52, .56), (.395, .885), (.10, .885), (.03, .78)]
for sx in (-1, 1): add(prisma('wa', WP, sx * .175 - .007, sx * .175 + .007, ptw)); x = sx * .1825; fl(naht([(x, .05, .50), (x, .50, .50), (x, .50, .555), (x, .385, .87), (x, .11, .87), (x, .05, .775)], ptw, .010)); fx(bolts('wb', [(x, y, .495) for y in (.09, .19, .36, .46)] + [(x, y, .865) for y in (.13, .25, .37)], (sx, 0, 0), .010, st)); fl([lathe('wl', [(.030, .001), (.036, .003), (.042, .001)], 20, st, loc=(x, y, .60), axis=(sx, 0, 0)) for y in (.12, .43)] + [lathe('wd', [(0, .0012), (.030, .0012)], 20, fuge, loc=(x, y, .60), axis=(sx, 0, 0)) for y in (.12, .43)])
add(box('dp', (.38, .325, .020), (0, .247, .895), ptw)); add(box('vq', (.34, .012, .09), (0, .50, .53), sr)); add(box('vq2', (.34, .012, .07), (0, .425, .80), fr))
add(lathe('zyl', [(.040, .535), (.092, .54), (.092, .575), (.072, .58), (.072, .80), (.088, .805), (.088, .84), (.03, .885)], 12, st, loc=(0, HY, 0))); fx(bolts('zb', rund(.082, 8, (0, HY, .5745), (0, 0, 1)), (0, 0, 1), .009, st)); fx(bolts('zb', rund(.080, 8, (0, HY, .8395), (0, 0, 1)), (0, 0, 1), .008, st))
for x in (-.122, .122): add(lathe('sp', [(0, .60), (.034, .612), (.036, .64), (.036, .80), (.014, .85)], 8, mes if x > 0 else sr, loc=(x, HY + .07, 0)))
for x in (-.115, .115): add(cyl('fs', (x, HY, .385), (x, HY, .56), .013, chrom, n=6))
add(lathe('fr', [(.106, .385), (.135, .385), (.135, .410), (.106, .410)], 14, fr, loc=(0, HY, 0)))
add(lathe('dk', [(.115, .900), (.115, .925), (.085, .932), (.075, .945)], 14, fr, loc=(0, TY, 0))); fx(bolts('dkb', rund(.100, 10, (0, TY, .928), (0, 0, 1)), (0, 0, 1), .007, st))
# Schläuche und Kabel
for p, m, r in (([(.20, .05, .70), (.225, .13, .77), (.18, .22, .80), (.09, .26, .77), (.07, .275, .74)], blk, .013), ([(-.20, .05, .67), (-.24, .14, .69), (-.21, .24, .66), (-.12, .28, .62), (-.07, .275, .62)], blk, .013), ([(.10, -.01, .855), (.12, .02, .93), (.11, .07, .965), (.09, .13, .94), (.075, .18, .925)], kab, .009), ([(-.29, -.58, .62), (-.36, -.52, .52), (-.36, -.40, .47), (-.33, -.32, .45)], kab, .008), ([(.29, -.10, .59), (.335, .06, .55), (.325, .30, .52), (.29, .52, .44)], blk, .009)): add(tube('sl', p, r, m, n=5, sub=2))
# Stoßstange, toter Scheinwerfer, Zughaken, Probenarm, Stützenhülsen
add(box('st', (.62, .055, .055), (0, .665, .53), sr)); add(lathe('sw', [(.0, -.05), (.04, -.045), (.056, 0), (.060, .02), (.052, .02), (.048, .008), (0, .012)], 12, None, loc=(.115, .635, .625), axis=(0, 1, .12))); q = A[-1]; q.data.materials.append(fr); q.data.materials.append(glas); [setattr(p, 'material_index', 1) for p in q.data.polygons if (Vector(p.center) - Vector((.115, .635, .625))).dot(Vector((0, 1, .12)).normalized()) > .005 and (Vector(p.center) - Vector((.115, .64, .625))).length < .042]; add(box('swh', (.02, .03, .06), (.115, .62, .575), fr))
add(tube('zh', [(-.10, .69, .52), (-.10, .735, .52), (-.10, .75, .545), (-.10, .73, .57)], .012, st, n=4)); add(cyl('pr', (-.19, .56, .60), (-.19, .80, .60), .024, st, n=7)); add(cyl('pr2', (-.19, .80, .60), (-.19, .87, .60), .017, chrom, n=7, r2=.021)); add(box('prh', (.03, .08, .10), (-.19, .60, .56), fr))
FT = [(-.245, .665), (.245, .665), (-.255, -.715), (.255, -.715)]
for x, y in FT: add(lathe('hu', [(.024, .355), (.036, .355), (.036, .70), (.030, .72), (0, .725)], 8, ptw, loc=(x, y, 0))); fl([lathe('hr', [(.0365, z - .010), (.041, z - .008), (.041, z + .008), (.0365, z + .010)], 16, st, loc=(x, y, 0)) for z in (.37, .69)])
for x, y in FT[2:]: add(box('hh', (.05, .10, .06), (x, y + .06, .60), fr))
# ---- Fahrwerk: Schwinge vorn, Wippe hinten
WH = [.58, -.03, -.62]; WX = .505; WZ = .20; J = .372
for sx in (-1, 1):
    x = sx * J; P0 = (x, -.02, .56); PB = (x, -.325, .415); add(cyl('ax', (sx * .20, -.02, .56), (sx * .405, -.02, .56), .034, st, n=10)); add(bar('r1', P0, (x, .54, .37), .034, .075, pt, h2=.05)); add(bar('r1b', (x, .53, .385), (x, WH[0], .17), .034, .055, pt, up=(0, 1, 0))); add(bar('r2', P0, PB, .034, .075, pt, h2=.055)); add(cyl('pb', (sx * .34, -.325, .415), (sx * .402, -.325, .415), .032, st, n=10))
    for y in WH[1:]: add(bar('w1', PB, (x, y + (.03 if y < -.3 else -.03), .345), .030, .055, fr, h2=.045)); add(bar('w2', (x, y + (.035 if y < -.3 else -.035), .355), (x, y, .17), .030, .050, fr, up=(0, 1, 0)))
    for y in WH: add(cyl('nb', (sx * .345, y, WZ), (sx * .43, y, WZ), .038, st, n=8)); fx(bolts('nbb', rund(.026, 5, (sx * .345, y, WZ), (-sx, 0, 0)), (-sx, 0, 0), .006, chrom))
    fx(bolts('axb', rund(.022, 6, (sx * .405, -.02, .56), (sx, 0, 0)), (sx, 0, 0), .006, chrom)); fx(bolts('axb', rund(.02, 6, (sx * .402, -.325, .415), (sx, 0, 0)), (sx, 0, 0), .006, chrom))
    # Kotblech, links vorn verbogen
    d = .05 if sx < 0 else 0; add(mesh('kb', [Vector((sx * a, y, z)) for a, dz in ((.315, 0), (.575, -.005)) for y, z in ((.115, .468 + dz), (-.02, .492 + dz), (-.62, .492 + dz), (-.80, .462 + dz - d * (a > .5) * 1.2))] + [Vector((sx * .575, y, z)) for y, z in ((.10, .435), (-.02, .455), (-.62, .455), (-.79, .425 - d))], [(0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (4, 5, 9, 8), (5, 6, 10, 9), (6, 7, 11, 10)], blech)); o = A[-1]; o.data.materials.append(sr); [setattr(p, 'material_index', 1) for p in o.data.polygons if p.index > 2]; bm = bmesh.new(); bm.from_mesh(o.data); g = bmesh.ops.solidify(bm, geom=bm.faces[:], thickness=.006); bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.to_mesh(o.data); bm.free(); add(bar('kh', (sx * .29, -.30, .56), (sx * .40, -.30, .49), .03, .02, fr))
# Kabeltrommel links, Gasflasche rechts auf dem Kotblech
add(lathe('kt', [(0, -.045), (.075, -.045), (.075, -.035), (.050, -.033), (.054, 0), (.050, .033), (.075, .035), (.075, .045), (0, .045)], 10, None, loc=(-.385, -.46, .575), axis=(1, 0, 0))); q = A[-1]; q.data.materials.append(fr); q.data.materials.append(kab); [setattr(p, 'material_index', 1) for p in q.data.polygons if abs(p.center.x + .385) < .034]
add(lathe('gf', [(0, -.17), (.035, -.165), (.045, -.145), (.045, .12), (.030, .155), (.014, .165), (.014, .19), (0, .19)], 10, mes, loc=(.365, -.45, .545), axis=(0, 1, 0))); fl([lathe('gb', [(.0455, y), (.050, y + .002), (.050, y + .018), (.0455, y + .02)], 20, fr, loc=(.365, -.45, .545), axis=(0, 1, 0)) for y in (-.11, .07)])
# Peitschenantenne, leicht geknickt; Lampenfuß mit Schutzkorb
add(tube('an', [(.245, -.55, .855), (.245, -.553, 1.10), (.235, -.575, 1.36), (.205, -.62, 1.60)], [.009, .006, .005, .003], blk, n=4)); add(lathe('anf', [(.022, .855), (.020, .89), (.008, .91)], 8, fr, loc=(.245, -.55, 0)))
LP = Vector((-.315, .335, .985)); add(tube('lh', [(-.18, .335, .80), (-.27, .335, .81), (LP.x, LP.y, .85), (LP.x, LP.y, .945)], .013, fr, n=5)); add(lathe('lf', [(.013, .925), (.054, .935), (.054, .952), (.044, .956)], 12, fr, loc=(LP.x, LP.y, 0)))
for k in range(2): a = k * 1.5708 + .785; e = Vector((math.cos(a), math.sin(a), 0)); add(tube('lk', [LP + e * .052 + Vector((0, 0, -.035)), LP + e * .054 + Vector((0, 0, .035)), LP + e * .030 + Vector((0, 0, .066)), LP - e * .030 + Vector((0, 0, .066)), LP - e * .054 + Vector((0, 0, .035)), LP - e * .052 + Vector((0, 0, -.035))], .0036, st, n=3, cap=False))
fl([box('inv', (.085, .0016, .036), (-.205, .0565, .735), weiss)] + [box('bc', (w, .002, .016), (-.240 + q, .0568, .741), fuge) for q, w in zip(np.cumsum([0, .005, .004, .006, .003, .005, .006, .004, .003, .006, .005, .004, .006, .005, .004]), [.002, .001, .003, .001, .002, .003, .001, .001, .002, .003, .001, .002, .001, .003, .002])] + [box('bt', (.06, .002, .004), (-.207, .0568, .725), fuge)]); fl([box('ts', (.10, .002, .05), (.22, .0575, .73), weiss), box('ts2', (.05, .002, .05), (.10, .0575, .73), glas)]); rumpf = join(A, 'rumpf'); hr = H
# ---- Hammer (Ruhelage: Unterkante 0,33 m)
A = [cyl('ko', (0, 0, .195), (0, 0, .52), .030, chrom, n=10), lathe('ha', [(0, 0), (.060, 0), (.092, .022), (.096, .05), (.096, .150), (.080, .185), (.045, .200), (0, .200)], 14, stahl('hammer', (.24, .235, .23), .4, .9, amt=.55, z1=.12, top=.3, pol=1))]
H = [lathe('hr', [(.0965, .062), (.0975, .064), (.0975, .108), (.0965, .110)], 32, streifen('warn2', w=.03, amt=.3))] + [box('hn', (.016, .016, .006), (.03 * i, .03 * j, 0), st) for i in (-1, 0, 1) for j in (-1, 0, 1)]
hammer = join(A, 'hammer'); hh = H
# ---- Fuß (Ruhelage: Unterkante 0,16 m)
A = [cyl('fs', (0, 0, .03), (0, 0, .43), .019, chrom, n=6, cap=False), lathe('ft', [(0, 0), (.066, 0), (.088, .012), (.088, .022), (.045, .042), (.028, .072)], 11, fr)]; fuss = join(A, 'fuss'); hf = [bolts('fb', rund(.066, 6, (0, 0, .0325), (0, 0, 1)), (0, 0, 1), .007, st)]
# ---- Rad um x, Außenseite +x: gewalzter Reifen, Speichenscheibe, Radnabe, Stollen
rst = stahl('rad', (.135, .13, .125), .55, .75, oil=.25, amt=.75, z0=-9, z1=-8, top=0, cav=.9, pol=1); N = 14
A = [lathe('re', [(.0, .060), (.038, .058), (.046, .024), (.140, .006), (.158, .080), (.182, .080), (.182, -.080), (.158, -.080), (.140, -.014), (.0, -.018)], N, rst, axis=(1, 0, 0))]; v = []; f = []
for k in range(N):
    a = (k + .5) * 6.28318 / N; e = Vector((0, math.cos(a), math.sin(a))); t = Vector((0, -math.sin(a), math.cos(a))); b = len(v)
    for r, w in ((.174, .011), (.200, .006)): v += [e * r + t * (w * j) + Vector((.082 * i, 0, 0)) for i, j in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    f += [tuple(b + q for q in p) for p in ((7, 6, 5, 4), (4, 5, 1, 0), (5, 6, 2, 1), (6, 7, 3, 2), (7, 4, 0, 3))]
A.append(mesh('gr', v, f, rst)); radR = join(A, 'rad'); hw = []
for k in range(6): a = k * 1.0472; c = Vector((0, .093 * math.cos(a), .093 * math.sin(a))); [hw.append(lathe('sl', [(0, .0012), (.026, .0012), (.029, .004), (.033, .0002)], 14, None, loc=c + Vector((x, 0, 0)), axis=(d, 0, 0))) or hw[-1].data.materials.append(fuge) or hw[-1].data.materials.append(rst) or [setattr(p, 'material_index', 1) for p in hw[-1].data.polygons if (Vector(p.center) - c - Vector((x, 0, 0))).yz.length > .0262] for x, d in ((.0155, 1), (-.0175, -1))]
hw += [bolts('ra', rund(.024, 5, (.0585, 0, 0), (1, 0, 0)), (1, 0, 0), .0065, chrom), lathe('rc', [(.012, .0595), (.012, .064), (0, .065)], 12, mes, axis=(1, 0, 0)), bolts('rb', rund(.170, 14, (.0803, 0, 0), (1, 0, 0)), (1, 0, 0), .005, st)]
# ---- Trichter: Drehkranz, geschwungenes Hörrohr, Schalltrichter mit Mikrofonsieb. Achse = +y, um PITCH angehoben; Ursprung auf dem Drehkranz
A = []; H = []; add = A.append; CZ = AX - TZ - .04; TO = Vector((0, TY, TZ + .04)); HO = .095; D = Vector((0, math.cos(PITCH), math.sin(PITCH))); UP = Vector((0, -math.sin(PITCH), math.cos(PITCH))); C0 = Vector((0, 0, CZ)); ax = lambda t, u=0, x=0: C0 + D * t + UP * u + Vector((x, 0, 0)); R0 = .112
add(lathe('tk', [(.0, .028), (.050, .026), (.070, .012), (.070, -.004)], 14, fr)); add(tube('ro', [(0, .0, .02), (0, -.015, .09), (0, -.085, .15), (0, -.165, .20), (0, -.205, .285), tuple(ax(-.175, -.018)), tuple(ax(-.10)), tuple(ax(-.035)), tuple(ax(.02))], [.030, .031, .032, .034, .037, .041, .046, .054, .060], mes, n=8, sub=2, cap=False))
TR = [(.060, .0), (.066, .02), (.078, .045), (.095, .068), (.1135, .080), (.1155, .092), (.090, .072), (.070, .046), (.058, .021), (0, .020)]; add(lathe('tr', TR, 16, None, loc=C0, axis=D)); q = A[-1]; q.data.materials.append(mes); q.data.materials.append(mesd); q.data.materials.append(fuge)
for p in q.data.polygons: c = Vector(p.center) - C0; t = c.dot(D); r = (c - D * t).length; p.material_index = 2 if r < .055 and t > .01 else 1 if t > .02 and Vector(p.normal).dot(c - D * t) < 0 else 0
add(bar('ga', (0, -.01, .02), tuple(ax(-.03, -.045)), .05, .035, fr, w2=.075)); add(box('vv', (.09, .12, .075), (0, -.165, .365 + .02), pt, bevel=0)); H += [bolts('vvb', [(sx * .0455, -.165 + y, .385 + z) for sx in (1,) for y in (-.05, .05) for z in (-.028, .028)], (1, 0, 0), .005, st), box('vl', (.05, .003, .03), (0, -.2255, .39), weiss)]; add(tube('vk', [(.03, -.21, .355), (.045, -.25, .28), (.055, -.20, .13), (.05, -.06, .03)], .007, kab, n=5, sub=2))
for k in range(6): a = math.radians(60 * k); e = Vector((math.sin(a), 0, 0)) + UP * math.cos(a); t = Vector((math.cos(a), 0, 0)) - UP * math.sin(a); add(bar('gl', C0 + D * (HO - .030) + e * (R0 + .004), C0 + D * (HO + .010) + e * (R0 + .008), .050, .016, fr, up=e)); H.append(cyl('glb', C0 + D * HO + e * (R0 + .012) - t * .026, C0 + D * HO + e * (R0 + .012) + t * .026, .007, chrom, n=10))
H += [cyl('ms', ax(.0205, -.056 + .014 * k, -math.sqrt(max(.0, .056 ** 2 - (-.056 + .014 * k) ** 2))), ax(.0205, -.056 + .014 * k, math.sqrt(max(.0, .056 ** 2 - (-.056 + .014 * k) ** 2)) + 1e-4), .0016, mes, n=6) for k in range(1, 8)] + [cyl('ms', ax(.0207, -math.sqrt(max(.0, .056 ** 2 - (-.056 + .014 * k) ** 2)), -.056 + .014 * k), ax(.0207, math.sqrt(max(.0, .056 ** 2 - (-.056 + .014 * k) ** 2)) + 1e-4, -.056 + .014 * k), .0016, mes, n=6) for k in range(1, 8)]
H += [lathe('rm', [(r, -.004), (r + .005, 0), (r, .004)], 20, mes, loc=c, axis=d) for r, c, d in ((.035, (0, -.165, .20), (0, -.75, .6)), (.0555, tuple(ax(-.02)), D))]
trichter = join(A, 'trichter'); ht = H
# ---- Blatt (geschlossen; Scharnier = lokales x durch den Ursprung, Länge nach +y, außen +z)
LEN = .335; NS, NW = 7, 7; RS = np.interp(np.linspace(0, 1, NS), [0, .17, .4, .6, .78, .9, 1], [R0, .122, .134, .146, .147, .134, .090]); HA = np.radians(np.interp(np.linspace(0, 1, NS), [0, .2, .45, .7, .9, 1], [42, 66, 82, 87, 84, 66]))
def blatt(sg):
    v = []
    for i in range(NS):
        y = LEN * (i / (NS - 1)) ** .94
        for j in range(NW): q = 2 * j / (NW - 1) - 1; a = q * HA[i]; w = float(smooth(0, .65, i / (NS - 1))); r = RS[i] + (.020 * q + .004 * q * q) * w + sg * .0022; v.append((r * math.sin(a), y, r * math.cos(a) - R0))
    return v
vo, vi = blatt(1), blatt(-1); n = len(vo); q = lambda i, j: i * NW + j; f = [(q(i, j), q(i, j + 1), q(i + 1, j + 1), q(i + 1, j)) for i in range(NS - 1) for j in range(NW - 1)]; fi = [tuple(n + k for k in p[::-1]) for p in f]; rim = [q(0, j) for j in range(NW)] + [q(i, NW - 1) for i in range(1, NS)] + [q(NS - 1, j) for j in range(NW - 2, -1, -1)] + [q(i, 0) for i in range(NS - 2, 0, -1)]; fr_ = [(rim[k], n + rim[k], n + rim[(k + 1) % len(rim)], rim[(k + 1) % len(rim)]) for k in range(len(rim))]
bl_ = lack('blatt', PETROL, wear=1.0, amt=.22, z0=-9, z1=-8, top=.35, scr=.55, kante=0); mesi = stahl('messing_i', (.56, .37, .15), .34, .92, oil=.6, pol=0, amt=.20, z0=-9, z1=-8, top=0, cav=.2); b = mesh('blatt', vo + vi, f + fi + fr_, bl_); b.data.materials.append(mesi)
bm = bmesh.new(); bm.from_mesh(b.data); bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.to_mesh(b.data); bm.free()
for p in b.data.polygons: p.material_index = 0 if p.index < len(f) else 1
smooth_angle(b, 50); hb = []
for sg, m in ((1, bl_), (-1, mesi)):   # Mittelrippe und umgebördelter Rand, nur in der Normalkarte
    V = [Vector(p) for p in (vo if sg > 0 else vi)]; hb.append(tube('mr', [V[q(i, 3)] for i in range(NS)], [.0045] * (NS - 1) + [.001], m, n=6, sub=3)); E = [V[k] for k in rim]; ce = sum(E, Vector()) / len(E); hb.append(tube('bo', [p.lerp(ce, .025) for p in E], .0032, mes, n=6, closed=True))
    for j in (1, 5): hb.append(tube('sr', [V[q(i, j)] for i in range(1, NS - 1)], .0022, m, n=5, sub=2))
blatt_ = b
# ---- Batterie
A, H = akku(); akk = join(A, 'batterie'); ha = H
parts = [(rumpf, hr), (hammer, hh), (fuss, hf), (radR, hw), (trichter, ht), (blatt_, hb), (akk, ha)]; cnt = dict(rumpf=1, hammer=1, fuss=4, rad=6, trichter=1, blatt=6, batterie=1)
[log(o.name, ntris(o), 'x', cnt[o.name]) for o, _ in parts]; log('Dreiecke', sum(ntris(o) * cnt[o.name] for o, _ in parts) + 132)
if '--count' in sys.argv: sys.exit()
FORM = '--form' in sys.argv   # nur die Form ansehen: nichts backen, nichts ausliefern
if FORM: [bpy.data.objects.remove(q) for _, h in parts for q in h]; FM = {}; [setattr(sl, 'material', FM.setdefault(sl.material.name, pbr('f_' + sl.material.name, base=(*((.5, .3, .1) if 'messing' in sl.material.name else PETROL if sl.material.name in ('petrol', 'wange', 'blatt', 'akku') else (.12, .12, .12)), 1), rough=.5, metal=.6 if 'messing' in sl.material.name else 0, double=True))) for o, _ in parts for sl in o.material_slots]
else: im = fein_backen(parts, 'schuerfer', 1024, boost=dict(petrol=1.15, wange=1.1, blatt=1.2, messing=1.1, rad=.8, rahmen=.75, gummi=.7, chrom=.6, fuge=.5)); objs = [o for o, _ in parts]; assign(objs, pbr('schuerfer', im['color'], im['orm'], im['normal'])); drop_uv(objs)
# ---- Zusammenbau
def setz(o, name, loc, parent=None, twin=None):
    if twin is not None: o = link(bpy.data.objects.new(name, o.data))
    o.name = name; o.location = loc; o.parent = parent; return o
rumpf.name = 'rumpf'; setz(hammer, 'hammer', (0, HY, .33), rumpf); setz(akk, 'batterie', (0, -.735, .545), rumpf); setz(trichter, 'trichter', TO, rumpf)
radL = dup(radR, 'radL'); radL.data.transform(Matrix.Rotation(math.pi, 4, 'Z'))
for i, y in enumerate(WH): setz(radR, f'rad_R{i + 1}', (WX, y, WZ), None, i or None); setz(radL, f'rad_L{i + 1}', (-WX, y, WZ), None, i or None)
for i, (x, y) in enumerate(FT): setz(fuss, f'fuss_{i + 1}', (x, y, .16), None, i or None)
for k in range(6): a = math.radians(60 * k); e = Vector((math.sin(a), 0, 0)) + UP * math.cos(a); h = empty(f'halter_{k}', C0 + D * HO + e * R0, Matrix((D.cross(e), D, e)).transposed(), trichter); setz(blatt_, f'blatt_{k}', (0, 0, 0), h, k or None)
lm = lathe('lampe', [(.042, -.030), (.043, .012), (.036, .036), (.020, .052), (0, .056)], 12); setz(lm, 'lampe', LP, rumpf); assign([lm], pbr('lampe', base=(.42, .40, .36, 1), rough=.28)); empty('a_lampe', LP, parent=rumpf); empty('a_schlag', (0, HY, 0), parent=rumpf); empty('a_horn', C0 + D * (HO + .15), parent=trichter)
if not FORM: export('schuerfer', tex=SIZE, q=88, nq=90, sizes=dict(schuerfer_normal=min(SIZE, 2048)))
if '--render' in sys.argv:   # Formprobe ohne Browser: offen von vorn, zu von der Seite
    for n, w, c, l in (('offen', 70, (-1.5, 2.9, 1.5), (0, 0, .95)), ('zu', 0, (2.4, 1.9, 1.35), (0, .1, .95))):
        for k in range(6): bpy.data.objects[f'blatt_{k}'].rotation_euler.x = math.radians(w)
        render(f'{TMP}/schuerfer_{n}.png', c, l, fov=38, world=(.05, .05, .055), size=(800, 640), spp=12)
