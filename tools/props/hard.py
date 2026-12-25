"""shared hard-surface materials + labels for props"""
from lib import *
from PIL import Image, ImageDraw, ImageFont
import glob as _g
FB = _g.glob(ROOT + '/node_modules/@fontsource/barlow-condensed/files/*latin-600-normal.woff2')[0]
FM = _g.glob(ROOT + '/node_modules/@fontsource/b612-mono/files/*latin-400-normal.woff2')[0]
def label_sheet(path, rows, W=1024, H=1024, bg=(0, 0, 0, 0)):
    """rows: {key: dict(rect=(x,y,w,h), text=[(txt,size,x,y,font,col)], fill, border)} -> image + uv rects"""
    im = Image.new('RGBA', (W, H), bg); d = ImageDraw.Draw(im); uv = {}
    for k, r in rows.items():
        x, y, w, h = r['rect']; 
        if r.get('fill'): d.rectangle((x, y, x + w - 1, y + h - 1), fill=r['fill'])
        if r.get('stripes'):
            for i in range(-h, w, 28): d.polygon([(x + max(i, 0), y + min(h, h + 0) - 1 if i >= 0 else y + h - 1 + i), (x + i + h, y), (x + i + h + 14, y), (x + i + 14, y + h - 1)], fill=r['stripes'])
        if r.get('border'): d.rectangle((x + 4, y + 4, x + w - 5, y + h - 5), outline=r['border'], width=r.get('bw', 3))
        for t, s, tx, ty, f, c in r.get('text', []): d.text((x + tx, y + ty), t, font=ImageFont.truetype(FB if f == 'b' else FM, s), fill=c)
        uv[k] = (x / W, 1 - (y + h) / H, (x + w) / W, 1 - y / H)
    im.save(path); return uv
def decal(name, uv, w, h, loc, rot, mat, parent=None):
    """thin label quad in local XY facing +Z, then transformed"""
    x0, y0, x1, y1 = uv; o = mesh(name, [(-w / 2, -h / 2, 0), (w / 2, -h / 2, 0), (w / 2, h / 2, 0), (-w / 2, h / 2, 0)], [(0, 1, 2, 3)], mat, parent, uv=[(x0, y0), (x1, y0), (x1, y1), (x0, y1)]); return xf(o, loc, rot)
# rotations taking +Z to an axis with +Y -> up
FACE = {'-y': (math.pi / 2, 0, 0), '+y': (math.pi / 2, 0, math.pi), '+x': (math.pi / 2, 0, math.pi / 2), '-x': (math.pi / 2, 0, -math.pi / 2), '+z': (0, 0, 0)}

def dusted(m, c, r, amt=0.5, top=0.5, dust=(0.135, 0.128, 0.118), z0=0.0, z1=1.6, cav=0.5):
    """regolith film: kicked up from below, settled on top faces and in corners"""
    P = m.pos(); n = m.add(m.mul(m.noise(P, 3.5, 7, 0.7), .55), m.mul(m.noise(P, 45, 4, .7), .45)); z = m.xyz(P)[2]; low = m.ramp(m.add(z, m.mul(n, 0.9)), z0 + 0.1, z1 + 0.6, amt, 0.0); up = m.mul(m.ramp(m.add(m.nz(), m.mul(m.math('SUBTRACT', n, .5), 1.1)), 0.35, 1.25), top); cv = m.mul(m.ramp(m.ao(0.09), 0.72, 0.30), cav)
    d = m.math('MAXIMUM', m.math('MAXIMUM', low, up), cv); return m.mix(d, c, dust), m.fmix(d, r, 0.95), d
def white_paint(name='white', tint=(0.60, 0.585, 0.545), dust=True, bevel=0.006, wear=0.012, **k):
    m = Mat(name); P = m.pos(); big = m.noise(P, 1.7, 5, 0.6); fine = m.noise(P, 38, 5, 0.6); c = m.mix(m.ramp(big, 0.35, 0.7), tint, tuple(x * y for x, y in zip(tint, (0.93, 0.88, 0.78))))
    s = m.noise(m.map(P, (9, 9, 0.8)), 1.0, 4, 0.6); c = m.mix(m.ramp(s, 0.55, 0.8, 0, 0.22), c, (0.42, 0.38, 0.33)); chip = m.math('MULTIPLY', m.ramp(m.edge(wear), 0.12, 0.35), m.ramp(m.noise(P, 24, 4), 0.50, 0.58)); c = m.mix(chip, c, (0.30, 0.30, 0.30)); r = m.fmix(chip, m.ramp(fine, 0.3, 0.7, 0.5, 0.68), 0.4)
    if dust: c, r, _ = dusted(m, c, r, **k)
    return m.done(c, r, m.mul(chip, 0.8), height=fine, bump=0.0006, bevel=bevel)
