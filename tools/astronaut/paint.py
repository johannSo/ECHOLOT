"""Texture painter in texel space: colour / normal / ORM for the suit atlases (all masks from geometry, cloth cavities, seams)."""
import sys, pickle
from common import *
from geo import *
import soft_parts as S, nat, decals, build
from build import par_t, duals
from scipy.ndimage import gaussian_filter, distance_transform_edt
from PIL import Image
SIZE = build.SIZE
sst = S.sst
def srgb(*c): return np.array(c, float) / 255
WHITE, WARM, DARK, ORANGE, SLATE = srgb(219, 216, 208), srgb(206, 199, 184), srgb(78, 80, 84), srgb(200, 84, 32), srgb(66, 84, 100)
DUST, DUST2 = srgb(139, 130, 119), srgb(112, 104, 95)
def mix(a, b, k): k = np.asarray(k)[..., None] if np.ndim(k) else k; return a * (1 - k) + b * k
def ln(d, w, s=.0006): """line mask, half width w""" ; return 1 - sst(w - s, w + s, np.abs(d))
DEC = {k: np.asarray(getattr(decals, k)().convert('RGBA'), float) / 255 for k in ('nametag', 'crewtag', 'mission', 'lab', 'checklist', 'dcu', 'packback', 'packside')}
def decal(name, u, v):
    """u,v 0..1 (v down). box filtered bilinear"""
    im = DEC[name]; h, w = im.shape[:2]; o = nat.bilin(im, np.clip(u, 0, 1).ravel() * (w - 1), np.clip(v, 0, 1).ravel() * (h - 1), False).reshape(u.shape + (4,)); o[..., 3] *= ((u > 0) & (u < 1) & (v > 0) & (v < 1)); return o
def decal_aa(name, u, v, du, dv, k=3):
    """supersample inside texel footprint (du,dv in uv units)"""
    o = 0
    for a in np.linspace(-.35, .35, k):
        for b in np.linspace(-.35, .35, k): o = o + decal(name, u + a * du, v + b * dv)
    return o / k / k

class C: pass
def stitch(c, d, along, col, H, k=1., w=.00055, col_t=srgb(120, 118, 114), groove=.0011):
    """dashed topstitch at signed distance d; returns updated"""
    dash = sst(.25, .4, np.abs(((along / .0052) % 1) - .5) * 2) ; m = ln(d, w, c.px * .6) * k; col = mix(col, col_t, m * (1 - dash) * .85 + m * .25); H = H - groove * np.exp(-(d / .0016) ** 2) * k * (.6 + .4 * dash); return col, H

