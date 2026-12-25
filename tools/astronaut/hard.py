"""Rigid suit hardware, helmet, life support pack, boots. Game space (Y up, facing -Z)."""
from geo import *
from skeleton import *
HC = A(0, 1.690, -.028); HR = .168            # helmet bubble centre / radius
FWD = nrm(A(0, -.07, -1)); PHI = 61.          # opening axis (slightly down) / half angle of face opening

def polar(c, r, ax, ph0, ph1, nv, nu, up=(0, 1, 0), rf=None, zfun=None):
    F = frame(ax, up); ph = np.radians(np.linspace(ph0, ph1, nv)); th = np.linspace(0, 2 * np.pi, nu + 1)
    d = (np.sin(ph)[:, None, None] * (np.cos(th)[None, :, None] * F[2] + np.sin(th)[None, :, None] * F[0]) + np.cos(ph)[:, None, None] * F[1])
    R = r if rf is None else rf(np.degrees(ph)[:, None], th[None], d)
    R = np.broadcast_to(R, d.shape[:2])
    return c + d * R[..., None]

def helmet(M):
    k = dict(bone='chest')
    # fabric covered hood: grows out of the bezel, puffs to house lamps, dives into collar and pack
    def rf(ph, th, d):
        y, z, x = d[..., 1], d[..., 2], np.abs(d[..., 0])
        r = HR + .019 + .010 * np.clip((ph - 63) / 14, 0, 1)
        r = r + .012 * np.exp(-((x - .62) / .26) ** 2 - ((y - .62) / .26) ** 2) * np.clip((ph - 62) / 10, 0, 1)      # lamp shoulders
        r = r + .010 * np.exp(-(x / .2) ** 2) * np.clip((y - .3) / .5, 0, 1) * np.clip((ph - 66) / 12, 0, 1)       # centre spine
        r = r + .018 * np.clip(-y, 0, 1) * np.clip((ph - 62) / 20, 0, 1)
        return r + .02 * np.clip(z, 0, 1)
    M.add(Patch(polar(HC, HR, FWD, PHI + 1.5, 150, 21, 52, rf=rf), 'hood', 'hood', lod=(2, 2), dens=1.0, flip=True, **k))
    # bezel: machined ring
    s, c = np.sin(np.radians(PHI)), np.cos(np.radians(PHI)); r0 = HR * s; h0 = HR * c
    pr = [(r0 + .001, h0 - .010), (r0 + .001, h0 + .006), (r0 + .004, h0 + .0085), (r0 + .012, h0 + .0085), (r0 + .0155, h0 + .005), (r0 + .0155, h0 - .003), (r0 + .021, h0 - .005), (r0 + .021, h0 - .016)]
    M.add(lathe(pr[::-1], HC, FWD, 'bezel', 56, paint='metal', lod=(1, 2), bezel=True, **k))
    # visor pivots at both ears (rotation axis = X through HC)
    for sg in (-1, 1):
        ax = A(sg, 0, 0); b = HC + ax * (HR + .010) + A(0, 0, -.004)
        M.add(lathe([(.034, -.02), (.034, .010), (.031, .0135), (.024, .0135), (.0225, .0165), (.0205, .0165), (.0205, .0215), (.0185, .0235), (.008, .0235), (.007, .021), (0, .021)], b, ax, 'pivot', 18, paint='metal', knurl=.0205, **k))
        # tab / pull handle
        M.add(rbox(b + A(sg * .018, -.030, -.012), (.010, .034, .014), .003, 'pivot_tab', paint='orange_metal', seg=1, **k))
    # lamps: two per side in a bracket
    for sg in (-1, 1):
        for i, (px, py, pz, r) in enumerate(((.118, 1.822, -.128, .0215), (.150, 1.775, -.110, .0215))):
            ax = nrm(A(sg * .06, -.10, -1)); b = A(sg * px, py, pz)
            M.add(lathe([(r * .82, -.055), (r * .98, -.050), (r * .98, -.028), (r * 1.06, -.026), (r * 1.06, .008), (r, .012), (r * .88, .012), (r * .86, .004)], b, ax, 'lamp', 20, paint='metal', knurl=r * 1.06, **k))
            M.add(lathe([(r * .86, .004), (r * .5, .006), (0, .0068)], b, ax, 'lamp_lens', 20, paint='lamp_lens', bone='chest', center=b, dens=1.4))
        M.add(rbox(A(sg * .134, 1.800, -.088), (.070, .030, .040), .008, 'lamp_bracket', R=frame(nrm(A(sg * .55, .84, 0)), (0, 0, 1)), paint='plastic_dark', seg=1, **k))
    # camera, starboard brow
    b = A(.062, 1.886, -.118)
    M.add(rbox(b, (.042, .034, .058), .006, 'cam', paint='plastic_dark', seg=1, **k))
    M.add(lathe([(.015, -.004), (.015, .010), (.0135, .012), (.011, .012), (.0105, .006)], b + A(0, 0, -.029), (0, 0, -1), 'cam_ring', 18, paint='metal', **k))
    M.add(lathe([(.0105, .006), (.006, .0085), (0, .0092)], b + A(0, 0, -.029), (0, 0, -1), 'cam_lens', 14, paint='lens', **k))
    # inside liner: vent pad behind the head and neck dam
    M.add(Patch(polar(HC, HR - .003, FWD, 179.5, 70, 13, 32), 'liner', 'liner', dens=.7, flip=True, **k))
    def dam():
        F = frame(nrm(A(0, -.42, 1)) * -1, (0, 1, 0)); out = []
        th = np.linspace(0, 2 * np.pi, 41); rows = []
        for t in np.linspace(0, 1, 7):
            c0 = A(0, 1.560, -.022) * (1 - t) + A(0, 1.545, .012) * t; r = (.150 * (1 - t) + .066 * t); sink = -.030 * np.sin(np.pi * t)
            n = nrm(A(0, 1, -.42)); a = A(1, 0, 0); bb = np.cross(n, a)
            rows.append(c0 + n * sink + r * (np.cos(th)[:, None] * bb * -1 + np.sin(th)[:, None] * a))
        return np.array(rows)
    P = dam(); q = Patch(P, 'neckdam', 'neckdam', dens=.6, **k); 
    M.add(q)

