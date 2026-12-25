"""Handheld field spectrometer 'Horcher' -> scanner.glb. Origin = middle of the pistol grip, -Z = measuring direction, +Y up."""
import sys, pickle
from common import *
from geo import *
import build, paint, decals, nat, subprocess
from gltfw import Glb
from PIL import Image, ImageDraw
SZ = 1024
def model():
    M = Model(); k = dict(bone='root'); X, Y, Z = A(1, 0, 0), A(0, 1, 0), A(0, 0, 1)
    M.add(rbox(A(0, .004, .004), (.030, .104, .040), .012, 'grip', R=np.stack([X, nrm(A(0, 1, .20)), nrm(A(0, -.20, 1))]), seg=3, div=(0, 3, 0), paint='s_grip', **k))
    M.add(rbox(A(0, .088, -.020), (.066, .062, .190), .010, 'body', seg=2, div=(1, 1, 3), paint='s_body', **k))
    M.add(rbox(A(0, .052, -.050), (.040, .020, .090), .006, 'rail', seg=1, paint='plastic_dark', **k))
    M.add(tube(bez([A(0, .058, -.036), A(0, .030, -.046), A(0, -.012, -.044), A(0, -.042, -.022), A(0, -.050, .002)], 12), .0045, 'guard', 8, paint='plastic_dark', **k)); M.add(rbox(A(0, .036, -.022), (.010, .024, .008), .003, 'trigger', seg=1, paint='orange_metal', **k))
    # sensor head
    c = A(0, .090, -.115)
    M.add(lathe([(.020, -.004), (.034, .000), (.036, .006), (.036, .030), (.034, .034), (.038, .037), (.040, .042), (.040, .062), (.037, .066), (.032, .066), (.030, .056)], c, -Z, 'head', 36, paint='s_head', knurl=.040, **k))
    M.add(lathe([(.030, .056), (.018, .0595), (0, .061)], c, -Z, 'lens', 28, paint='s_lens', dens=1.3, center=c, **k))
    M.add(lathe([(.0385, .010), (.0405, .012), (.0405, .022), (.0385, .024)], c, -Z, 'bumper', 36, paint='orange_metal', **k))
    # rear display head tilted to the user
    R = np.stack([X, nrm(A(0, 1, -.62)), nrm(A(0, .62, 1))]); q = A(0, .148, .052)
    M.add(rbox(q, (.112, .074, .020), .006, 'disp', R=R, seg=2, div=(1, 1, 0), paint='s_disp', frame=(q, R), dens=1.2, **k)); M.add(rbox(A(0, .126, .046), (.040, .034, .030), .006, 'neck', seg=1, paint='plastic_dark', **k))
    for s in (-1, 1):
        M.add(lathe([(.007, 0), (.007, .004), (.0055, .0055), (0, .0055)], q + R[0] * s * .0485 + R[1] * .016 + R[2] * .010, R[2], 'btn', 12, paint='orange_metal' if s > 0 else 'knob', **k)); M.add(lathe([(.007, 0), (.007, .004), (.0055, .0055), (0, .0055)], q + R[0] * s * .0485 - R[1] * .010 + R[2] * .010, R[2], 'btn', 12, paint='knob', **k))
        M.add(lathe([(.0125, -.002), (.0125, .004), (.0105, .006), (.004, .006), (0, .0045)], A(s * .033, .092, -.060), X * s, 'bolt', 18, paint='metal', **k))
    # side antenna / contact microphone rod and tether eye
    M.add(tube([A(.040, .108, .040), A(.040, .108, -.150), A(.040, .108, -.196)], .0032, 'rod', 8, paint='metal', **k)); M.add(lathe([(.0055, 0), (.0065, .004), (.0065, .016), (.003, .020), (0, .0205)], A(.040, .108, -.196), -Z, 'rodtip', 12, paint='anod_blue', **k))
    for z in (.0, -.085): M.add(rbox(A(.037, .106, z), (.014, .016, .012), .003, 'clamp', seg=1, paint='plastic_dark', **k))
    th = np.linspace(0, 2 * np.pi, 15); M.add(tube(A(0, -.058, .014) + np.stack([0 * th, np.cos(th) * .010, np.sin(th) * .010], 1), .0022, 'eye', 6, caps=False, paint='metal', **k)); return M, q, R