def fabric(c):
    p, name = c.p, c.patch.data.get('name', ''); base = name.split('_')[0]; side = name[-1] if '_' in name else ''
    f1 = nat.fbm(p, 9, 4, .55, 3).reshape(c.sh); f2 = nat.fbm(p, 70, 3, .6, 5).reshape(c.sh); f3 = nat.fbm(p * [1, .25, 1], 420, 2, .6, 9).reshape(c.sh)
    col = np.broadcast_to(WHITE, c.sh + (3,)).copy(); H = np.zeros(c.sh); rough = np.full(c.sh, .86)
    th, t = c.th * 2 * np.pi, c.t; r_ = c.wth / (2 * np.pi); L = c.wt
    ad = lambda a: ((th - a + np.pi) % (2 * np.pi) - np.pi) * r_       # metres from axial line
    td = lambda a: (t - a) * L
    seams_v = {'leg': (np.pi / 2, 3 * np.pi / 2), 'arm': (np.pi / 2, 3 * np.pi / 2), 'cap': (np.pi / 2, 3 * np.pi / 2), 'cuff': (np.pi / 2, 3 * np.pi / 2), 'torso': (np.pi / 2, 3 * np.pi / 2, 2.62, 3.66, .55, 5.73), 'brief': (np.pi, 2.36, 3.92, .8, 5.5)}.get(base, ())
    seams_h = {'leg': (.405, .70), 'arm': (.905, .26), 'cap': (.60,), 'cuff': (.90,), 'torso': (.795, .40), 'brief': (.10, .45)}.get(base, ())
    hems = {'leg': (1,), 'arm': (1,), 'cap': (1,), 'cuff': (1,), 'torso': (1,)}.get(base, ())
    # panels cut from different bolts
    idv = np.zeros(c.sh)
    for s in seams_v: idv += (((th - s) % (2 * np.pi)) < np.pi) * (s * 3.7 + 1)
    idh = np.zeros(c.sh)
    for s in seams_h: idh += (t > s) * (s * 9.1 + 1)
    hsh = np.sin(idv * 12.9898 + idh * 78.233 + (3 if side == 'R' else 0)) * 43758.5453; hsh = hsh - np.floor(hsh); col *= (1 + (hsh - .5) * .055)[..., None]; col = mix(col, WARM, (hsh * 2.3 % 1) * .28)
    for s in seams_v:
        d = ad(s); H += .0008 * np.exp(-(np.maximum(np.abs(d) - .004, 0) / .0012) ** 2) - .0014 * np.exp(-(d / .0009) ** 2)
        for o in (-.0046, .0046): col, H = stitch(c, d - o, t * L, col, H)
        col = mix(col, col * .72, .55 * ln(d, .0007, c.px))
    for s in seams_h:
        d = td(s); H += .0009 * np.exp(-(np.maximum(np.abs(d) - .004, 0) / .0012) ** 2) - .0014 * np.exp(-(d / .0009) ** 2)
        for o in (-.0046, .0046): col, H = stitch(c, d - o, th * r_, col, H)
        col = mix(col, col * .72, .55 * ln(d, .0007, c.px))
    for s in hems:
        d = (s - t) * L; H += .0022 * np.exp(-((d - .0025) / .0022) ** 2) - .0010 * np.exp(-((d - .0062) / .0010) ** 2)
        col, H = stitch(c, d - .0135, th * r_, col, H); col, H = stitch(c, d - .0175, th * r_, col, H)
        col = mix(col, srgb(150, 146, 138), .75 * ln(d - .0020, .0022, c.px))
    # colour blocking ---------------------------------------------------------
    def band(col, H, m, cc, edge=None):
        g = np.clip(m, 0, 1); return mix(col, cc * (1 + (f3 - .5) * .10)[..., None], g), H + .0007 * g
    if base == 'torso':
        y = p[..., 1] - .30 * np.clip(1 - t / .22, 0, 1) ** 1.3 * p[..., 2]
        m = sst(1.468, 1.4695, y) * (1 - sst(1.5135, 1.515, y)); col, H = band(col, H, m, ORANGE); m = sst(1.4495, 1.451, y) * (1 - sst(1.462, 1.4635, y)); col, H = band(col, H, m, SLATE)
        for q in (1.4655, 1.5175, 1.446): col, H = stitch(c, y - q, th * r_, col, H)
    if base == 'cap':
        d = (1 - t) * L; m = ln(d - .036, .0085, c.px); col, H = band(col, H, m, ORANGE)
        for q in (.0245, .0475): col, H = stitch(c, d - q, th * r_, col, H)
        if side == 'L': m = ln(d - .060, .0045, c.px); col, H = band(col, H, m, ORANGE)
    if base in ('leg', 'cuff'):
        o = np.pi / 2 if side == 'R' else 1.5 * np.pi; fwd = 1 if side == 'R' else -1; d = ad(o - fwd * .22); hw = .019
        k = 1. if base == 'cuff' else (t > .02) * 1. * (1 - sst(.948, .952, t)); 
        m = ln(d, hw, c.px) * k; col, H = band(col, H, m, DARK * 1.02); m = ln(np.abs(d) - hw, .0021, c.px) * k; col, H = band(col, H, m, ORANGE)
        for q in (-hw - .006, hw + .006): col, H = stitch(c, d - q, t * L, col, H, k)
    if base == 'arm':
        m = ln(td(.952), .0055, c.px); col, H = band(col, H, m, ORANGE if side == 'L' else SLATE)
    ps = S.pad_shape(name, t, th)
    if ps:
        m, ph = ps; k = 1 - sst(.955, .985, m); q = np.abs(((ph + .5) % 1) - .5); g = nat.fbm(p, 1500, 2, .5, 4).reshape(c.sh)
        cc = DARK * (1 + (f1 - .5) * .25 + (g - .5) * .20)[..., None]; col = mix(col, cc, k); rough = rough * (1 - k) + k * .74; H = H + k * (g - .5) * .0002 - k * .0012 * np.exp(-(q / .03) ** 2)
        e = np.abs(m - .97); col = mix(col, col * .55, np.exp(-(e / .02) ** 2) * .7); mm = (m - .90) * .07; col, H = stitch(c, mm, (t * L + th * r_), col, H, 1., .0005, srgb(150, 150, 150))
    if base == 'brief':
        pass
    # weave: ripstop grid + yarn
    a, b = th * r_, t * L; rip = np.minimum(np.abs((a / .0065) % 1 - .5), np.abs((b / .0065) % 1 - .5)); H += .00010 * (rip < .06) + (f3 - .5) * .00028 + (f2 - .5) * .0005
    col *= (1 + (f3 - .5) * .05 + (f2 - .5) * .05 - .018 * (rip < .06))[..., None]; col = mix(col, WARM * .93, np.clip((f1 - .5) * 1.6, 0, 1) * .5)
    c.col, c.H, c.rough, c.metal = col, H, rough, np.zeros(c.sh); c.dustk = 1.; return c

def plain(col, rough, metal, grain=0., gfreq=900, var=.08):
    def f(c):
        n = nat.fbm(c.p, 14, 4, .55, 11).reshape(c.sh); g = nat.fbm(c.p, gfreq, 2, .6, 7).reshape(c.sh)
        c.col = np.asarray(col) * (1 + (n - .5) * 2 * var + (g - .5) * var)[..., None]; c.rough = np.clip(rough + (n - .5) * .22 + (g - .5) * .06, .05, 1); c.metal = np.full(c.sh, metal); c.H = (g - .5) * grain; c.dustk = .8; return c
    return f

def curv(c):
    """convexity from the interpolated normals (1/m)"""
    def gr(a, ax): return np.gradient(a, axis=ax)
    n = c.n; k = (gr(n, 1) * nrm(gr(c.p, 1))).sum(-1) / np.maximum(np.linalg.norm(gr(c.p, 1), axis=-1), 1e-6) + (gr(n, 0) * nrm(gr(c.p, 0))).sum(-1) / np.maximum(np.linalg.norm(gr(c.p, 0), axis=-1), 1e-6)
    return np.clip(gaussian_filter(k, .8), -400, 400)