def dcu(M):
    k = dict(bone='chest'); c = A(0, 1.345, -.205); R = frame(nrm(A(0, .985, -.17)), (0, 0, -1)); R = np.stack([-R[0], R[1], -R[2]]) if R[0][0] < 0 else R
    # local: x right, y up, z back  (front face = -z)
    y = nrm(A(0, 1, -.16)); x = A(1, 0, 0); z = np.cross(x, y); R = np.stack([x, y, z])
    P = lambda a, b, e: c + a * x + b * y + e * z
    def warp(q):  # tapered body
        q = q.copy(); q[..., 0] *= 1 - .16 * np.clip((q[..., 1] + .06) / .12, 0, 1) * 1; return q
    M.add(rbox(P(0, 0, .012), (.212, .128, .062), .010, 'dcu', R=R, div=(1, 1, 0), warp=warp, paint='dcu', dens=1.5, frame=(c, R), **k))
    M.add(rbox(P(0, .008, -.026), (.150, .092, .020), .006, 'dcu_face', R=R, sides='xXyYz', paint='dcu', dens=1.8, frame=(c, R), **k))
    # display hood
    for s in (-1, 1): M.add(rbox(P(s * .0385 - .0235, .030, -.040), (.004, .036, .016), .0015, 'disp_side', R=R, paint='plastic_dark', seg=1, **k))
    M.add(rbox(P(-.0235, .0500, -.041), (.082, .004, .020), .0015, 'disp_top', R=R, paint='plastic_dark', seg=1, **k))
    # rotary, toggles, buttons
    M.add(lathe([(.0145, 0), (.0145, .004), (.0125, .005), (.0125, .015), (.011, .0165), (0, .0165)], P(.046, .030, -.036), -z, 'knob', 20, paint='knob', knurl=.0125, dens=1.5, **k))
    M.add(rbox(P(.046, .030, -.0535), (.0045, .024, .006), .0015, 'knob_bar', R=R @ np.eye(3), paint='orange_metal', seg=1, **k))
    for i in range(4):
        q = P(-.050 + i * .0215, -.018, -.036)
        M.add(lathe([(.0052, 0), (.0052, .004), (.0028, .005), (.0024, .010), (.0036, .017), (.0030, .0195), (0, .0200)], q, nrm(-z + .35 * y * (1 if i != 2 else -1)), 'toggle', 10, paint='metal', **k))
        for s in (-1, 1): M.add(rbox(q + s * .0095 * x - .007 * z, (.0022, .016, .014), .001, 'guard', R=R, paint='metal', seg=1, keep=False, **k))
    M.add(rbox(P(.050, -.022, -.0385), (.026, .015, .008), .0025, 'rocker', R=R, paint='orange_metal', seg=1, **k))
    # lower manifold with connectors + hoses that wrap under the arms to the pack
    M.add(rbox(P(0, -.082, .010), (.150, .040, .050), .010, 'manifold', R=R, paint='metal_paint', seg=2, **k))
    for i, s in enumerate((-1, -.33, .33, 1)):
        q = P(s * .052, -.084, -.014); M.add(lathe([(.0135, 0), (.0135, .008), (.0155, .009), (.0155, .019), (.0130, .021), (.0130, .026), (.009, .028), (0, .028)], q, nrm(-z - .5 * y), 'conn', 18, paint='anod_red' if i == 0 else 'anod_blue' if i == 3 else 'metal', knurl=.0155, **k))
    for s in (-1, 1):
        a = P(s * .088, -.085, .005)
        path = bez([a, a + A(s * .038, -.012, -.010), A(s * .185, 1.262, -.150), A(s * .226, 1.255, -.060), A(s * .230, 1.262, .060), A(s * .215, 1.285, .150), A(s * .180, 1.300, .185)], 26)
        M.add(tube(path, .0125, 'hose', 10, paint='hose', lod=(2, 2), **k))
        M.add(lathe([(.0135, -.004), (.0175, -.002), (.0175, .016), (.0145, .018), (.0125, .024)], a + A(s * .000, 0, 0), nrm(A(s * 1., -.3, -.2)), 'hose_fit', 16, paint='anod_red' if s < 0 else 'anod_blue', knurl=.0175, **k))
        # attachment plates of the DCU on the vest
        M.add(rbox(P(s * .118, .035, .022), (.030, .030, .020), .005, 'latch', R=R, paint='metal', seg=1, **k))
    return c, R