def metal(name, col=(0.55, 0.55, 0.56), rough=0.42, met=0.85, dust=True, brushed=True, bevel=0.004, **k):
    m = Mat(name); P = m.pos(); f = m.noise(m.map(P, (40, 40, 3)) if brushed else P, 1.0 if brushed else 20, 4, 0.6); b = m.noise(P, 4, 5, 0.6); c = m.mix(m.ramp(b, 0.3, 0.7), col, tuple(x * 0.72 for x in col)); e = m.ramp(m.edge(0.008), 0.1, 0.4, 0, 0.5); c = m.mix(e, c, tuple(min(1, x * 1.35) for x in col)); r = m.add(m.ramp(f, 0.3, 0.7, rough - .08, rough + .12), 0)
    met_ = met
    if dust: c, r, d = dusted(m, c, r, **k); met_ = m.fmix(d, met, 0.0)
    return m.done(c, r, met_, height=f, bump=0.0004, bevel=bevel)
def mli(name, col=(0.80, 0.47, 0.14), rough=0.24, met=0.8, scale=5.0, bump=0.02, dust=True, **k):
    """multi-layer insulation: aluminised Kapton with sharp crease facets, sag wrinkles and stitch line grid"""
    m = Mat(name); P = m.pos(); W = m.add_w(P, 0.10); f1 = m.vor(W, scale, 'F1', out=0); f2 = m.vor(W, scale * 2.7, 'F1', out=0); ed = m.vor(W, scale * 1.35, 'DISTANCE_TO_EDGE'); wr = m.noise(m.map(P, (2.2, 2.2, 5.5)), 1.4, 3, 0.5, 0.6)
    h = m.add(m.add(m.mul(f1, 0.55), m.mul(f2, 0.16)), m.add(m.mul(m.ramp(ed, 0.0, 0.10), -0.18), m.mul(wr, 0.7))); v = m.noise(P, 3, 3); fac = m.vor(W, scale, 'F1', out=1); fac2 = m.vor(W, scale * 2.7, 'F1', out=1); c = m.mix(m.ramp(v, 0.3, 0.7), col, tuple(x * y for x, y in zip(col, (0.82, 0.72, 0.6)))); r = m.ramp(m.noise(P, 12, 4), 0.3, 0.7, rough - .06, rough + .14); met_ = met
    # every crease facet mirrors something else (black sky, bright ground, sun): bake that as per-facet tone
    t = m.add(m.mul(m.bw(fac), .62), m.mul(m.bw(fac2), .38)); tone = m.ramp(t, .30, .68, .30, 1.25); x = m.n('CombineColor'); [m.L(tone, i) for i in x.inputs]; c = m.mix(1.0, c, x.outputs[0], 'MULTIPLY'); c = m.mix(m.ramp(t, .62, .72, 0, .55), c, (.95, .80, .55) if col[0] > 1.4 * col[2] else (.9, .9, .9)); c = m.mix(m.ramp(ed, 0.03, 0.0, 0, .55), c, tuple(q * .25 for q in col))
    if dust: c, r, d = dusted(m, c, r, **{**dict(amt=.3, top=.25, cav=.25), **k}); met_ = m.fmix(d, met, 0.0)
    return m.done(c, r, met_, height=h, bump=bump)
def _aw(m, P, amt):
    n = m.n('TexNoise'); m.L(P, n.inputs['Vector']); n.inputs['Scale'].default_value = 3.1; n.inputs['Detail'].default_value = 3; x = m.n('Mix', data_type='VECTOR'); x.inputs[0].default_value = amt; m.L(P, x.inputs[4]); m.L(n.outputs[1], x.inputs[5]); return x.outputs[1]
Mat.add_w = _aw
def plain(name, col, rough=0.6, met=0.0, dust=False, emit=None, bevel=0.003, **k):
    m = Mat(name); P = m.pos(); n = m.noise(P, 30, 5); b = m.noise(P, 5, 4); c = m.mix(m.ramp(b, 0.3, 0.7), col, tuple(x * 0.75 for x in col)); r = m.ramp(n, 0.3, 0.7, rough - .08, rough + .08); me = met
    if dust: c, r, d = dusted(m, c, r, **k); me = m.fmix(d, met, 0.0)
    return m.done(c, r, me, height=n, bump=0.0004, bevel=bevel, emit=emit or (0, 0, 0, 1))