s_ = paint.srgb
def s_grip(c): paint.plain(s_(44, 46, 49), .78, 0, .0002, 900, .1)(c); w = nat.worley(c.p, 330, 3)[0].reshape(c.sh); c.H += .0009 * (1 - paint.sst(.25, .5, w)); return c
def s_body(c):
    paint.paintw(c); x, y, z = np.moveaxis(c.p, -1, 0); n = c.n; side = np.abs(n[..., 0]) > .7; g = np.minimum(np.abs(z - .030), np.abs(z + .072)); c.H -= .0011 * np.exp(-(g / .0008) ** 2); c.col = paint.mix(c.col, c.col * .5, paint.ln(g, .0006, c.px) * .8); m = paint.ln(y - .066, .0045, c.px) * side; c.col = paint.mix(c.col, paint.ORANGE, m)
    if side.mean() > .5:
        sg = np.sign(n[..., 0].mean()); u = (-z * sg + .02 * sg) / .10 + .5; im = LAB; o = nat.bilin(im, np.clip(u, 0, 1).ravel() * 799, np.clip((.112 - y) / .030, 0, 1).ravel() * 239, False).reshape(c.sh + (4,)); a = o[..., 3] * (u > 0) * (u < 1) * (y < .112) * (y > .082); c.col = paint.mix(c.col, o[..., :3], a)
    return c
def s_head(c): paint.metal_like(s_(70, 73, 77), .42, s_(150, 150, 152), .35)(c); return c
def s_lens(c):
    paint.plain(s_(14, 16, 24), .06, 0, 0)(c); q = c.p - c.patch.data['center']; r = np.hypot(q[..., 0], q[..., 1]); c.col = paint.mix(c.col, s_(52, 54, 58), paint.ln(r - .021, .0015, .0003)); a = np.arctan2(q[..., 1], q[..., 0]); d = np.zeros(c.sh)
    for i in range(6): d = np.maximum(d, 1 - paint.sst(.0016, .0022, np.hypot(q[..., 0] - .0255 * np.cos(i * 1.0472), q[..., 1] - .0255 * np.sin(i * 1.0472))))
    c.col = paint.mix(c.col, s_(200, 190, 170), d); c.dustk = 0; return c
def s_disp(c):
    paint.metal_like(s_(40, 42, 45), .55, s_(100, 102, 104), .45, 0., False, .7)(c); q, R = c.patch.data['frame']; l = (c.p - q) @ R.T; m = np.maximum(np.abs(l[..., 0]) - .0395, np.abs(l[..., 1]) - .0275); on = (c.n @ R[2]) > .7; c.H -= .0012 * on * (1 - paint.sst(-.0006, .0004, m)); c.rough = np.where(on & (m < 0), .12, c.rough); return c
paint.P.update(s_grip=s_grip, s_body=s_body, s_head=s_head, s_lens=s_lens, s_disp=s_disp)
def label():
    im = Image.new('RGBA', (800, 240), (0, 0, 0, 0)); d = ImageDraw.Draw(im); decals.text(d, (400, 90), 'HORCHER 3', decals.font('b', 130), decals.NAVY, 10); decals.text(d, (400, 195), 'SPEKTRAL  ·  AKUSTIK', decals.font('s', 56), decals.GREY, 8); return np.asarray(im, float) / 255