def display(M):
    c = A(0, 1.345, -.205); y = nrm(A(0, 1, -.16)); x = A(1, 0, 0); z = np.cross(x, y); P = lambda a, b, e: c + a * x + b * y + e * z
    g = np.array([[P(-.0235 + sx * .036, .030 + sy * .0175, -.0366) for sx in (1, -1)] for sy in (-1, 1)])
    return g   # rows bottom->top; columns right->left as seen by the wearer (upright for a viewer facing the astronaut)

def pack(M):
    k = dict(bone='chest'); c = A(0, 1.462, .272); tilt = .055
    y = nrm(A(0, 1, tilt)); x = A(1, 0, 0); z = np.cross(x, y); R = np.stack([x, y, z]); P = lambda a, b, e: c + a * x + b * y + e * z
    W, H, D = .492, .800, .215
    def warp(q):
        q = q.copy(); t = q[..., 1] / (H / 2); back = np.clip(q[..., 2] / (D / 2), -1, 1) * .5 + .5
        q[..., 0] *= 1 - .10 * np.clip(t, 0, 1) ** 2 * 1 - .05 * np.clip(-t - .3, 0, 1)
        q[..., 0] *= 1 - .085 * back; q[..., 2] -= .055 * np.clip((t - .55) / .45, 0, 1) ** 1.5 * back + .06 * np.clip((-t - .62) / .38, 0, 1) ** 1.5 * back
        q[..., 1] -= .012 * back * np.sign(t) * np.abs(t) ** 4
        return q
    fr = (c, R, W, H, D)
    M.add(rbox(P(0, 0, 0), (W, H, D), .036, 'pack', R=R, seg=3, div=(5, 9, 2), warp=warp, paint='pack', dens=.92, frame=fr, lod=(2, 2), **k))
    M.add(rbox(A(0, 1.40, .165), (.330, .420, .070), .020, 'backplate', seg=2, paint='metal_paint', **k))
    # hard base frame + bumper, hatch, handles
    M.add(rbox(P(0, -H / 2 + .012, -.008), (W * .93, .050, D * .86), .014, 'pack_base', R=R, seg=2, paint='metal_paint', **k))
    zb = D / 2 - .002
    M.add(rbox(P(0, -.075, zb - .002), (.250, .330, .022), .010, 'pack_hatch', R=R, seg=2, div=(1, 2, 0), sides='xXyYZ', paint='pack_hatch', frame=fr, **k))
    M.add(rbox(P(0, .150, zb - .012), (.330, .052, .034), .010, 'pack_vent', R=R, seg=2, div=(2, 0, 0), sides='xXyYZ', paint='pack_vent', frame=fr, **k))
    for s in (-1, 1):
        for yy in (-.19, .04): M.add(rbox(P(s * .133, yy, zb + .001), (.022, .040, .020), .003, 'latch', R=R, seg=1, paint='metal', **k))
        # side grab rails
        h = [P(s * W * .455, .20, .02), P(s * (W * .455 + .034), .185, .02), P(s * (W * .46 + .036), .10, .02), P(s * (W * .47 + .034), .015, .02), P(s * W * .475, .0, .02)]
        M.add(tube(bez(h, 14), .0068, 'rail', 8, paint='orange_metal', **k))
        for yy in (.20, .0): M.add(lathe([(.015, -.004), (.015, .004), (.011, .006), (0, .006)], P(s * W * (.455 if yy else .478), yy, .02), x * s, 'railfoot', 12, paint='metal', **k))
        # lower tanks peeking out under the cover
        M.add(lathe([(0, -.105), (.022, -.100), (.036, -.082), (.038, -.06), (.038, .06), (.036, .082), (.022, .100), (0, .105)], P(s * .105, -H / 2 - .010, -.012), x, 'tank', 18, paint='tank', **k))
        # position light (emissive)
        M.add(lathe([(.011, 0), (.011, .006), (.008, .012), (0, .014)], P(s * .172, .285, zb - .032), nrm(z + .3 * y), 'poslight', 12, paint='poslight_r' if s < 0 else 'poslight_g', **k))
    # recharge ports low port side, antenna blade, umbilical stub
    for i, a in enumerate((-.045, 0, .045)): M.add(lathe([(.016, -.01), (.016, .008), (.0185, .009), (.0185, .017), (.012, .019), (0, .019)], P(a, -.300, zb - .030), nrm(z - .35 * y), 'conn', 18, paint=('anod_blue', 'metal', 'anod_red')[i], knurl=.0185, **k))
    M.add(tube(bez([P(-.185, .355, -.02), P(-.189, .42, -.015), P(-.194, .50, -.005), P(-.198, .575, .012)], 8), [.0042, .0038, .0034, .003, .0027, .0024, .0022, .0022], 'antenna', 6, paint='plastic_dark', **k))
    M.add(lathe([(.013, -.03), (.013, .012), (.009, .020), (.006, .036), (0, .037)], P(-.185, .350, -.02), y, 'antenna_base', 14, paint='plastic_dark', **k))
    # shoulder harness straps from pack over the hard torso
    for s in (-1, 1):
        q = bez([A(s * .115, 1.60, .150), A(s * .120, 1.585, .075), A(s * .128, 1.548, -.06), A(s * .122, 1.500, -.150), A(s * .112, 1.445, -.182), A(s * .105, 1.40, -.186)], 16); dq = q - HC; rq = np.linalg.norm(dq, axis=1, keepdims=True); q = HC + dq / rq * np.maximum(rq, HR + .040)
        T = nrm(np.gradient(q, axis=0)); X = np.tile(A(1., 0, 0), (16, 1)); X = nrm(X - T * (X * T).sum(1, keepdims=True)); N = np.cross(X, T); N *= np.sign((N * (q - A(0, 1.45, 0))).sum(1, keepdims=True))
        w, h = .021, .0042; prof = [(-w, -h), (-w, h), (-w * .9, h * 1.5), (w * .9, h * 1.5), (w, h), (w, -h)]
        G = np.stack([q + a * X + b * N for a, b in prof], 1)
        if np.cross(G[0, 2] - G[0, 3], G[1, 2] - G[0, 2]) @ N[0] > 0: pass
        M.add(Patch(G, 'strap', 'strap', flip=np.cross(G[4, 3] - G[4, 2], G[5, 2] - G[4, 2]) @ N[4] < 0, **k))
        M.add(rbox(q[9] + N[9] * .008, (.052, .030, .010), .003, 'buckle', R=np.stack([X[9], T[9], np.cross(X[9], T[9])]), seg=1, paint='metal', **k))

