"""Assemble astronaut.glb / astronaut_lod1.glb / astronaut_fp.glb"""
import sys, pickle, json, subprocess
from common import *
from geo import *
from gltfw import Glb
import hard, soft_parts as S, build, decals
from rig import bones
from hard import polar, HC, HR, FWD, PHI
from PIL import Image
QUAL = int(os.environ.get('Q', '88')); J = bones(); BN = list(J)
def webp(name, q=None, size=None, lossless=False):
    im = Image.open(f'{WORK}/{name}.png').convert('RGB')
    if size and im.size[0] != size: im = im.resize((size, size), Image.LANCZOS)
    o = f'{WORK}/{name}.webp'; im.save(o, quality=q or QUAL, method=5, lossless=lossless); return o
def split(m, N, W, size):
    """corners -> unique vertices, triangulate"""
    F = m['F']; c = F.ravel(); uv = m['UV'].reshape(-1, 2) / size; n = N.reshape(-1, 3); key = np.c_[np.round(m['V'][c] * 1e5), np.round(uv * 16384), np.round(n * 200)].astype(np.int64); _, fi, inv = np.unique(key, axis=0, return_index=True, return_inverse=True); q = inv.reshape(-1, 4)
    T = np.concatenate([q[:, [0, 1, 2]], q[:, [0, 2, 3]]]); T = T[(T[:, 0] != T[:, 1]) & (T[:, 1] != T[:, 2]) & (T[:, 0] != T[:, 2])]; P = m['V'][c][fi]; pt = P[T]; ar = np.linalg.norm(np.cross(pt[:, 1] - pt[:, 0], pt[:, 2] - pt[:, 0]), axis=1); T = T[ar > 1e-10]
    w = W[c][fi]; o = np.argsort(-w, axis=1)[:, :4]; ww = np.take_along_axis(w, o, 1); ww[ww < .01] = 0; ww /= ww.sum(1, keepdims=True); o[ww == 0] = 0
    return P, n[fi], uv[fi], T, o, ww
def quat(R):
    from scipy.spatial.transform import Rotation; return Rotation.from_matrix(R).as_quat().tolist()
def look(d, up=(0, 1, 0)): z = -nrm(np.array(d, float)); x = nrm(np.cross(up, z)); return np.stack([x, np.cross(z, x), z], 1)
def grid_mesh(P, flip=False, uv=None):
    nv, nu = P.shape[:2]; a = np.arange(nv * nu).reshape(nv, nu); q = np.stack([a[:-1, :-1], a[:-1, 1:], a[1:, 1:], a[1:, :-1]], -1).reshape(-1, 4); q = q[:, ::-1] if flip else q; T = np.concatenate([q[:, [0, 1, 2]], q[:, [0, 2, 3]]]); return P.reshape(-1, 3), T
