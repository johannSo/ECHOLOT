"""knocker.glb: seismic thumper 'Klopfer' (tripod, ~1.4 m). clip "knock" 1.6 s loop: motor lifts the hammer, release, impact at t=0.90 s, rebound."""
from hard import *
QUICK = '--quick' in sys.argv; SIZE = int(os.environ.get('PROPS_SIZE', 1024)); s = reset()
K = (24, 24, 24, 255); W_ = (232, 226, 212, 255)
rows = dict(id=dict(rect=(0, 0, 640, 150), text=[('KLOPFER', 140, 10, -14, 'b', W_)]), sub=dict(rect=(0, 156, 640, 60), text=[('Seismische Quelle  12 kg  0,8 m', 34, 10, 6, 'm', W_)]), warn=dict(rect=(650, 0, 370, 216), fill=(214, 160, 40, 255), border=K, bw=6, text=[('SCHLAGWERK', 66, 20, 6, 'b', K), ('Hände weg', 36, 20, 88, 'm', K), ('bei Betrieb', 36, 20, 136, 'm', K)]), ein=dict(rect=(0, 224, 300, 90), text=[('EIN', 80, 10, -6, 'b', W_)]), aus=dict(rect=(310, 224, 300, 90), text=[('AUS', 80, 10, -6, 'b', W_)]), strip=dict(rect=(0, 330, 1024, 60), fill=(222, 170, 48, 255), stripes=K))
LB = TMP + '/knock_labels.png'; U = label_sheet(LB, rows, 1024, 400)
from build_mats import tita, paint
al = tita('alu', (.46, .46, .46), .4, .85, .1); tid = tita('dark', (.20, .20, .20), .5, .8, .1); org = paint('orange', (.60, .20, .05), .48, wear=.45); wh = paint('white', (.60, .585, .54), .5, wear=.3); blk = tita('blk', (.03, .03, .032), .55, .1, .1); ch = tita('chrome', (.62, .62, .62), .16, 1.0, .05); red = paint('red', (.45, .045, .03), .45); lab = labelmat('lab', LB, dust=False, base=(.60, .20, .05), fade=.04); foilm = mli('foil', scale=14, bump=.010, dust=False); cab = plain('cab', (.42, .17, .05), .45); dish = plain('sol', (.02, .022, .035), .2)
A = []; add = A.append
# base foot: guide tube ends above a strike plate resting on the ice, with four ice spikes
add(lathe('plate', [(0, .045), (.10, .045), (.13, .035), (.19, .028), (.20, .015), (.19, 0), (0, -.004)], 36, tid)); [add(cyl('sp', (.165 * math.cos(a), .165 * math.sin(a), .03), (.17 * math.cos(a), .17 * math.sin(a), -.07), .008, al, n=8, r2=.002)) for a in np.arange(4) * 1.5708 + .4]; add(bolts('pb', [(.165 * math.cos(a), .165 * math.sin(a), .029) for a in np.arange(8) * .7854], (0, 0, 1), .008, al))
rods = [(.105 * math.cos(a), .105 * math.sin(a)) for a in np.arange(3) * 2.0944 + .52]
for x, y in rods: add(cyl('rod', (x, y, .04), (x, y, 1.02), .0095, ch, n=12)); add(lathe('rc', [(.0, .03), (.017, .03), (.017, 0), (0, 0)], 12, tid, loc=(x, y, .04)))
for z in (.36, .74): add(lathe('gd', [(.088, z), (.088, z + .018), (.130, z + .018), (.130, z)], 36, al)); [add(lathe('gb', [(.010, -.006), (.019, -.006), (.019, .026), (.010, .026)], 14, tid, loc=(x, y, z))) for x, y in rods]
# drive head
add(lathe('hd', [(0, 1.0), (.145, 1.0), (.155, 1.012), (.155, 1.030), (.145, 1.04), (.125, 1.045), (.125, 1.24), (.145, 1.25), (.145, 1.275), (.120, 1.29), (0, 1.295)], 44, org)); add(bolts('hb', [(.150 * math.cos(a), .150 * math.sin(a), 1.04) for a in np.arange(12) * .5236], (0, 0, 1), .007, al)); add(cyl('mot', (0, 0, 1.29), (0, 0, 1.36), .055, tid, n=24)); [add(lathe('mf', [(.055, 1.30 + k * .012), (.066, 1.30 + k * .012), (.066, 1.305 + k * .012), (.055, 1.305 + k * .012)], 24, tid)) for k in range(4)]
add(tube('hdl', [(-.09, 0, 1.285), (-.09, 0, 1.36), (-.05, 0, 1.40), (.05, 0, 1.40), (.09, 0, 1.36), (.09, 0, 1.285)], .011, blk, n=10, sub=4)); add(lathe('grip', [(.0145, -.045), (.0155, -.03), (.0155, .03), (.0145, .045)], 14, blk, loc=(0, 0, 1.401), axis=(1, 0, 0)))
# legs: telescopic, hinged on the head, braced to the lower guide, crampon feet
for i in range(3):
    a = i * 2.0944 + 1.5708; d = Vector((math.cos(a), math.sin(a), 0)); h = d * .150 + Vector((0, 0, 1.02)); f = d * .66 + Vector((0, 0, .02)); m1 = h.lerp(f, .55); u_ = (f - h).normalized(); side = Vector((-d.y, d.x, 0))
    add(box('hin', (.05, .06, .07), tuple(h + d * .012), al, rot=(0, 0, a), bevel=.006)); add(cyl('hp', h + d * .02 - side * .036, h + d * .02 + side * .036, .010, tid, n=10)); add(cyl('l1', h + d * .02, m1, .019, al, n=16)); add(cyl('l2', m1 - u_ * .06, f, .013, ch, n=14)); add(lathe('cl', [(.019, -.03), (.026, -.026), (.026, .02), (.019, .026)], 16, blk, loc=m1, axis=u_)); add(tube('cll', [m1 + side * .026, m1 + side * .042 - u_ * .015, m1 + side * .040 - u_ * .05], .005, red, n=6, sub=3)); add(lathe('ft', [(0, .045), (.018, .04), (.022, .025), (.050, .012), (.052, .0), (0, -.004)], 18, tid, loc=f - Vector((0, 0, .015)))); [add(cyl('fs', f + Vector((.036 * math.cos(q), .036 * math.sin(q), -.005)), f + Vector((.040 * math.cos(q), .040 * math.sin(q), -.055)), .0055, al, n=6, r2=.001)) for q in np.arange(3) * 2.094 + a]; add(cyl('br', d * .128 + Vector((0, 0, .749)), h.lerp(f, .42), .0065, tid, n=8))