def metal_like(col, rough, worn=srgb(196, 196, 198), wr=.32, m0=1., aniso=True, wear=1.):
    def f(c):
        plain(col, rough, m0, .00006, 700, .06)(c); k = c.patch.data.get('knurl')
        if aniso: s = nat.fbm(np.stack([c.su * .02, c.sv, c.su * 0], -1), 1600, 2, .6, 5).reshape(c.sh); c.rough = np.clip(c.rough + (s - .5) * .22, .08, 1); c.col = c.col * (1 + (s - .5) * .10)[..., None]
        n = nat.fbm(c.p, 260, 3, .6, 21).reshape(c.sh); e = sst(70, 260, curv(c) + (n - .5) * 260) * wear; c.col = mix(c.col, worn, e * .85); c.rough = c.rough * (1 - e) + wr * e; c.metal = np.maximum(c.metal, e)
        if k:
            # knurled grip where the wall runs parallel to the axis at max radius
            r = np.hypot(*(np.moveaxis(c.loc, -1, 0)[[0, 2]])); on = ln(r - k, .0005, .0004) * (np.abs(c.nloc[..., 1]) < .3); w = np.sin(c.th * 2 * np.pi * max(12, round(2 * np.pi * k / .0034))); c.H = c.H + on * .0009 * sst(-.3, .5, w); c.col = c.col * (1 - .35 * on * (w < -.2))[..., None]
        if c.patch.data.get('bezel'):
            a = c.th * 2 * np.pi; kk = 24; s = np.abs(((a / (2 * np.pi) * kk) % 1) - .5) / kk * 2 * np.pi * .155; rr = np.hypot(s, (c.t - .5) * c.wt); b = 1 - sst(.0026, .0032, rr); c.H = c.H - b * .0010 + (1 - sst(.0004, .0009, np.abs(s))) * b * -.0006; c.col = mix(c.col, c.col * .55, ln(rr - .0030, .0006, c.px))
        return c
    return f

def hood(c):
    fabric_like(c); d = c.dir; x, y = d[..., 0], d[..., 1]
    # top stripe, seams radiating to the pack
    r = .19; col, H = c.col, c.H
    m = ln(x * r, .021, c.px) * (y > -.1); col = mix(col, ORANGE * (1 + (c.f3 - .5) * .1)[..., None], m); m = ln(np.abs(x * r) - .0245, .0014, c.px) * (y > -.1); col = mix(col, SLATE, m)
    along = np.arctan2(d[..., 2], y) * r
    for q in (-.0285, .0285): col, H = stitch(c, x * r - q, along, col, H)
    for q in (-.095, .095):
        dd = x * r - q; H += -.0014 * np.exp(-(dd / .0009) ** 2) + .0008 * np.exp(-(np.maximum(np.abs(dd) - .004, 0) / .0012) ** 2); col = mix(col, col * .7, .6 * ln(dd, .0007, c.px))
        for o in (-.0046, .0046): col, H = stitch(c, dd - o, along, col, H)
    d2 = (np.degrees(np.arccos(np.clip((d * np.array([0, -.07, -1]) / np.hypot(1, .07)).sum(-1), -1, 1))) - 96) * np.pi / 180 * r
    H += -.0014 * np.exp(-(d2 / .0009) ** 2) + .0008 * np.exp(-(np.maximum(np.abs(d2) - .004, 0) / .0012) ** 2); col = mix(col, col * .7, .6 * ln(d2, .0007, c.px))
    for o in (-.0046, .0046): col, H = stitch(c, d2 - o, c.th * 6.283 * r, col, H)
    # soft tension wrinkles running over the shell
    w = nat.fbm(np.stack([x * 5, along * 14, y * 5], -1), 1.6, 3, .55, 31).reshape(c.sh); H += (np.abs(w - .5) ** .8) * -.0022
    c.col, c.H = col, H; return c
def fabric_like(c):
    f1 = nat.fbm(c.p, 9, 4, .55, 3).reshape(c.sh); f2 = nat.fbm(c.p, 70, 3, .6, 5).reshape(c.sh); f3 = nat.fbm(c.p, 420, 2, .6, 9).reshape(c.sh); c.f3 = f3
    c.col = WHITE * (1 + (f3 - .5) * .05 + (f2 - .5) * .05)[..., None]; c.col = mix(c.col, WARM * .95, np.clip((f1 - .45) * 1.6, 0, 1) * .5); c.H = (f3 - .5) * .00024 + (f2 - .5) * .00022; c.rough = np.full(c.sh, .86); c.metal = np.zeros(c.sh); c.dustk = .9; return c

def local(c, fr): cc, R = fr[:2]; return (c.p - cc) @ R.T, c.n @ R.T
def pack(c):
    fabric_like(c); q, n = local(c, c.patch.data['frame']); x, y, z = np.moveaxis(q, -1, 0); col, H = c.col, c.H; nz, nx = n[..., 2], n[..., 0]
    e = .0  # cover: piped seams along every box edge, taut wrinkles from the corners
    w = nat.fbm(np.stack([x * 4, y * 11 + x * 3, z * 9], -1), 1.7, 4, .55, 41).reshape(c.sh); amp = .0024 * (np.abs(nz) < .75) + .0014; H -= amp * np.abs(w - .5) ** .85 * 1.6
    for q_ in (.205,): d = y - q_; H -= .0014 * np.exp(-(d / .0010) ** 2); col = mix(col, col * .7, .6 * ln(d, .0008, c.px)); 
    for o in (.200, .210): col, H = stitch(c, y - o, x + z, col, H)
    if (nx > .7).mean() > .5 or (nx < -.7).mean() > .5:
        sg = np.sign(nx.mean()); u = (.100 - z * 1.) / .200 if sg > 0 else (z + .100) / .200; u = 1 - (z + .1) / .2 if sg > 0 else 1 - (z + .1) / .2
        # orange edge stripe faces backwards on both sides
        im = decal_aa('packside', (z * 1 + .1) / .2 if sg < 0 else (z + .1) / .2, (.39 - y) / .78, c.px / .2, c.px / .78); 
        a = im[..., 3] * ((z + .1) / .2 > .70)
        col = mix(col, im[..., :3], a); u = 1 - (z + .1) / .2 if sg > 0 else (z + .1) / .2; im = decal_aa('packside', u * .6 + (.0 if sg < 0 else 0.0), (.39 - y) / .78, c.px / .2, c.px / .78); a = im[..., 3] * (u * .6 < .6) * (u > .02); col = mix(col, im[..., :3], a)
    if (nz > .7).mean() > .5:
        im = decal_aa('packback', (x + .22) / .44, (.39 - y) / .78, c.px / .44, c.px / .78); col = mix(col, im[..., :3], im[..., 3])
    c.col, c.H = col, H; return c