def make(path, lod=0, fp=False, anims=None, texs=2048, morph=True):
    G = Glb(); nid = {}
    if True:
        rt = None
        for b, (p, pos) in J.items(): nid[b] = G.node(b, None if p is None else nid[p], translation=(pos - (J[p][1] if p else 0)).round(6).tolist())
    ibm = np.tile(np.eye(4), (len(J), 1, 1)); ibm[:, :3, 3] = -np.array([v for _, v in J.values()]); G.j['skins'].append(dict(name='mika', joints=[nid[b] for b in BN], skeleton=nid['root'], inverseBindMatrices=G.acc(ibm.transpose(0, 2, 1).reshape(-1, 16).astype('f4'), 'MAT4')))
    def T(n, **k): return G.image(webp(n, size=texs if not n.startswith('eye') else None, **k), n)
    D = pickle.load(open(WORK + '/build.pkl', 'rb')); tris = {}
    fphide = ('hood', 'bezel', 'pivot', 'pivot_tab', 'lamp', 'lamp_lens', 'lamp_bracket', 'cam', 'cam_ring', 'cam_lens', 'liner', 'pack', 'pack_base', 'pack_hatch', 'pack_vent', 'antenna', 'antenna_base', 'poslight', 'commcap', 'mic', 'fp_rim', 'rail', 'railfoot', 'tank', 'backplate', 'cap', 'patch_mission', 'patch_lab', 'strap', 'buckle')
    for g in ('soft', 'hard'):
        parts = D[g]['parts']; m, N = D[g]['mesh'][lod]; W = build.weights_of(parts, m, BN)
        if True: sel = np.array([(p.part not in fphide) if fp else p.part != 'fp_rim' for p in parts])[m['PID']]; m = {**m, 'F': m['F'][sel], 'UV': m['UV'][sel], 'PID': m['PID'][sel]}; N = N[sel]
        P, n, uv, I, jo, w = split(m, N, W, build.SIZE); c = T(f'suit_{g}_color', q=92); o = T(f'suit_{g}_orm', q=84); nn = T(f'suit_{g}_normal', q=95)
        k = dict(pbrMetallicRoughness=dict(baseColorTexture=dict(index=c), metallicRoughnessTexture=dict(index=o), metallicFactor=1. if g == 'hard' else 0., roughnessFactor=1.), normalTexture=dict(index=nn), occlusionTexture=dict(index=o))
        if g == 'hard' and fp:
            m2, N2 = D[g]['mesh'][0]; sl = np.array([p.part == 'fp_rim' for p in parts])[m2['PID']]; m2 = {**m2, 'V': (m2['V'] - hard.FPO) * [.85, .85, 1.], 'F': m2['F'][sl], 'UV': m2['UV'][sl]}; rP, rn, ruv, rI, _, _ = split(m2, N2[sl], np.eye(1)[np.zeros(len(m2['V']), int)].repeat(4, 1), build.SIZE)
        if g == 'hard' and not fp: k.update(emissiveTexture=dict(index=G.image(webp('suit_hard_emissive', size=512), 'suit_hard_emissive')), emissiveFactor=[0., 0., 0.])
        if fp and g == 'soft': k['doubleSided'] = True
        mt = G.mat('suit_' + g, **k); G.node('suit_' + g, None, mesh=G.mesh('suit_' + g, P, n, uv, I, mt, jo, w), skin=0); tris['suit_' + g] = len(I)
        if g == 'hard' and fp: G.node('fp_helmet_rim_mesh', G.node('fp_helmet_rim', None), mesh=G.mesh('fp_helmet_rim', rP, rn, ruv, rI, mt)); tris['fp_rim'] = len(rI)
    if not fp:
        f = np.load(WORK + '/face.npz'); V = f['V']; F = f['F']; FU = f['FU']
        if lod == 0: Fx, Ux = F, FU
        else: Fx, Ux = F, FU
        head_w = np.zeros((len(V), len(BN))); a = S.sst(1.565, 1.60, V[:, 1]); head_w[:, BN.index('head')] = a; head_w[:, BN.index('neck')] = 1 - a
        c = Fx.ravel(); key = np.c_[c, np.round(Ux.reshape(-1, 2) * 32768)].astype(np.int64); _, fi, inv = np.unique(key, axis=0, return_index=True, return_inverse=True); q = inv.reshape(-1, 4); I = np.concatenate([q[:, [0, 1, 2]], q[:, [0, 2, 3]]]); vi = c[fi]
        w = head_w[vi]; o = np.argsort(-w, axis=1)[:, :4]; ww = np.take_along_axis(w, o, 1); o[ww == 0] = 0; morphs = {k: f[k][vi] for k in ('blink', 'brow', 'mouth_open')} if morph else None
        t = T('face_orm', q=84); mt = G.mat('skin', pbrMetallicRoughness=dict(baseColorTexture=dict(index=T('face_color', q=94)), metallicRoughnessTexture=dict(index=t), metallicFactor=0., roughnessFactor=1.), normalTexture=dict(index=T('face_normal', q=94)), occlusionTexture=dict(index=t))
        G.node('face', None, mesh=G.mesh('face', V[vi], f['N'][vi], Ux.reshape(-1, 2)[fi], I, mt, o, ww, morphs), skin=0); tris['face'] = len(I)
        EV, EF, EU, EB, ED = f['EV'], f['EF'], f['EU'], [str(b) for b in f['EB']], f['ED']; I = np.concatenate([EF[:, [0, 1, 2]], EF[:, [0, 2, 3]]]); I = I[(I[:, 0] != I[:, 1]) & (I[:, 1] != I[:, 2]) & (I[:, 0] != I[:, 2])]
        nn = np.zeros_like(EV); cen = {'eye_L': f['eyeL'], 'eye_R': f['eyeR']}; jo = np.zeros((len(EV), 4), int); ww = np.zeros((len(EV), 4)); ww[:, 0] = 1
        for i, b in enumerate(EB): jo[i, 0] = BN.index(b); nn[i] = nrm(EV[i] - cen[b]) if b in cen else nrm(np.array([0, .5, -1.]))
        to = T('eye_orm', q=90); mt = G.mat('eyes', pbrMetallicRoughness=dict(baseColorTexture=dict(index=T('eye_color', q=92)), metallicRoughnessTexture=dict(index=to), metallicFactor=0., roughnessFactor=1.), doubleSided=True)
        G.node('eyes', None, mesh=G.mesh('eyes', EV, nn, EU, I, mt, jo, ww, {k: ED[:, i] for i, k in enumerate(('blink', 'brow', 'mouth_open'))} if morph else None), skin=0); tris['eyes'] = len(I)
    ch = J['chest'][1]; res = ((14, 40) if lod == 0 else (5, 14))
    P = polar(np.zeros(3), HR, FWD, .01, PHI + 2.2, *res); V, I = grid_mesh(P, True); mt = G.mat('visor_clear', pbrMetallicRoughness=dict(baseColorFactor=[.92, .96, 1., .10], metallicFactor=0., roughnessFactor=.03), alphaMode='BLEND', doubleSided=False)
    if fp: V, I = V, I[:, ::-1]
    G.node('visor_clear', nid['chest'], translation=(HC - ch).tolist(), mesh=G.mesh('visor_clear', V, nrm(V) * (-1 if fp else 1), None, I, mt)); tris['visor_clear'] = len(I)
    if not fp:
        ph = [.01, 64.2, 65.0, 65.0]; P = polar(np.zeros(3), HR + .0078, FWD, .01, 64.0, *res); rim = [polar(np.zeros(3), HR + r, FWD, a, a, 1, res[1]) for r, a in ((.0088, 64.0), (.0088, 65.4), (.0060, 65.4), (.0050, 64.0))]; P = np.concatenate([P] + rim); V, I = grid_mesh(P, True); N = corner_normals(V, np.array([[a, b, c, c] for a, b, c in I]), 50)[:, :3].reshape(-1, 3); V2 = V[I.ravel()]; I2 = np.arange(len(V2)).reshape(-1, 3)
        k = np.round(np.c_[V2 * 1e5, N * 100]).astype(np.int64); _, fi, inv = np.unique(k, axis=0, return_index=True, return_inverse=True); mt = G.mat('visor_gold', pbrMetallicRoughness=dict(baseColorFactor=[1., .60, .20, 1.], metallicFactor=1., roughnessFactor=.07))
        G.node('visor_gold_mesh', G.node('visor_gold', nid['chest'], translation=(HC - ch).tolist()), mesh=G.mesh('visor_gold', V2[fi], N[fi], None, inv.reshape(-1, 3), mt)); tris['visor_gold'] = len(I)
    if not fp:
        g = hard.display(None); V = g.reshape(-1, 3) - ch; uv = np.array([[0, 1], [1, 1], [0, 0], [1, 0]], float); n = np.cross(V[1] - V[0], V[2] - V[0]); I = np.array([[0, 1, 3], [0, 3, 2]]); 
        if n[2] > 0: I = I[:, ::-1]; n = -n
        decals.display().save(WORK + '/suit_display.png'); im = Image.open(WORK + '/suit_display.png'); im.save(WORK + '/suit_display.webp', quality=92); t = G.image(WORK + '/suit_display.webp', 'suit_display'); mt = G.mat('suit_display', pbrMetallicRoughness=dict(baseColorFactor=[.01, .012, .014, 1.], metallicFactor=0., roughnessFactor=.18), emissiveTexture=dict(index=t), emissiveFactor=[1., 1., 1.])
        G.node('suit_display', nid['chest'], mesh=G.mesh('suit_display', V, np.tile(nrm(n), (4, 1)), uv, I, mt)); tris['suit_display'] = 2
        for s, m in (('L', -1), ('R', 1)): G.node('lamp_' + s, nid['chest'], translation=(A(m * .134, 1.800, -.150) - ch).tolist(), rotation=quat(look((m * .05, -.20, -1))))
        G.node('helmet_cam', nid['chest'], translation=(A(.062, 1.886, -.165) - ch).tolist())
    hd = J['head'][1]; G.node('view_eyes', nid['head'], translation=(A(0, 1.690, -.085) - hd).tolist()); G.node('helmet_center', nid['chest'], translation=(HC - ch).tolist())
    # tool sockets (pistol grip): origin inside the fist, -Z = pointing direction (forearm), +Y = up along the handle (thumb side)
    for s, m in (('L', -1), ('R', 1)):
        hp = J['hand_' + s][1]; idx = J['index1_' + s][1]; pk = J['pinky1_' + s][1]; mid = J['middle1_' + s][1]; fw = nrm(idx - pk); fing = nrm(mid - hp); pal = nrm(np.cross(fw, fing)) * m; pal = pal if pal @ A(-m, 0, 0) > 0 else -pal
        c = (idx + pk) / 2 + fing * .022 + pal * .034; R = look(fing, up=fw); G.node('tool_' + s, nid['hand_' + s], translation=(c - hp).tolist(), rotation=quat(R))
    if anims:
        for name, (t, ch_) in anims.items(): G.anim(name, t, [(nid[b], p_, v) for b, p_, v in ch_])
    raw = f'{WORK}/{os.path.basename(path)}'; G.save(raw); print(os.path.basename(path), tris, 'total', sum(tris.values()), 'bones', len(BN), 'raw MB', round(os.path.getsize(raw) / 1e6, 2)); return raw
if __name__ == '__main__':
    an = pickle.load(open(WORK + '/clips.pkl', 'rb'))[0]; which = sys.argv[1] if len(sys.argv) > 1 else 'main'
    if 'main' in which: make('astronaut.glb', anims=an)
    if 'lod' in which: make('astronaut_lod1.glb', lod=1, anims=an, texs=1024)
    if 'fp' in which: make('astronaut_fp.glb', fp=True, anims={k: an[k] for k in an})