# electronics box on the front leg pair, solar/antenna mast, cables, sensor
bx = Vector((0, -.165, .885)); add(box('box', (.20, .075, .17), tuple(bx), wh, bevel=.010, seg=2)); add(box('boxb', (.185, .02, .155), tuple(bx + Vector((0, .045, 0))), foilm, bevel=.006)); yq = bx.y - .038
add(box('pan', (.165, .006, .135), tuple(bx + Vector((0, -.038, 0))), blk, bevel=.003)); add(bolts('pnb', [bx + Vector((x, -.041, z)) for x in (-.074, .074) for z in (-.058, .058)], (0, -1, 0), .005, al)); labk = labelmat('labk', LB, dust=False, base=(.03, .03, .032), fade=.02)
add(decal('e', U['ein'], .040, .012, tuple(bx + Vector((.030, -.0415, .052))), FACE['-y'], labk)); add(decal('a', U['aus'], .040, .012, tuple(bx + Vector((.030, -.0415, -.042))), FACE['-y'], labk)); add(decal('w', U['warn'], .062, .036, tuple(bx + Vector((-.042, -.0415, -.034))), FACE['-y'], labk)); add(lathe('swb', [(.019, 0), (.019, .006), (.012, .009), (0, .009)], 18, al, loc=tuple(bx + Vector((.030, -.041, .004))), axis=(0, -1, 0))); add(lathe('indb', [(.013, 0), (.013, .006), (.009, .008), (.008, .003)], 16, al, loc=tuple(bx + Vector((-.042, -.041, .030))), axis=(0, -1, 0)))
[add(cyl('bbr', bx + Vector((x, .04, .05)), (x * .8, -.13, 1.012), .007, al, n=8)) for x in (-.07, .07)]; add(cyl('bbr', bx + Vector((0, .04, -.05)), (0, -.105, .755), .007, al, n=8))
def wrap(key, a0, wa, z0, z1, r_, m, nx=14):
    x0, y0, x1, y1 = U[key]; v = []; f = []; uv = []
    for i in range(nx + 1): a = a0 + wa * (i / nx - .5); v += [(r_ * math.cos(a), r_ * math.sin(a), z0), (r_ * math.cos(a), r_ * math.sin(a), z1)]
    for i in range(nx): f.append((2 * i, 2 * i + 2, 2 * i + 3, 2 * i + 1)); u0 = x0 + (x1 - x0) * i / nx; u1 = x0 + (x1 - x0) * (i + 1) / nx; uv += [(u0, y0), (u1, y0), (u1, y1), (u0, y1)]
    add(mesh('w' + key, v, f, m, uv=uv))