def limbs(M):
    for s, m in (('L', -1), ('R', 1)):
        f = lambda p: A(p[0] * m, p[1], p[2]); D_ = nrm(f(FORE_DIR)); U_ = nrm(f(ARM_DIR))
        # wrist disconnect: glove side ring (hand bone) and sleeve ring
        w = f(WR); col = 'anod_red' if m < 0 else 'anod_blue'
        M.add(lathe([(.046, -.050), (.0535, -.046), (.0535, -.034), (.0505, -.032), (.0505, -.028), (.055, -.026), (.055, -.016), (.050, -.012), (.0455, -.010)], w, D_, 'wrist_ring', 36, paint=col, knurl=.055, bone='hand_' + s))
        # elbow... tether loop on forearm, wrist mirror (port side) 
        ax = nrm(np.cross(D_, A(0, 0, -1))); 
        # hip bearing band
        H = f(HIP); K = f(KNEE)
        # boot
        boot(M, s, m)
        # waist D-ring and tether hardware
        b = A(m * .213, 1.040, -.055); n = nrm(A(m, 0, -.35))
        M.add(rbox(b, (.034, .050, .012), .004, 'dring_plate', R=np.stack([nrm(np.cross(A(0, 1, 0), n)), A(0, 1, 0), n]), paint='metal', seg=1, bone='hips'))
        th = np.linspace(0, 2 * np.pi, 17); t = nrm(np.cross(A(0, 1, 0), n)); ring = b + n * .012 + A(0, -.020, 0) + (np.cos(th)[:, None] * t * .019 + np.sin(th)[:, None] * A(0, -1, 0) * .017)
        M.add(tube(ring, .0032, 'dring', 6, caps=False, paint='metal', bone='hips'))
    # starboard: retractable tether reel + carabiner on its own bone (secondary motion)
    b = A(.222, 1.075, .035); n = nrm(A(1, 0, .15))
    M.add(lathe([(.034, -.012), (.034, .012), (.031, .016), (.020, .016), (.018, .019), (0, .019)], b, n, 'reel', 24, paint='plastic_dark', knurl=.034, bone='hips'))
    p0 = b + A(.004, -.034, 0); M.add(tube(bez([p0 + A(0, .01, 0), p0 + A(.002, -.03, .002), p0 + A(.003, -.075, .002)], 6), .0032, 'cord', 6, paint='orange_metal', bone='tether_R'))
    q = p0 + A(.003, -.118, .002); th = np.linspace(0, 2 * np.pi, 21)
    e = np.stack([np.zeros(21), np.cos(th) * .043, np.sin(th) * .021 * (1 + .25 * np.cos(th))], 1) + q; M.add(tube(e, .0042, 'biner', 8, caps=False, paint='metal', bone='tether_R'))
    M.add(tube([q + A(0, .036, .017), q + A(0, 0, .0215), q + A(0, -.030, .0165)], .0055, 'biner_gate', 8, paint='anod_blue', bone='tether_R'))
    # port: small pouch-side tool holster with hex driver handle
    b = A(-.224, 1.045, .040)
    M.add(rbox(b, (.026, .085, .055), .008, 'holster', paint='fabric_g', seg=2, bone='hips'))
    M.add(lathe([(.0075, -.05), (.0075, .015), (.012, .020), (.0125, .075), (.010, .080), (0, .080)], b + A(-.004, .036, 0), nrm(A(-.05, 1, -.1)), 'tool', 12, paint='orange_metal', bone='hips'))