def pack_hatch(c):
    paintw(c); q, n = local(c, c.patch.data['frame']); x, y = q[..., 0], q[..., 1]; on = n[..., 2] > .6; H = c.H; col = c.col
    g = np.maximum(np.abs(x) - .108, np.abs(y + .075) - .148); H -= .0012 * np.exp(-(g / .0011) ** 2) * on; col = mix(col, col * .5, ln(g, .0008, c.px) * on * .8)
    for sx in (-.115, 0, .115):
        for sy in (-.228, -.125, -.025, .078):
            r = np.hypot(x - sx, y - sy); 
            if sx == 0 and sy in (-.125, -.025): continue
            b = (1 - sst(.0058, .0066, r)) * on; H += b * .0010 - .0012 * b * ln((x - sx) * .7 + (y - sy) * .7, .0009, c.px); col = mix(col, srgb(168, 168, 170), b); c.metal = c.metal * (1 - b) + b; c.rough = c.rough * (1 - b) + b * .38; col = mix(col, col * .5, ln(r - .0066, .0007, c.px) * on * .8)
    im = decal_aa('packback', (x + .22) / .44, (.39 - y) / .78, c.px / .44, c.px / .78); a = im[..., 3] * on; col = mix(col, im[..., :3], a); c.col, c.H = col, H; return c
def pack_vent(c):
    paintw(c); q, n = local(c, c.patch.data['frame']); x, y = q[..., 0], q[..., 1]; on = (n[..., 2] > .6) & (np.abs(x) < .150) & (np.abs(y - .150) < .017); s = np.abs(((y - .150) / .0068) % 1 - .5) * 2; bar = np.abs(((x) / .060) % 1 - .5) < .03
    k = sst(.35, .55, s) * on * ~bar; c.col = mix(c.col, srgb(16, 17, 19), k); c.H -= k * .003; c.rough = np.where(k > .5, .9, c.rough); return c
def paintw(c):
    plain(srgb(206, 204, 197), .52, 0., .00005, 600, .05)(c); n = nat.fbm(c.p, 230, 3, .6, 21).reshape(c.sh); k = curv(c); e = sst(90, 230, k + (n - .5) * 280); sc = sst(.72, .76, nat.fbm(c.p, 150, 3, .7, 61).reshape(c.sh)) * .7; e = np.maximum(e, sc * (k > 5))
    c.col = mix(c.col, srgb(150, 150, 152), e); c.metal = e * .9; c.rough = c.rough * (1 - e) + .4 * e; c.H -= e * .0001; return c
def dcu(c):
    paintw(c); q, n = local(c, c.patch.data['frame']); x, y, z = np.moveaxis(q, -1, 0); on = n[..., 2] < -.6; col, H = c.col, c.H
    im = decal_aa('dcu', 1 - (x + .11) / .22, (.085 - y) / .17, c.px / .22, c.px / .17); face = c.patch.part == 'dcu_face'; a = im[..., 3] * on * (1. if face else 0.)
    col = mix(col, im[..., :3], a)
    if face: scr = on & (np.abs(x + .0235) < .037) & (np.abs(y - .030) < .0185); col = np.where(scr[..., None], srgb(10, 11, 12), col); c.rough = np.where(scr, .3, c.rough)
    for sx in ((-.069, .069) if face else (-.095, .095)):
        for sy in ((-.032, .048) if face else (-.055, .055)):
            r = np.hypot(x - sx, y - sy); b = (1 - sst(.0026, .0032, r)) * on; H -= b * .0005 + b * ln(x - sx, .0006, .0004) * .0006; col = mix(col, srgb(120, 120, 122), b); c.metal = np.maximum(c.metal, b)
    c.col, c.H = col, H; return c
def tag(name, rough=.8, thread=.0004):
    def f(c):
        u, v = c.par[..., 0], c.par[..., 1]; im = decal_aa(name, u, v, c.px / c.patch.wh[0], c.px / c.patch.wh[1]); g = nat.fbm(np.stack([c.su, c.sv * .2, c.su * 0], -1), 1400, 2, .6, 3).reshape(c.sh)
        c.col = im[..., :3] * (1 + (g - .5) * .12)[..., None]; lum = im[..., :3].mean(-1); c.H = (lum > .5) * thread + (g - .5) * .00025; e = np.minimum(np.minimum(c.su, c.patch.wh[0] - c.su), np.minimum(c.sv, c.patch.wh[1] - c.sv)); c.H += .0012 * np.exp(-((e - .002) / .0015) ** 2); c.rough = np.full(c.sh, rough); c.metal = np.zeros(c.sh); c.dustk = .55; return c
    return f
def pocket(c):
    fabric_like(c); e = np.minimum(np.minimum(c.su, c.patch.wh[0] - c.su), c.patch.wh[1] - c.sv); e = np.minimum(e, c.sv + (0.02 if c.patch.part == 'pocket' else 0)); col, H = c.col, c.H
    wall = .016 if c.patch.part == 'pocket' else .010
    for o in (wall + .006, wall + .010): col, H = stitch(c, e - o, c.su + c.sv, col, H)
    w = nat.fbm(np.stack([c.su * 6, c.sv * 14, c.su * 0], -1), 3.2, 3, .55, 51).reshape(c.sh); H -= np.abs(w - .5) ** .8 * .0045 * sst(0, .02, e)
    if c.patch.part == 'pocketflap':
        d = c.patch.wh[1] - c.sv - .021; u = np.abs(c.su - c.patch.wh[0] / 2); m = ln(d, .0045, c.px) * (u < c.patch.wh[0] * .30); col = mix(col, ORANGE, m); H += m * .001
    c.col, c.H = col, H; return c