def solar(name='solar', nx=8, ny=6, dust=0.35):
    """triple-junction cells: near-black blue, silver grid fingers + busbars, cropped corners, white kapton gaps (src uv 0..1 per panel)"""
    m = Mat(name); u = m.xyz(m.map(m.uv(), (nx, ny, 1))); fu = m.math('FRACT', u[0]); fv = m.math('FRACT', u[1]); du = m.math('ABSOLUTE', m.math('SUBTRACT', fu, .5)); dv = m.math('ABSOLUTE', m.math('SUBTRACT', fv, .5))
    gap = m.math('MAXIMUM', m.math('GREATER_THAN', du, 0.485), m.math('GREATER_THAN', dv, 0.48)); gap = m.math('MAXIMUM', gap, m.math('GREATER_THAN', m.add(du, dv), 0.90))
    bus = m.math('LESS_THAN', m.math('ABSOLUTE', m.math('SUBTRACT', du, 0.22)), 0.010); fing = m.math('LESS_THAN', m.math('FRACT', m.mul(fv, 22)), 0.12); cid = m.n('TexWhiteNoise', noise_dimensions='2D'); fl = m.n('VectorMath', operation='FLOOR'); m.L(m.map(m.uv(), (nx, ny, 1)), fl.inputs[0]); m.L(fl.outputs[0], cid.inputs['Vector'])
    c = m.mix(cid.outputs[0], (0.010, 0.013, 0.030), (0.018, 0.020, 0.040)); c = m.mix(m.mul(fing, 0.30), c, (0.14, 0.14, 0.17)); c = m.mix(bus, c, (0.42, 0.42, 0.44)); c = m.mix(gap, c, (0.36, 0.33, 0.27)); r = m.fmix(gap, 0.16, 0.6); P = m.pos(); d = m.ramp(m.noise(P, 5, 6, .65), .35, .8, dust * .25, dust); c = m.mix(d, c, (.135, .128, .118)); r = m.fmix(d, r, .8)
    return m.done(c, r, 0.0, height=m.math('SUBTRACT', 1, gap), bump=0.0006)
def osr(name='osr'):
    """optical solar reflector radiator: second-surface mirror tiles, one or two cracked/missing"""
    m = Mat(name); P = m.uv(); b = m.n('TexBrick'); b.offset = 0; m.L(m.map(P, (1, 1, 1)), b.inputs['Vector']); b.inputs['Scale'].default_value = 1; b.inputs['Mortar Size'].default_value = .02; b.inputs['Brick Width'].default_value = .5; b.inputs['Row Height'].default_value = .5
    b.inputs['Color1'].default_value = (.66, .68, .70, 1); b.inputs['Color2'].default_value = (.82, .83, .84, 1); b.inputs['Mortar'].default_value = (.16, .15, .14, 1); c, r, d = dusted(m, b.outputs[0], 0.12, amt=.30, top=.3); return m.done(c, r, m.fmix(d, .5, 0), height=m.math('SUBTRACT', 1, b.outputs[1]), bump=.0006)
def labelmat(name, path, dust=True, rough=.55, emit=0, fade=.10, base=(.6, .585, .545)):
    m = Mat(name); x = m.n('TexImage'); x.image = bpy.data.images.load(path, check_existing=True); m.L(m.uv(), x.inputs[0]); P = m.pos(); w = m.ramp(m.noise(P, 40, 5, .7), .60, .72, 0, .8); c = m.mix(m.math('MULTIPLY', x.outputs[1], m.math('SUBTRACT', 1, m.add(w, 0))), base, x.outputs[0]); c = m.mix(fade, c, (.5, .48, .44)); r = rough
    if dust: c, r, _ = dusted(m, c, r, amt=.35, top=.4)
    return m.done(c, r, 0)
def bolts(name, pts, d, r, mat, h=None, parent=None):
    v = []; f = []; R = frame(d); h = h or r * .6
    for p in pts:
        b = len(v)
        for k in range(6): a = k * math.pi / 3; v.append(Vector(p) + R @ Vector((r * math.cos(a), r * math.sin(a), 0)))
        for k in range(6): a = k * math.pi / 3; v.append(Vector(p) + R @ Vector((r * .85 * math.cos(a), r * .85 * math.sin(a), h)))
        f += [(b + k, b + (k + 1) % 6, b + 6 + (k + 1) % 6, b + 6 + k) for k in range(6)] + [tuple(b + 6 + k for k in range(6))]
    return mesh(name, v, f, mat, parent)
def rail(a, b, n): a = Vector(a); b = Vector(b); return [a.lerp(b, (i + .5) / n) for i in range(n)]