def outline(n=56):
    """sole outline right foot, z toward heel (+) toe (-). returns n+1 closed pts (x,z), starts at heel"""
    c = np.array([(0, .098), (.026, .092), (.040, .070), (.043, .035), (.043, -.01), (.049, -.060), (.055, -.110), (.053, -.155), (.040, -.190), (.016, -.210), (-.012, -.210), (-.036, -.194), (-.049, -.160), (-.050, -.110), (-.042, -.055), (-.037, -.01), (-.038, .035), (-.036, .070), (-.024, .092), (0, .098)], float)
    from scipy.interpolate import CubicSpline
    t = np.r_[0, np.cumsum(np.linalg.norm(np.diff(c, axis=0), axis=1))]; return CubicSpline(t, c, bc_type='periodic')(np.linspace(0, t[-1], n + 1)) * np.array([1.12, 1.03])

def boot(M, s, m):
    o = outline(40); org = A(m * ANK[0], 0, ANK[2] + .0); toe = -.118 + 0
    def wt(P): return P
    ang = m * -.10  # slight toe-out
    ca, sa = np.cos(ang), np.sin(ang)
    def ring(y, grow, frontcut=None, x0=0, lift=0., shrinkx=1., zc=None):
        q = o.copy(); nx = nrm(np.stack([np.gradient(q[:, 1]), -np.gradient(q[:, 0])], 1)); 
        if (nx * (q - A(0, -.05))).sum() < 0: nx = -nx
        q = q + nx * grow; q[:, 0] *= shrinkx
        if frontcut is not None: q[:, 1] = np.where(q[:, 1] < 0, q[:, 1] * frontcut, q[:, 1])
        yy = np.full(len(q), y); yy = yy + np.clip((-q[:, 1] - .12) / .09, 0, 1) ** 2 * .012 * 1 + np.clip((q[:, 1] - .07) / .03, 0, 1) ** 2 * .004  # toe spring
        X = m * q[:, 0]; Z = q[:, 1]
        return np.stack([org[0] + X * ca - Z * sa, yy, org[2] + X * sa + Z * ca], 1)
    def build(rows, part, paint, up=False, **k):
        G = np.array(rows); cen = G.mean(1, keepdims=True); 
        fl = (m < 0) != up
        return Patch(G, part, paint, flip=not fl, weights='boot_' + s, **k)
    # lugged sole: side wall and tread bottom (tread relief is in the normal map, outer lugs are geometry)
    side = [ring(.036, .001), ring(.034, .0045), ring(.021, .0055), ring(.0185, .003), ring(.016, .0052), ring(.004, .0045), ring(.0, .0005)]
    M.add(build(side, 'sole', 'sole', dens=1.0, lod=(2, 2)))
    base = side[-1]; cen = base.mean(0); bot = [base * (1 - t) + (base * A(.12, 1, .55) + cen * A(.88, 0, .45)) * t for t in (0, .5, 1)]
    M.add(build(bot, 'tread', 'tread', dens=.8))
    # upper
    up = [ring(.0355, .0015), ring(.052, .0035), ring(.070, .0005, .985), ring(.084, -.005, .93), ring(.096, -.011, .82), ring(.107, -.013, .66), ring(.121, -.010, .52, shrinkx=1.05), ring(.140, -.004, .43, shrinkx=1.12), ring(.162, .000, .40, shrinkx=1.18), ring(.185, .001, .40, shrinkx=1.16), ring(.21, -.006, .38, shrinkx=1.10)]
    M.add(build(up, 'boot', 'boot', group='soft', dens=1.05, lod=(2, 2), up=True))
    # straps
    def strap(y0, y1, cut, g, rows=((0, .000), (.1, .0045), (.9, .0045), (1, .0))):
        a, b = ring(y0, g, cut), ring(y1, g - .004, cut * .86); return [a * (1 - t) + b * t + nrm((a - a.mean(0)) * A(1, 0, 1) + A(0, .03, 0)) * h for t, h in rows]
    M.add(build(strap(.079, .101, .915, -.0025), 'bootstrap', 'fabric_g', dens=.9, up=True))