def fabric_g(c):
    plain(DARK, .72, 0., .0002, 1200, .10)(c); e = np.minimum(c.sv, c.patch.wh[1] - c.sv); w = nat.fbm(np.stack([c.su, c.sv * .15, c.su * 0], -1), 1300, 2, .6, 3).reshape(c.sh); c.H += (w - .5) * .0004
    if c.patch.wh[1] > .02: c.col, c.H = stitch(c, e - .0075, c.su, c.col, c.H, 1., .0005, srgb(160, 160, 160))
    c.dustk = 1.; return c
def strap(c):
    plain(srgb(70, 72, 76), .7, 0., .0002, 1200, .08)(c); v = c.par[..., 0]; a = np.abs(v - .5) * 2; tw = np.sin((c.sv / .0022) * 2 * np.pi + c.su * 900); c.H += tw * .00018; c.col = mix(c.col, ORANGE, ln(a - .52, .05, .02) * .9)
    return c
def hose(c):
    """convoluted hose under a braided cover"""
    plain(srgb(66, 68, 72), .62, 0., .0002, 900, .08)(c); w = np.sin(c.sv / .0042 * 2 * np.pi); c.H += w * .0009; c.col *= (1 + w * .10)[..., None]; b = np.sin(c.sv / .003 * 6.283 + c.th * 6.283 * 14) * np.sin(c.sv / .003 * 6.283 - c.th * 6.283 * 14); c.H += b * .00015; return c
def sole(c):
    """silicone overshoe: lugs, abrasion"""
    plain(srgb(92, 103, 111), .78, 0., .0002, 700, .10)(c); s = c.su; y = c.p[..., 1]; lug = sst(.30, .42, np.abs(((s / .021) % 1) - .5) * 2) * (1 - sst(.013, .0155, y)); c.H += lug * .0030; c.col *= (1 - .22 * (1 - lug) * (y < .0145))[..., None]; c.col, c.H = stitch(c, y - .0310, s, c.col, c.H, 1., .0006, srgb(80, 86, 92)); c.dustk = .85; return c
def tread(c):
    plain(srgb(104, 114, 121), .85, 0., .0002, 700, .10)(c); x, z = c.p[..., 0], c.p[..., 2]; k = sst(.34, .44, np.abs(((z / .024) % 1) - .5) * 2); c.H += k * .004; c.col *= (.72 + .28 * k)[..., None]; c.dustk = 1.8; return c
def boot(c):
    fabric_like(c); y = c.p[..., 1]; z = c.p[..., 2] - .022; col, H = c.col, c.H
    # rubberised toe and heel guard, laced instep seams
    g = nat.fbm(c.p, 40, 3, .5, 71).reshape(c.sh); m = np.maximum(1 - sst(.074, .076, y + .06 * sst(-.09, -.17, z) * -1), 0); m = np.maximum(m, sst(.040, .043, z) * (1 - sst(.118, .121, y))); m = np.maximum(m, (1 - sst(-.150, -.146, z)))
    cc = srgb(122, 132, 139) * (1 + (g - .5) * .2)[..., None]; col = mix(col, cc, m); H += m * .0014; e = np.abs(m - .5) < .49; c.rough = c.rough * (1 - m) + m * .75
    w = nat.fbm(np.stack([c.p[..., 0] * 2, y * 7, z * 9], -1), 5, 3, .55, 73).reshape(c.sh); H -= (np.abs(w - .5) ** .8) * .009 * (1 - m) * sst(.07, .10, y)
    for q in (.128, .150): col, H = stitch(c, y - q, c.su, col, H)
    c.col, c.H = col, H; c.dustk = 1.35; return c
def glove(c):
    """white fabric with rolled convolutes at the joints, silicone tips, ribbed palm bar"""
    fabric_like(c); J = c.patch.data['joints']; palm = c.patch.data['palm']; col, H = c.col, c.H; p = c.p; gum = np.zeros(c.sh)
    dm = np.full(c.sh, 9.); 
    seg = []
    for f in ('thumb', 'index', 'middle', 'ring', 'pinky'):
        for k in (1, 2, 3): a, b = J[f + str(k)], J[f + str(k + 1)]; ab = b - a; s = np.clip(((p - a) @ ab) / (ab @ ab), -.3, 1.3); d = np.linalg.norm(p - a - s[..., None] * ab, axis=-1); seg.append((f, k, s, d))
    D = np.stack([s[3] for s in seg]); best = D.argmin(0); wr = nat.fbm(p, 220, 3, .55, 81).reshape(c.sh)
    for i, (f, k, s, d) in enumerate(seg):
        on = best == i; L_ = np.linalg.norm(J[f + str(k + 1)] - J[f + str(k)])
        if k == 3: gum = np.maximum(gum, on * sst(.30, .36, s + (wr - .5) * .02)); 
        amp = (.0015 if k > 1 else .0011); roll = np.sin((s * L_ + (wr - .5) * .003) / .0068 * 2 * np.pi); H += on * amp * roll * (1 - (gum > .5)) * (1. if not palm else .7) * (sst(-.1, .15, s) if k == 1 else 1.)
        col = np.where((on & (gum < .5))[..., None], col * (1 + roll * .045)[..., None], col)
    gc = srgb(92, 96, 101) * (1 + (wr - .5) * .15)[..., None]; col = mix(col, gc, gum); H += gum * .0010; c.rough = c.rough * (1 - gum) + .66 * gum; dots = nat.worley(p, 420, 5)[0].reshape(c.sh); H += gum * .0004 * (1 - sst(.2, .5, dots)) * palm
    k_ = nrm(J['index1'] - J['pinky1']); mid = (J['index1'] + J['pinky1']) / 2; dn = nrm(J['middle1'] - S.WR * np.array([np.sign(p[..., 0].mean()), 1, 1])); u = (p - mid) @ dn; body = 1 - sst(-.012, -.004, u)
    if palm:
        g = body * sst(-.082, -.078, u); col = mix(col, gc * 1.05, g); rib = np.sin(u / .0062 * 6.283); H += g * (.0010 + .0006 * rib); c.rough = c.rough * (1 - g) + .7 * g
    else:
        for o in (-.018, .0, .018): dd = (p - mid) @ k_ - o; q = np.exp(-(dd / .0010) ** 2) * body * sst(-.075, -.06, u); H -= q * .0010; col = mix(col, col * .72, q * .5)
        g = ln(u + .058, .0085, c.px) * 1.; col = mix(col, ORANGE if c.patch.data['side'] == 'L' else SLATE, g); H += g * .0008
    H -= (np.abs(nat.fbm(p, 60, 3, .55, 83).reshape(c.sh) - .5) ** .8) * .0045 * (1 - gum)
    c.col, c.H = col, H; c.dustk = 1.5; return c