for a in (-1.5708, 1.5708): wrap('id', a, 2.0, 1.150, 1.208, .1258, lab); wrap('sub', a, 1.9, 1.120, 1.142, .1258, lab)
wrap('strip', 0, 6.2831, 1.052, 1.070, .1258, lab, 40); wrap('strip', 0, 6.2831, .3615, .376, .1305, lab, 40)
add(cyl('am', (.10, .06, 1.28), (.10, .06, 1.62), .005, al, n=8, r2=.003)); add(lathe('amb', [(0, .03), (.012, .03), (.016, 0), (0, 0)], 12, blk, loc=(.10, .06, 1.28))); add(box('spv', (.17, .11, .008), (-.02, .11, 1.345), al, rot=(-.55, 0, 0), bevel=.002)); add(mesh('spc', [Vector((-.02, .11, 1.345)) + Euler((-.55, 0, 0)).to_matrix() @ Vector((x, y, .0048)) for x, y in ((-.08, -.05), (.08, -.05), (.08, .05), (-.08, .05))], [(0, 1, 2, 3)], dish)); add(cyl('sps', (-.02, .09, 1.29), (-.02, .108, 1.34), .008, al, n=8))
add(tube('c1', [bx + Vector((-.06, .02, -.085)), bx + Vector((-.065, .03, -.15)), (-.10, -.135, .66), (-.115, -.10, .50), (-.12, -.09, .37), (-.125, -.13, .18), (-.17, -.22, .015), (-.42, -.38, .008), (-.75, -.30, .008)], .0065, cab, n=6, sub=6)); add(tube('c2', [bx + Vector((.06, .02, .085)), bx + Vector((.075, .02, .13)), (.10, -.10, 1.10), (.11, -.09, 1.20), (.06, -.05, 1.30)], .007, blk, n=6, sub=6)); add(lathe('geo', [(0, .07), (.03, .065), (.045, .05), (.045, .015), (.05, .0), (0, -.01)], 20, wh, loc=(-.78, -.29, 0)))
# hammer
H = []; add = H.append; add(lathe('ham', [(0, .052), (.030, .056), (.052, .075), (.062, .10), (.070, .115), (.070, .215), (.062, .225), (.030, .235), (.018, .25), (.018, .62), (0, .62)], 32, tid)); add(lathe('hamr', [(.0705, .145), (.0735, .148), (.0735, .182), (.0705, .185)], 32, org)); [add(lathe('hg', [(.013, 0), (.020, 0), (.020, .04), (.013, .04)], 12, al, loc=(x, y, .145))) or add(box('ha', (.05, .014, .024), (x * .80, y * .80, .165), al, rot=(0, 0, math.atan2(y, x)))) for x, y in rods]; add(lathe('spring', [(.019, .40), (.026, .405), (.026, .42), (.019, .425)], 16, al))
sw = [cyl('sw', (0, 0, 0), (0, -.011, .026), .0042, ch, n=10, r2=.0060)]
st = join(A, 'knocker'); hm = join(H, 'hammer'); sw = join(sw, 'switch'); log(ntris(st), ntris(hm)); hm.location.z = .30
unwrap([st, hm, sw], angle=60, margin=.003, boost=dict(lab=2.0, labk=2.6)); 
# bake with the hammer raised so guides stay clean
im = bake([st, hm, sw], 'knocker', SIZE, samples=(8, 8, 8), orm_size=min(1024, SIZE), margin=4); [save(v_, f'{TMP}/knocker_{k_}.png') for k_, v_ in im.items()]; assign([st, hm, sw], pbr('knocker', im['color'], im['orm'], im['normal'])); drop_uv([st, hm, sw]); p = bx + Vector((.030, -.050, .004)); sw.location = p
ind = lathe('indicator', [(0, .0085), (.006, .0075), (.0085, .004), (.0085, 0)], 14, None, loc=(0, 0, 0), axis=(0, -1, 0)); ind.location = bx + Vector((-.042, -.044, .030)); assign([ind], pbr('indicator', base=(.05, .02, .01, 1), rough=.3, emit=(1, .46, .14, 1), emit_strength=4)); empty('strike_point', (0, 0, 0))
c = join([cyl('c', (0, 0, 0), (0, 0, 1.36), .2, n=8)] + [cyl('c', Vector((math.cos(a), math.sin(a), 0)) * .15 + Vector((0, 0, 1.0)), Vector((math.cos(a), math.sin(a), 0)) * .66, .05, n=4) for a in np.arange(3) * 2.0944 + 1.5708], 'collider_knocker'); assign([c], bpy.data.materials.new('collider'))
s.render.fps = 30
def clip(o, name, keys, path, idx, vals): 
    a = bpy.data.actions.new(name + o.name); o.animation_data_create(); o.animation_data.action = a
    for f, v in zip(keys, vals): (o.location if path == 'location' else o.rotation_euler)[idx] = v; o.keyframe_insert(path, index=idx, frame=f)
    t = o.animation_data.nla_tracks.new(); t.name = name; t.strips.new(name, 0, a); o.animation_data.action = None
fr = list(range(0, 49)); z = []; g_ = 0
for f in fr:
    t = f / 30
    if t < .70: u = smooth(0, .70, t); z.append(.02 * 0 + .30 * float(u))
    elif t < .75: z.append(.30)
    elif t < .90: u = (t - .75) / .15; z.append(.30 * (1 - u * u))
    else: q = t - .90; z.append(max(0.0, .055 * math.sin(min(q / .22, 1) * math.pi)) if q < .22 else max(0.0, .012 * math.sin(min((q - .22) / .11, 1) * math.pi)))
clip(hm, 'knock', fr, 'location', 2, z); hm.location.z = 0
clip(sw, 'switch_on', [0, 3, 5, 6], 'rotation_euler', 0, [0, .30, .86, .80]); sw.rotation_euler.x = 0
export('knocker', anim=True, q=90)