FPO = A(0, 5, 0)      # first person rim is modelled in camera space, parked far away for the bakes
def fp_rim(M):
    """what the wearer sees of the helmet opening; camera at origin looking down -Z"""
    n = 72; th = np.linspace(0, 2 * np.pi, n + 1); c, s = np.cos(th), np.sin(th); e = 2 / 3.0; sx, sy = np.sign(s) * np.abs(s) ** e, np.sign(c) * np.abs(c) ** e; rows = []
    for w, hu, hd, z in ((.205, .135, .150, -.030), (.170, .108, .118, -.055), (.1455, .0885, .0960, -.082), (.1415, .0855, .0925, -.088), (.1405, .0846, .0915, -.0935), (.1425, .0862, .0933, -.0985), (.150, .0925, .100, -.104)):
        rows.append(FPO + np.stack([sx * w, np.where(sy > 0, sy * hu, sy * hd), z - .020 * np.abs(s) ** 2 * -1 + 0 * th], 1))
    M.add(Patch(np.array(rows), 'fp_rim', 'fp_rim', bone='head', dens=1.3, flip=True, fp=True))
def all_hard():
    M = Model(); helmet(M); dcu(M); pack(M); limbs(M); fp_rim(M); return M
if __name__ == '__main__':
    M = all_hard(); print(len(M.p), sum((p.P.shape[0] - 1) * (p.P.shape[1] - 1) * 2 for p in M.p))
    from collections import Counter; c = Counter()
    for p in M.p: c[p.part] += (p.P.shape[0] - 1) * (p.P.shape[1] - 1) * 2
    print(c.most_common(30))