def glove_cuff(c):
    fabric_like(c); d = c.patch.wh[1] - c.sv; col, H = c.col, c.H; w = nat.fbm(np.stack([c.su * 9, c.sv * 26, c.su * 0], -1), 3, 3, .55, 91).reshape(c.sh); H -= np.abs(w - .5) ** .8 * .006
    m = ln(d - .017, .0065, c.px); col = mix(col, DARK, m); H += m * .0012; H += .002 * np.exp(-((d - .002) / .002) ** 2); col = mix(col, srgb(150, 146, 138), .7 * ln(d - .0015, .002, c.px))
    for q in (.0075, .0265): col, H = stitch(c, d - q, c.su, col, H)
    c.col, c.H = col, H; return c
def commcap(c):
    """white knit cap, slate ear cups with seam, orange piping at the rim"""
    ear = nat.bilin(np.nan_to_num(c.patch.data['ear']), c.th.ravel() * (c.patch.P.shape[1] - 1), c.t.ravel() * (c.patch.P.shape[0] - 1), False).reshape(c.sh)
    fabric_like(c); col, H = c.col * srgb(238, 238, 238) , c.H; kn = np.sin(c.p[..., 1] / .0024 * 6.283) * np.sin(c.p[..., 0] / .0024 * 6.283 + c.p[..., 2] / .0024 * 6.283); H += kn * .00018
    m = sst(.40, .43, ear); col = mix(col, srgb(52, 60, 70) * (1 + (c.f3 - .5) * .15)[..., None], m); H += m * .0012; e = np.exp(-((ear - .36) / .012) ** 2); H -= e * .0012; col = mix(col, col * .7, e * .6)
    x = c.p[..., 0]
    for q in (-.032, .032): dd = x - q; k = (c.p[..., 1] > 1.70) * (1 - m); H -= .0012 * np.exp(-(dd / .0009) ** 2) * k; col, H = stitch(c, dd - .004, c.p[..., 2] + c.p[..., 1], col, H, k)
    d = c.t * c.wt; col = mix(col, srgb(52, 60, 70), ln(d - .0035, .0035, c.px)); H += .0022 * np.exp(-((d - .003) / .003) ** 2); c.col, c.H = col, H; c.dustk = .0; c.rough[:] = .92; return c
def collar(c):
    plain(srgb(84, 92, 100), .9, 0., .0003, 900, .06)(c); rib = np.sin(c.th * 6.283 * 60); c.H += rib * .0007; c.col *= (1 + rib * .07)[..., None]; c.dustk = 0; return c
def liner(c):
    plain(srgb(150, 152, 150), .8, 0., .0002, 700, .05)(c); d = c.dir; a, b = d[..., 0] * 9, d[..., 1] * 9; q = np.minimum(np.abs(a % 1 - .5), np.abs(b % 1 - .5)); c.H -= .0035 * np.exp(-((.5 - q) / .06) ** 2) ; c.col *= (1 - .3 * np.exp(-((.5 - q) / .04) ** 2))[..., None]; c.dustk = 0; return c
def neckdam(c):
    plain(srgb(74, 78, 82), .85, 0., .0003, 700, .06)(c); w = np.sin(c.sv / .009 * 6.283); c.H += w * .0014; c.col *= (1 + w * .08)[..., None]; c.dustk = 0; return c
def fp_rim(c):
    """padded inner flange, machined lip, small engraved marks"""
    plain(srgb(58, 61, 65), .82, 0., .0003, 900, .10)(c); v = c.t; lip = sst(.47, .50, v); c.col = mix(c.col, srgb(128, 130, 133), lip); c.metal = lip * .9; c.rough = mix(c.rough[..., None], np.array([.42]), lip)[..., 0]; q = np.abs(((c.th * 26) % 1) - .5); c.H -= .0030 * np.exp(-((.5 - q) / .035) ** 2) * (1 - lip); c.H += (1 - lip) * .002 * np.sin(np.pi * np.clip(v / .47, 0, 1)); c.col = mix(c.col, c.col * .45, np.exp(-((v - .485) / .012) ** 2)); c.dustk = .05; return c