LAB = label()
def screen():
    im = Image.new('RGB', (512, 384), (3, 7, 9)); d = ImageDraw.Draw(im); B, C, O = (143, 183, 201), (237, 230, 214), (255, 122, 51); d.text((16, 10), 'HORCHER', font=decals.font('r', 28), fill=B); d.text((496, 10), 'BEREIT', font=decals.font('o', 28), fill=C, anchor='ra'); d.line((16, 50, 496, 50), fill=(50, 66, 74), width=2); x = np.arange(480); rng = np.random.default_rng(2)
    y = 40 * np.exp(-((x - 120) / 9) ** 2) + 90 * np.exp(-((x - 210) / 6) ** 2) + 60 * np.exp(-((x - 260) / 14) ** 2) + 120 * np.exp(-((x - 352) / 7) ** 2) + rng.normal(0, 2.5, 480) + 12; d.line([(16 + a, 280 - b) for a, b in zip(x, y)], fill=B, width=3)
    for i in range(9): d.line((16 + i * 60, 284, 16 + i * 60, 294), fill=(90, 110, 120), width=2)
    d.text((16, 312), 'CH4', font=decals.font('r', 28), fill=B); d.text((110, 312), 'H2O', font=decals.font('r', 28), fill=B); d.rectangle((210, 322, 496, 344), outline=(50, 66, 74), width=2); d.rectangle((213, 325, 340, 341), fill=O); return im
def main():
    M, q, R = model(); layout(M.p, SZ, 5); m = build.group_mesh(M.p, 0); N = corner_normals(m['V'], m['F']); x = build.texels(m, N, SZ); mo = {}; pickle.dump({'scan': dict(parts=M.p, mesh={0: (m, N)}, tex=x)}, open(WORK + '/build_scan.pkl', 'wb'))
    # paint with the shared painter
    op = pickle.load; paint.SIZE = SZ; src = WORK + '/build.pkl'
    class Shim:  # redirect the painter to the scanner model
        load = staticmethod(lambda f: op(open(WORK + '/build_scan.pkl', 'rb')))
    paint.pickle = Shim; paint.run('scan', np.full((SZ, SZ), .85, np.float32)); G = Glb(); W = lambda n, q_: (Image.open(f'{WORK}/{n}.png').convert('RGB').save(f'{WORK}/{n}.webp', quality=q_), G.image(f'{WORK}/{n}.webp', n))[1]
    c, o, n = W('suit_scan_color', 88), W('suit_scan_orm', 86), W('suit_scan_normal', 90); mt = G.mat('scanner', pbrMetallicRoughness=dict(baseColorTexture=dict(index=c), metallicRoughnessTexture=dict(index=o), metallicFactor=1., roughnessFactor=1.), normalTexture=dict(index=n), occlusionTexture=dict(index=o)); import export as E
    P, nn, uv, I, _, _ = E.split(m, N, np.ones((len(m['V']), 4)), SZ); r = G.node('scanner'); G.node('scanner_body', r, mesh=G.mesh('scanner_body', P, nn, uv, I, mt))
    screen().save(WORK + '/scan_screen.webp', quality=92); t = G.image(WORK + '/scan_screen.webp', 'scanner_screen'); ms = G.mat('scanner_screen', pbrMetallicRoughness=dict(baseColorFactor=[.01, .012, .014, 1.], metallicFactor=0., roughnessFactor=.15), emissiveTexture=dict(index=t), emissiveFactor=[1., 1., 1.])
    V = np.array([[-.037, .026, 0], [.037, .026, 0], [-.037, -.0255, 0], [.037, -.0255, 0]]) @ R + R[2] * .0104; G.node('scanner_screen', r, translation=(q).tolist(), mesh=G.mesh('scanner_screen', V, np.tile(R[2], (4, 1)), np.array([[0, 0], [1, 0], [0, 1], [1, 1.]]), np.array([[0, 2, 1], [1, 2, 3]]), ms)); G.node('scanner_emitter', r, translation=[0, .090, -.182])
    G.j['scenes'][0]['name'] = 'Scanner'; G.save(WORK + '/scanner.glb'); print('scanner tris', len(I), os.path.getsize(WORK + '/scanner.glb') / 1e6)
if __name__ == '__main__': main()