def lens(c): plain(srgb(12, 13, 20), .07, 0., 0, 700, .02)(c); c.dustk = .05; return c
def lamp_lens(c):
    plain(srgb(214, 216, 220), .12, 0., 0, 700, .02)(c); q = (c.p - c.patch.data['center']); a = np.hypot(np.hypot(q[..., 0], q[..., 1]), 0); r = a / .0185
    led = np.zeros(c.sh)
    for i in range(7): t = i * 2 * np.pi / 6; o = (0, 0) if i == 6 else (.0100 * np.cos(t), .0100 * np.sin(t)); led = np.maximum(led, 1 - sst(.0032, .0042, np.hypot(q[..., 0] - o[0], q[..., 1] - o[1])))
    c.col = mix(srgb(70, 72, 76) * np.ones(c.sh + (1,)), srgb(235, 232, 220), led); c.emis = np.clip(.12 + led, 0, 1); c.dustk = .05; return c
def pos(col):
    def f(c): plain(srgb(*col), .2, 0, 0)(c); c.emis = np.full(c.sh, .0); c.emisc = srgb(*col); c.emis += .9; c.dustk = .1; return c
    return f
P = dict(fp_rim=fp_rim, fabric=fabric, fabric_g=fabric_g, hood=hood, metal=metal_like(srgb(172, 173, 176), .34), metal_paint=paintw, anod_red=metal_like(srgb(150, 38, 30), .36), anod_blue=metal_like(srgb(38, 78, 132), .36), orange_metal=metal_like(ORANGE, .48, srgb(170, 170, 172), .35, 0., False),
  plastic_dark=metal_like(srgb(38, 40, 43), .52, srgb(92, 94, 96), .45, 0., False, .8), knob=metal_like(srgb(34, 36, 39), .5, srgb(120, 122, 124), .4, 0., False), dcu=dcu, pack=pack, pack_hatch=pack_hatch, pack_vent=pack_vent, tank=metal_like(srgb(190, 188, 182), .42, srgb(170, 170, 172), .4, .0, True),
  poslight_r=pos((210, 40, 30)), poslight_g=pos((40, 190, 90)), strap=strap, hose=hose, sole=sole, tread=tread, boot=boot, glove=glove, glove_cuff=glove_cuff, commcap=commcap, collar=collar, liner=liner, neckdam=neckdam, lens=lens, lamp_lens=lamp_lens,
  nametag=tag('nametag'), crewtag=tag('crewtag'), patch_mission=tag('mission'), patch_lab=tag('lab'), checklist=tag('checklist', .45, .0), pocket=pocket, pocketflap=pocket)

def fill(a, ok):
    if ok.all(): return a
    i = distance_transform_edt(~ok, return_distances=False, return_indices=True); return a[i[0], i[1]]

def run(g, ao):
    D = pickle.load(open(WORK + '/build.pkl', 'rb'))[g]; x = D['tex']; parts = D['parts']; ok = x['ok']; n_tex = len(x['t'])
    col = np.zeros((SIZE, SIZE, 3), np.float32); nor = np.zeros((SIZE, SIZE, 3), np.float32); nor[..., 2] = 1; orm = np.ones((SIZE, SIZE, 3), np.float32); emi = np.zeros((SIZE, SIZE, 3), np.float32); dustm = np.zeros((SIZE, SIZE), np.float32)
    idx = np.full((SIZE, SIZE), -1, np.int64); idx[ok] = np.arange(n_tex)
    pidimg = np.full((SIZE, SIZE), -1, np.int16); pidimg[ok] = x['pid']; yy, xx = np.nonzero(ok)
    from geo import frame
    for k, pt in enumerate(parts):
        x0, y0, w, h, rot = pt.isl; W, Hh = (h, w) if rot else (w, h); X0, X1, Y0, Y1 = max(x0 - 2, 0), min(x0 + W + 2, SIZE), max(y0 - 2, 0), min(y0 + Hh + 2, SIZE)
        m = pidimg[Y0:Y1, X0:X1] == k; I = idx[Y0:Y1, X0:X1]
        if not m.any(): print('empty', pt.part); continue
        I = fill(np.where(m, I, 0), m); c = C(); c.sh = I.shape; c.patch = pt; f = lambda a: a[I]; c.p = f(x['p']).astype(float); c.n = f(x['n']).astype(float); c.par = f(x['par']); c.su = c.par[..., 0] * pt.wh[0]; c.sv = c.par[..., 1] * pt.wh[1]
        c.px = pt.wh[0] / max(1, (w if not rot else w)); c.wth, c.wt = pt.wh
        if isinstance(pt, S.MeshPart): c.th, c.t = c.par[..., 0], c.par[..., 1]
        else: a, b = par_t(pt, c.par.reshape(-1, 2)); c.th, c.t = a.reshape(c.sh), b.reshape(c.sh)
        HCv = np.array([0, 1.690, -.028]); c.dir = nrm(c.p - HCv)
        if pt.data.get('knurl'):
            G = pt.P; ctr = G[:, :-1].mean(1); axv = nrm(ctr[-1] - ctr[0]) if np.linalg.norm(ctr[-1] - ctr[0]) > 1e-6 else np.array([0, 1., 0]); F = frame(axv); c.loc = (c.p - ctr[0]) @ F.T; c.nloc = c.n @ F.T
        nb = c.n; cav = np.zeros(c.sh)
        if pt.hi is not None:
            G = pt.hi; nv, nu = G.shape[:2]; Gn = S.grid_n(G[:, :-1]); Gn = np.concatenate([Gn, Gn[:, :1]], 1); q = nat.bilin(np.concatenate([G, Gn], 2), c.th.ravel() * (nu - 1), c.t.ravel() * (nv - 1), False); nb = nrm(q[:, 3:]).reshape(c.p.shape); hp = q[:, :3].reshape(c.p.shape)
            sm = S.smooth(G[:, :-1], 9, 9); dd = ((G[:, :-1] - sm) * Gn[:, :-1]).sum(2); dd = np.concatenate([dd, dd[:, :1]], 1); cav = nat.bilin(dd, c.th.ravel() * (nu - 1), c.t.ravel() * (nv - 1), False).reshape(c.sh)
        c.cav = cav; c.emis = None; P[pt.paint](c)
        # ---- normal: base (cloth) minus surface gradient of the painted height
        gx, gy = duals({**{q: x[q] for q in ('e1', 'e2', 'd1', 'd2')}, 't': x['t'][I].ravel()}, c.n.reshape(-1, 3)); gx = gx.reshape(c.p.shape); gy = gy.reshape(c.p.shape); Hc = c.H
        hx = np.gradient(Hc, axis=1); hy = np.gradient(Hc, axis=0); gr = hx[..., None] * gx + hy[..., None] * gy; gl = np.linalg.norm(gr, axis=-1, keepdims=True); gr = gr / np.maximum(1, gl / 1.4); Nt = nrm(nb - gr)
        # solve in three.js' derivative frame: T=gx, B=-gy (image up), both scaled by the larger one
        T, B = gx, -gy; s = 1 / np.maximum(np.maximum(np.linalg.norm(T, axis=-1), np.linalg.norm(B, axis=-1)), 1e-9)[..., None]; T = np.nan_to_num(T); B = np.nan_to_num(B); T = T * s; B = B * s; Mx = np.stack([T, B, c.n], -1); det = np.linalg.det(Mx); bad = ~(np.abs(det) >= .05); Mx[bad] = np.eye(3)
        ts = np.linalg.solve(Mx, Nt[..., None])[..., 0]; ts[bad] = (0, 0, 1); ts[..., 2] = np.maximum(ts[..., 2], .08); ts = nrm(ts)
        # ---- occlusion, grime, dust
        A_ = ao[Y0:Y1, X0:X1]; A_ = fill(A_, m); occ = np.clip(A_, 0, 1) * np.clip(1 + cav * 70, .45, 1); cl = c.col
        if pt.paint in ('commcap', 'collar', 'neckdam', 'liner'): occ = .45 + .55 * occ
        if pt.part == 'fp_rim': occ = np.ones_like(occ)
        n1 = nat.fbm(c.p, 16, 5, .6, 101).reshape(c.sh); n2 = nat.fbm(c.p, 130, 3, .6, 103).reshape(c.sh); y = c.p[..., 1]
        dk = c.dustk; isfab = pt.group == 'soft' and pt.paint not in ('commcap', 'collar', 'plastic_dark')
        lv = .06 + .95 * np.exp(-np.maximum(y - .03, 0) / .21) + .24 * np.exp(-((y - .50) / .10) ** 2) * (pt.data.get('name', '').startswith('leg')) * np.clip(-c.n[..., 2] + .35, 0, 1) + .10 * np.clip(1.2 - y, 0, 1)
        if pt.part in ('glove', 'gauntlet'): lv = .30 + 0 * y + .25 * bool(pt.data.get('palm'))
        if g == 'scan': lv = .07 + .10 * np.clip(-c.n[..., 1], 0, 1)
        cavd = np.clip(-cav * 160, 0, 1) if pt.hi is not None else 0; up = np.clip(c.n[..., 1], 0, 1) * .25
        du = np.clip((lv * dk + (.22 * cavd + up * .5) * (dk > .2) * min(dk, 1)) * (0.35 + 1.5 * sst(.30, .72, n1 * .75 + n2 * .35)), 0, .92); cl = mix(cl, DUST * (1 - cavd * .25 if np.ndim(cavd) == 0 else (1 - cavd * .25)[..., None]) * (1 + (n2 - .5) * .22)[..., None], du * .82); c.rough = c.rough * (1 - du) + .95 * du; c.metal = c.metal * (1 - du * .9)
        cl = cl * (1 - .30 * (1 - occ))[..., None] if dk > .2 else cl; cl = mix(cl, cl * srgb(226, 214, 192), (1 - occ) * .6)
        sl = (slice(Y0, Y1), slice(X0, X1)); col[sl][m] = np.clip(cl, 0, 1)[m]; nor[sl][m] = ts[m]; orm[sl][m] = np.stack([np.clip(occ, .06, 1), np.clip(c.rough, .05, 1), np.clip(c.metal, 0, 1)], -1)[m]
        if c.emis is not None: emi[sl][m] = (c.emis[..., None] * getattr(c, 'emisc', srgb(255, 246, 228)))[m]
    ok2 = pidimg >= 0; col = fill(col, ok2); nor = fill(nor, ok2); orm = fill(orm, ok2)
    sv = lambda a, n: Image.fromarray((np.clip(a, 0, 1) * 255 + .5).astype(np.uint8)).save(f'{WORK}/{n}.png')
    sv(col, f'suit_{g}_color'); sv(nor * .5 + .5, f'suit_{g}_normal'); sv(orm, f'suit_{g}_orm')
    if g == 'hard': sv(emi, 'suit_hard_emissive')
if __name__ == '__main__':
    for g in (sys.argv[1].split(',') if len(sys.argv) > 1 else ('soft', 'hard')):
        f = f'{WORK}/ao_{g}.npy'; ao = np.load(f) if os.path.exists(f) else np.ones((SIZE, SIZE), np.float32)
        if ao.shape[0] != SIZE: ao = np.asarray(Image.fromarray(ao.astype(np.float32)).resize((SIZE, SIZE), Image.BILINEAR))
        t = time.time(); run(g, ao); print(g, round(time.time() - t, 1), 's')
