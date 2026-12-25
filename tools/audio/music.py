"""ECHOLOT score. 75 BPM, 3/4 -> one bar = 2.4 s = one heartbeat period (lub @0.0, dub @0.4, third @1.6, deep @2.0).
Leitmotif 'plumb line': A4 G4 | E4 A3 | X  (intervals -2 -3 -7: the line pays out faster and faster), X = answer of each world,
only the finale / homecoming let it land on D4."""
import sys, json, numpy as np
from engine import *
from synth import *
OUT = BASE + '/music'; _I = {}
def I(n):
    if n not in _I: _I[n] = Inst(n)
    return _I[n]
STR = ['cb', 'vc_sec', 'vla_sec', 'vln_sec', 'vln_sec']
R5 = [('D2', 'D3'), ('A2', 'A3'), ('D3', 'E4'), ('A3', 'A4'), ('D4', 'E5')]
R4 = [('D2', 'D3'), ('A2', 'B3'), ('E3', 'F4'), ('A3', 'C5')]
RP = [('D2', 'D3'), ('A2', 'A3'), ('D3', 'D4'), ('G3', 'G4'), ('C4', 'D5')]
LULL = "A4/2 G4/1 | F4/2 D4/1 | C4/1 F4/1 A4/1 | G4/3 | Bb4/2 A4/1 | F4/2 D4/1 | C4/1 D4/1 F4/1 | E4/3 | A4/2 G4/1 | C5/2 A4/1 | D5/2 C5/1 | A4/3 | Bb4/1 A4/1 G4/1 | G4/1 E4/1 D4/1 | F4/2 E4/1 | D4/3"
LULL_H = "Dm9 Bbmaj7 F C Gm7 Dm/F Bbadd9 C Dm9 Fmaj7/A Bbmaj7 F/A Gm9 A7sus4 Dm Dm"
HOME = "A4/2 G4/1 | F#4/2 D4/1 | B3/1 D4/1 G4/1 | B4/3 | A4/2 F#4/1 | D4/3 | F#4/2 G4/1 | B4/3 | A4/2 F#4/1 | A4/1 D5/2 | B4/2 G4/1 | F#4/1 E4/2 | D4/2 E4/1 | C#4/2 E4/1 | D4/3 | -/3"
HOME_H = "Dadd9*2 G/B*2 Bm7*2 Gmaj7*2 D/F#*2 Em9*2 A7sus4 A Dadd9*2"
def oct_(txt, o):
    import re
    return re.sub(r'([A-G][#b]?)(\d)', lambda g: g[1] + str(int(g[2]) + o), txt)
def motif(x=None, o=0, tail=True): return oct_("A4/1 G4/2 | E4/1 A3/2 | " + (f"{x}/3" if x else "-/3") + (" | -/3" if tail else ""), o)
def pno(T, txt, bar=0, v=.45, bus='pno', hold=None, **k):
    kw = dict(lp=2300, rel=.6, pan=-.06, human=.012); kw.update(k); T.seq(I('piano'), txt, bar, v, bus=bus, hold=hold or 4.5, **kw)
def vc(T, txt, bar=0, v=.55, bus='vc', vcurve=None, **k):
    kw = dict(legato=True, vib=(5.4, 15, .38), lp=6500, att=.14, rel=.5, pan=.08, swell=[(0, .82), (.45, 1), (1, .8)], human=.018); kw.update(k); T.seq(I('cello'), txt, bar, v, bus=bus, vcurve=vcurve, **kw)
def line(T, inst, txt, bar=0, v=.5, bus=None, **k):
    kw = dict(legato=True, att=.12, rel=.5, swell=[(0, .85), (.4, 1), (1, .8)], human=.02); kw.update(k); T.seq(I(inst), txt, bar, v, bus=bus or inst, **kw)
def strings(T, harm, bar=0, v=.45, bus='str', dyn=None, R=R5, parts=STR, loop=True, voic=None, **k):
    V = voic or dodge(T, voicelead(harm, R, loop=loop)); T.pad([I(p) for p in parts], V, bar, v, bus=bus, dyn=dyn, **k); return V
def arp(T, V, pat, bar=0, v=.32, inst='piano', bus='pno', hold=3.2, dyn=None, acc=(1, .82, .9, .85, .92, .8), skip=0., **k):
    """pattern of voice indices in eighths (6 per bar); '.' rests"""
    kw = dict(lp=1900, rel=.6, human=.011) if inst == 'piano' else dict(human=.012, rel=.8); kw.update(k)
    g0, T.guide = T.guide, False
    for sb, n, ms in V:
        for b in range(n):
            P = pat[(sb + b) % len(pat)] if isinstance(pat, (list, tuple)) else pat
            for i, c in enumerate(P.split()):
                if c == '.' or T.r.random() < skip: continue
                o = c.count('+') * 12 - c.count('-') * 12; q = int(c.strip('+-')); g = np.interp(sb + b, *zip(*dyn)) if dyn else 1
                T.note(I(inst), ms[q] + o, (bar + sb + b) * BAR + i * .4, hold * BEAT, v * g * acc[i % len(acc)], bus=bus, pan=(q - 2) * .09, **kw)
    T.guide = g0
def heart(T, bars, kinds=('lub', 'dub'), bus='sub', g=1., dyn=None):
    if T.dry: return
    off = dict(lub=0, dub=.4, third=1.6, deep=2.0)
    for b in bars:
        for k in kinds: T.add(bus, beat(k, T.r.integers(4)), b * BAR + off[k] + T.r.normal(0, .004), g * (np.interp(b, *zip(*dyn)) if dyn else 1) * T.r.uniform(.93, 1.05))
def hit(T, name, t, g=1., bus='perc', lp=None, dur=None, fade=.5, rate=0):
    if T.dry: return
    x = perc(name)
    if rate: p = np.arange(1, (len(x) - 4) / 2 ** (rate / 12)) * 2 ** (rate / 12); x = cubic(x, p, np.zeros((len(p), 2), 'f4'))
    if dur: n = min(len(x), int(dur * SR)); x = x[:n].copy(); k = min(n, int(fade * SR)); x[-k:] *= np.cos(np.linspace(0, np.pi / 2, k))[:, None].astype('f4')
    if lp: x = sos(x, 'low', lp)
    T.add(bus, (x / (np.abs(x).max() + 1e-9)).astype('f4'), t, g)
def cresc_into(T, name, bar, g, bus='perc', **k):
    if T.dry: return
    x = perc(name); pk = np.argmax(np.convolve(np.abs(x).mean(1), np.ones(2400) / 2400, 'same')); hit(T, name, bar * BAR - pk / SR, g, bus, **k)
def metal(T, notes, bus='metal', src='40tamtam.bow.aif', win=.35, seed=1, mix=.86, dyn=None, shift=0, bars=None):
    if T.dry: return
    a, b = bars or (0, T.bars); n = int((b - a) * BAR * SR); x = tuned(stretch(perc(src), n, win, seed, shift), [midi(q) for q in notes.split()], mix=mix)
    if dyn: x = x * np.interp(np.arange(n) / SR / BAR + a, *zip(*dyn))[:, None].astype('f4')
    T.add(bus, x / np.sqrt((x ** 2).mean()) * .05, a * BAR)
def air(T, g=1., period=4.8, seed=2, dyn=None, lo=250, hi=1600, bus='air'):
    if T.dry: return
    x = breath(T.L, period, seed, lo, hi)
    if dyn: x = x * np.interp(np.arange(T.L) / SR / BAR, *zip(*dyn))[:, None].astype('f4')
    T.add(bus, x, 0, g * .05)
def field(T, evs, bus='field', v=.4, **k):
    """evs: list of (bar, beat, note, beats, vel[, glideFrom])"""
    for e in evs:
        b, bt, n, d = e[:4]; g = e[4] if len(e) > 4 else 1; gl = midi(e[5]) if len(e) > 5 and e[5] else None; m = midi(n); t = b * BAR + bt * BEAT
        if not T.dry: T.add(bus, field_note(m, d * BEAT, int(T.r.integers(1 << 30)), glide=gl, **k), t, v * g)
        T.notes.append((bus, m, t, d * BEAT, g))
def fieldpad(T, V, bar=0, bus='choir', v=.3, dyn=None, idx=None, **k):
    for sb, n, ms in V:
        g = np.interp(bar + sb, *zip(*dyn)) if dyn else 1
        if g < .02: continue
        for j, m in enumerate(ms):
            if idx is None or j in idx:
                if not T.dry: T.add(bus, field_note(m, n * BAR, int(T.r.integers(1 << 30)), att=1.3, rel=2.2, **k), (bar + sb) * BAR + T.r.uniform(-.1, .12), v * g)
                T.notes.append((bus, m, (bar + sb) * BAR, n * BAR, g))

def dodge(T, V, extra=()):
    """no minor seconds / ninths between held chord tones and the melodies: move the tone to the nearest free chord tone"""
    mel = {b: [p for p, _ in v] for b, v in AVOID.items()}
    for b, m in extra: mel.setdefault(b, []).append(m)
    def clear(m, a, n):
        bad = {(p + d) % 12 for b in range(a - 1, a + n) for p in mel.get(b, []) for d in (-1, 1)}; pcs = T.harm[a % len(T.harm)][1]; c = [x for x in range(m - 7, m + 8) if x % 12 in pcs and x % 12 not in bad]; return min(c, key=lambda x: abs(x - m)) if c else m
    return [(a, n, [ms[0]] + sorted(clear(m, a, n) for m in ms[1:])) for a, n, ms in V]
TR = {}
def track(bars, harm, loop=True, lu=-20., br=96, stems=('base',)):
    def d(f): TR[f.__name__] = dict(f=f, bars=bars, harm=harm, loop=loop, lu=lu, br=br, stems=stems); return f
    return d

@track(48, "[aeo] Dm9*4 Bbmaj7*4 Fadd9/A*4 Csus2*2 C*2 Dm9*2 C/E*2 Fmaj7*2 Gm7*2 Bbmaj7*2 F/C*2 A7sus4*2 Am7*2 Bbmaj7*4 Fadd9/A*2 C*2 Dm9*4 Dsus2*4", lu=-21)
def menu(T, H):
    V = strings(T, H, v=.36, dyn=[(0, .35), (10, .55), (16, .9), (26, 1.15), (31, 1), (36, .8), (42, .45), (47, .35)], att=1.0, rel=1.4, lp=3200)
    pno(T, "D2+A2/3:.8 | -/3 | -/3 | A2/3:.5 | Bb1+F2/3:.8 | -/9 | A1+F2/3:.75 | -/9 | C2+G2/3:.8 | -/9", 0, .42, hold=11, lp=1500)
    pno(T, motif('E4') + " A4/1 F4/2 | D4/1 A3/2 | C4/3 | -/3 | " + motif('C5') + " G4/1 D4/2 | C4/1 G3/2 | E4/3 | -/3", 0, .5, hold=5)
    arp(T, [v for v in V if 16 <= v[0] < 40], ["0 . 2 . 3 .", ". . 1 . 3 4"], v=.27, dyn=[(16, .7), (26, 1.1), (39, .6)])
    vc(T, "D4/2 E4/1 | F4/3 | G4/2 E4/1 | C4/3 | A4/3 | G4/1 F4/1 E4/1 | F4/2 D4/1 | Bb3/3 | D4/2 F4/1 | A4/3 | G4/1 A4/2 | F4/3 | E4/3 | D4/3 | E4/2 D4/1 | C4/3", 16, .5, vcurve=[(0, .75), (.55, 1.15), (1, .7)])
    pno(T, "A4/1 F4/2 | D4/1 A3/2 | C5/3 | -/3 | A4/1 G4/2 | -/3 | -/3 | -/3", 32, .42, hold=6)
    pno(T, "A4/1 G4/2 | E4/1 A3/2 | -/3 | -/3 | D3+A3/3:.6 | -/9", 40, .4, hold=8)
    heart(T, range(8, 46), dyn=[(8, .2), (16, .8), (30, 1), (45, .3)]); air(T, 1, dyn=[(0, 1), (16, .3), (40, .5), (48, 1)])
    T.fx('str', [('lp', 4200, 1), ('ls', 180, 1.5)], 'hall', -5); T.fx('pno', [('hp', 45, 2), ('pk', 260, 1.5, 1), ('lp', 5200, 1)], 'chamber', -9, rev2='hall', wet2=-13)
    T.fx('vc', [('hp', 60, 2), ('pk', 2600, -1.5, 1), ('hs', 7000, -3)], 'hall', -7); T.fx('sub', [('lp', 420, 2)], 'room', -16); T.fx('air', None, 'hall', -6)
    return dict(pno=-20, vc=-21, str=-25, sub=-31, air=-39)

@track(60, "[aeo] Fmaj7*2 C/E*2 Dm7*2 Bbmaj7*2 Fmaj7/A*2 Gm9*2 Csus4 C Fadd9*2 Dm9*2 Am7*2 Bbmaj9*2 F/A*2 Gm7*2 Dm7/F*2 Bbadd9*2 Csus2 C Fmaj7*2 C/E*2 Dm7*2 Bbmaj7*2 Fmaj7/A*2 Gm9*2 Csus4 C Fadd9*2 Dm7*2 C/E*2 Fadd9*2 Bbmaj7*2 Csus4*2 C*2")
def orbit_earth(T, H):
    V = strings(T, H, v=.45, dyn=[(0, .5), (12, .7), (18, 1), (30, .95), (34, .8), (46, 1.1), (54, .8), (59, .5)], att=.7, rel=1.2, lp=4500)
    arp(T, V, ["0 2 3 4 3 2", "0 1 3 4 3 1"], v=.34, dyn=[(0, .85), (16, .95), (32, 1), (50, .9), (59, .6)], skip=.04)
    M = "A4/2 G4/1 | E4/1 F4/1 C4/1 | G4/2 E4/1 | C4/3 | F4/1 A4/2 | C5/2 A4/1 | D5/2 C5/1 | A4/3 | C5/2 A4/1 | G4/1 A4/2 | Bb4/2 A4/1 | G4/1 F4/1 D4/1 | F4/3 | E4/3 | F4/3 | -/3"
    line(T, 'clar', M, 0, .42, lp=4200, pan=-.2, vib=(4.6, 5, .5))
    line(T, 'horn', "D4/3 | F4/2 E4/1 | C4/3 | E4/3 | F4/2 A4/1 | D4/3 | C4/3 | F4/3 | D4/2 F4/1 | G4/3 | A4/3 | F4/3 | D4/2 C4/1 | Bb3/2 D4/1 | G4/3 | E4/3", 16, .42, lp=3200, pan=.25, bus='horn')
    vc(T, oct_(M, -1), 32, .5, vcurve=[(0, .8), (.5, 1.1), (1, .8)]); line(T, 'flute', oct_(M, 0), 32, .3, bus='flute', pan=-.25, lp=5200)
    line(T, 'clar', "A4/1 G4/2 | F4/1 A3/2 | G4/3 | E4/3 | A4/1 G4/2 | F4/1 C4/2 | A4/3 | D4/3 | G4/3 | F4/3 | E4/3 | G4/3", 48, .36, lp=3600, pan=-.2)
    heart(T, range(16, 52), g=.8); air(T, .5)
    T.fx('str', [('lp', 6500, 1), ('ls', 160, 1.5), ('pk', 380, -1.5, 1)], 'hall', -5); T.fx('pno', [('hp', 60, 2), ('lp', 5200, 1), ('pk', 320, -1.5, 1)], 'chamber', -9, rev2='hall', wet2=-12)
    for b in ('clar', 'horn', 'flute', 'vc'): T.fx(b, [('hp', 90, 2), ('hs', 6500, -3)], 'hall', -5)
    T.fx('sub', [('lp', 420, 2)]); T.fx('air', None, 'hall', -6)
    return dict(str=-22, pno=-23, clar=-23.5, horn=-24, flute=-30, vc=-22.5, sub=-32, air=-42)

CR = "[both] Dm9*4 Fadd9/C*4 G/B*4 Dm/A*2 Am7*2 Bbmaj7*4 F/A*4 Gm7*2 Am7*2 Dm9*4 Dm9*4 Fadd9/C*4 G/B*4 Dm/A*2 Am7*2 Bbmaj9*4 Csus2*4 C*2 Am7*2"
def cruise_core(T, H, bar=0, n=60, mel=True):
    V = voicelead(H, RP); VS = voicelead(H, R5); cut = lambda W: [w for w in W if w[0] < n]
    V, VS = cut(V), cut(VS); dy = [(0, .7), (16, .9), (31, 1), (32, .8), (47, 1.05), (56, 1.05), (59, .75)]
    arp(T, V, ["0 2 3 2 4 2", "0 2 3 2 4 3", "0 2 3 2 4 2", "1 2 3 2 4 3"], bar, .36, dyn=dy, lp=2100, hold=1.6)
    for sb, k, ms in VS:   # pizz motor = lub-dub
        for b in range(k):
            g = np.interp(sb + b, *zip(*dy)); t = (bar + sb + b) * BAR; T.note(I('cb_pizz'), ms[0], t, 1.6, .5 * g, bus='pizz'); T.note(I('vc_pizz'), ms[1], t + .4, 1.2, .34 * g, bus='pizz', pan=.2)
            if b % 2: T.note(I('vc_pizz'), ms[1], t + 1.6, 1.0, .25 * g, bus='pizz', pan=-.15)
    T.pad([I(p) for p in STR], VS, bar, .42, bus='str', dyn=dy, att=.6, rel=1.1, lp=4200)
    heart(T, range(bar, bar + n), dyn=[(bar, .8), (bar + n, 1)])
@track(60, CR, stems=('base', 'tension'), br=96)
def cruise(T, H):
    cruise_core(T, H)
    vc(T, "D4/2 F4/1 | A4/3 | G4/2 F4/1 | D4/3 | C4/2 F4/1 | A4/2 G4/1 | F4/3 | C4/3 | D4/2 F4/1 | Bb4/2 G4/1 | E4/2 G4/1 | A4/3 | F4/2 E4/1 | D4/3 | A3/3 | -/3", 16, .5, vcurve=[(0, .8), (.6, 1.15), (1, .75)])
    line(T, 'horn', "A3/3 | D4/3 | E4/3 | D4/3 | C4/3 | F4/3 | G4/3 | F4/3 | D4/3 | G4/3 | B3/3 | D4/3 | F4/3 | D4/3 | E4/3 | C4/3", 32, .42, lp=2800, pan=.25)
    line(T, 'vln_sec', "A4/1 F4/2 | D4/1 A3/2 | C5/3 | A4/3 | G4/1 E4/2 | D4/1 G3/2 | C5/3 | G4/3 | E5/3 | C5/3 | G4/3 | E4/3", 48, .5, bus='vl', lp=5200, att=.2)
    # ---- tension stem
    VT = voicelead(H, [('D2', 'D3'), ('A2', 'A3'), ('D3', 'E4'), ('A3', 'A4')])
    T.pad([I(p) for p in ('cb', 'vc_trem', 'vla_trem', 'vln_trem')], VT, 0, .42, bus='x_trem', dyn=[(0, .7), (30, 1), (32, .75), (59, 1.05)], att=.35, rel=.7)
    for sb, k, ms in VT:
        for j in range(0, k, 2):
            sw = [(0, .15), (.75, 1), (1, .3)]; T.note(I('tbn'), max(34, ms[0]), (sb + j) * BAR, 2 * BAR - .2, .5, bus='x_brass', att=.4, rel=.5, swell=sw, lp=1500, pan=-.2)
            T.note(I('tuba'), max(29, ms[0] - 12) if ms[0] - 12 >= 29 else ms[0], (sb + j) * BAR, 2 * BAR - .2, .45, bus='x_brass', att=.4, rel=.5, swell=sw, lp=900, pan=.2)
    metal(T, "D3 A3 D4 E4 A4", 'x_metal', '28tamtam.bow.aif', mix=.8, seed=4); 
    for b in range(0, 60): 
        if b % 4 == 3: hit(T, 'bassdrum_hit_mp2.wav', b * BAR + 1.6, .5, 'x_drum'); 
        hit(T, 'bassdrum_hit_pp1.wav', b * BAR, .5, 'x_drum'); hit(T, 'bassdrum_hit_pp2.wav', b * BAR + .4, .35, 'x_drum')
    for b in (16, 32, 48, 0): cresc_into(T, 'susCymb1_cresc_4s.wav', b or 60, .35, 'x_cym')
    T.fx('pno', [('hp', 60, 2), ('lp', 4600, 1), ('pk', 300, -1, 1)], 'chamber', -10, rev2='hall', wet2=-14); T.fx('pizz', [('hp', 40, 2), ('lp', 3500, 1)], 'chamber', -8)
    T.fx('str', [('lp', 5200, 1), ('pk', 350, -1.5, 1)], 'hall', -5); T.fx('vc', [('hp', 70, 2), ('hs', 7000, -3)], 'hall', -6); T.fx('horn', [('hs', 4000, -3)], 'hall', -4); T.fx('vl', [('hs', 7000, -3)], 'hall', -5); T.fx('sub', [('lp', 420, 2)])
    T.fx('x_trem', [('hp', 60, 2), ('hs', 6000, -2)], 'hall', -6); T.fx('x_brass', [('lp', 1800, 1)], 'hall', -5); T.fx('x_metal', [('hp', 120, 2)], 'vast', -6); T.fx('x_drum', [('hp', 42, 2), ('ls', 75, -6), ('pk', 110, 2, 1), ('lp', 900, 1)], 'hall', -8); T.fx('x_cym', [('hp', 300, 2), ('lp', 7000, 1)], 'hall', -6)
    return dict(pno=-23, pizz=-25, str=-23, vc=-22, horn=-24.5, vl=-23.5, sub=-28), dict(x_trem=-23, x_brass=-24.5, x_metal=-30, x_drum=-27, x_cym=-32)

@track(48, "[aeo] Dsus2*8 Bbmaj7*6 Csus2*2 Dm9*8 Gm9*8 Bbmaj7*4 Am7*4 Dsus2*8", lu=-23, br=96)
def moon(T, H):
    V = voicelead(H, [('D2', 'D3'), ('A3', 'A4'), ('D4', 'E5'), ('A4', 'A5')])
    for sb, n, ms in V:     # bowed vibraphone: one long tone at a time, never a chord attack
        for j, m in enumerate(ms[1:]):
            t = sb + j * n / 3.2
            while t < sb + n - 1: T.note(I('vibes_bow'), m if m >= 57 else m + 12, t * BAR + T.r.uniform(-.2, .2), 3.2 * BAR, .42 - .05 * j, bus='vib', att=1.1, rel=2.2, pan=(j - 1) * .45, swell=[(0, .5), (.5, 1), (1, .4)]); t += 4
        T.note(I('cb_nv'), ms[0], sb * BAR, n * BAR + .5, .3, bus='low', att=2.5, rel=2.5, lp=500)
    pno(T, "A4/1 G4/2 | -/3 | E4/1 A3/2 | -/3 | -/3 | E4/3:.8 | -/3 | -/3", 0, .4, hold=8, lp=1900)
    pno(T, "D4/3 | -/2 F4/1:.7 | A4/3 | -/3 | -/3 | D3/3:.7 | G4/3 | D4/3:.7", 8, .36, hold=8, lp=1800)
    pno(T, "A4/1 G4/2 | E4/1 A3/2 | -/3 | -/3 | F4/3:.8 | E4/3 | -/3 | A2/3:.6", 16, .42, hold=8, lp=1900)
    pno(T, "-/3 | D5/1 Bb4/2 | A4/3 | -/3 | G3/3:.7 | -/3 | F4/1 D4/2 | -/3 | D4/3 | -/3 | A4/3:.8 | -/3 | G4/1 E4/2 | -/3 | C4/3:.7 | -/3", 24, .38, hold=8, lp=1800)
    pno(T, "A4/1 G4/2 | E4/1 A3/2 | -/3 | -/3 | -/3 | D2+D3/3:.6 | -/3 | -/3", 40, .36, hold=10, lp=1700)
    metal(T, "D3 A3 D4 E4 A4 D5", 'metal', '20windgong.bow.aif', seed=3, dyn=[(0, .5), (12, 1), (20, .5), (30, 1), (40, .4), (48, .5)])
    T.fx('vib', [('hp', 150, 2), ('hs', 6000, -2)], 'vast', -5); T.fx('pno', [('hp', 50, 2), ('lp', 4000, 1), ('pk', 280, 1.5, 1)], 'room', -12, rev2='vast', wet2=-15); T.fx('low', [('lp', 700, 2)], 'dark', -8); T.fx('metal', [('hp', 140, 2)], 'vast', -6)
    return dict(vib=-23, pno=-21.5, low=-29, metal=-31)

SCALES['phr'] = {2, 3, 5, 7, 9, 10, 0}
@track(48, "[phr] Dm7*8 Ebmaj7/D*6 Dm7*4 Gm9/D*4 Cm9/D*4 Dm7*4 Bbmaj7/D*4 Ebmaj7/D*6 Dm7*8", lu=-21)
def venus(T, H):
    V = voicelead(H, [('D2', 'D3'), ('A2', 'A3'), ('D3', 'E4'), ('G3', 'A4'), ('C4', 'D5')])
    for sb, n, ms in V:     # organ breathes: chord notes enter one after another and leave the same way
        for j in range(0, n, 2):
            for q, m in enumerate(ms[1:]): T.note(I('ren_organ'), m, (sb + j) * BAR + .35 * ((q * 2) % 4), 2 * BAR + .3 - .2 * q, .33, bus='org', att=1.1, rel=1.6, pan=(q - 1.5) * .3, swell=[(0, .4), (.45, 1), (1, .35)], lp=1500, tune=T.r.normal(0, .03))
        T.note(I('organ_ped'), ms[0], sb * BAR, n * BAR + .5, .5, bus='ped', att=1.5, rel=2.0, lp=500)
    T.pad([I('vla_trem'), I('vln_trem')], [(a, n, [m[2], m[4]]) for a, n, m in V], 0, .3, bus='heat', dyn=[(0, .3), (10, 1), (18, .5), (26, 1), (34, .5), (40, 1.1), (47, .3)], att=1.6, rel=1.6, lp=3500)
    line(T, 'clar', "-/3 | -/3 | D3/3 | F3/2 G3/1 | A3/3 | G3/1 E3/2 | D3/3 | -/3".replace('E3', 'F3') + " | Bb3/3 | A3/1 G3/2 | Eb3/3 | -/3 | G3/2 Bb3/1 | D4/3", 0, .42, lp=2200, pan=-.15, vib=(4, 4, .6), bus='clar')
    line(T, 'clar', "A3/1 G3/2 | F3/1 D3/2 | F3/3 | -/3 | Bb3/1 A3/2 | G3/3 | D3/3 | -/3 | Eb4/1 D4/2 | C4/1 G3/2 | Eb3/3 | -/3 | D3/3 | F3/3 | A3/3 | -/3", 14, .45, lp=2200, pan=-.15, vib=(4, 4, .6), bus='clar')
    line(T, 'clar', "D4/2 F4/1 | D4/3 | Bb3/3 | A3/3 | G3/2 Bb3/1 | Eb4/3 | D4/1 Bb3/2 | G3/3 | Eb3/3 | -/3 | D3/3 | -/3 | A3/1 G3/2 | F3/1 D3/2 | D3/3 | -/3", 30, .45, lp=2200, pan=-.15, vib=(4, 4, .6), bus='clar')
    metal(T, "D2 D3 A3 D4 G4", 'gong', '40tamtam.bow.aif', win=.5, seed=6, mix=.7, dyn=[(0, .6), (12, 1.2), (24, .7), (38, 1.2), (48, .6)]); air(T, 1, 7.2, 5, lo=160, hi=900)
    for b in (8, 22, 34, 46): hit(T, '40tamtam.pp.aif', b * BAR, .8, 'tam', lp=1800, dur=14, fade=6)
    T.fx('org', [('hp', 90, 2), ('lp', 2600, 1)], 'dark', -6); T.fx('ped', [('lp', 600, 2)], 'dark', -9); T.fx('heat', [('hp', 200, 2), ('lp', 4000, 1)], 'hall', -4); T.fx('clar', [('hs', 4000, -3)], 'dark', -6); T.fx('gong', [('hp', 45, 2), ('lp', 2500, 1)], 'vast', -6); T.fx('air', None, 'dark', -4); T.fx('tam', [('hp', 40, 2)], 'dark', -8)
    return dict(org=-23, ped=-25, heat=-29, clar=-22.5, gong=-28, air=-36, tam=-31)

@track(60, "[dor] Dm9*4 G/D*4 Dm9*4 Am7*4 Fmaj7*4 Cadd9*4 G/B*4 Dm9*4 Am7*4 Em7*4 Fmaj7*4 G*4 Dm9*4 G/D*4 Dm9*4", lu=-21)
def mars(T, H):
    V = voicelead(H, R4); dy = [(0, .5), (14, .7), (20, 1), (31, .7), (36, 1), (44, 1.1), (50, .7), (59, .45)]
    T.pad([I(p) for p in ('cb', 'vc_sec', 'vla_sec', 'vla_sec')], V, 0, .4, bus='str', dyn=dy, att=.9, rel=1.4, lp=2600)
    for sb, n, ms in V:
        for b in range(n):
            t = (sb + b) * BAR; g = np.interp(sb + b, *zip(*dy)); T.note(I('cb_pizz'), ms[0], t, 2.2, .5 * g + .12, bus='pizz')
            if b % 2 == 0: T.note(I('cb_pizz'), ms[0] + 7 if (ms[0] + 7) % 12 in H_pcs(T, sb + b) else ms[0], t + 1.6, .8, .33, bus='pizz')
            if b % 4 == 3: T.note(I('vc_pizz'), ms[2], t + .8, 1., .3, bus='pizz', pan=.25); T.note(I('vc_pizz'), ms[3], t + 1.2, 1., .26, bus='pizz', pan=-.25)
    rec = dict(lp=5200, pan=-.1, vib=(4.8, 9, .55), bus='rec', att=.09)
    line(T, 'recorder', "-/2 D4/1 | A4/2 G4/1 | E4/3 | -/3 | -/1 D4/1 G4/1 | B4/2 A4/1 | G4/3 | -/3 | A4/1 F4/2 | E4/1 D4/2 | A3/3 | -/3 | C4/1 E4/2 | G4/1 E4/2 | A4/3 | -/3", 0, .5, **rec)
    line(T, 'recorder', "C5/2 A4/1 | G4/1 A4/2 | E4/3 | F4/3 | G4/2 E4/1 | D4/3 | C4/1 D4/1 E4/1 | G4/3 | B4/2 G4/1 | D4/3 | G4/1 A4/1 B4/1 | D5/3 | A4/2 F4/1 | E4/1 D4/2 | -/3 | -/3", 16, .55, **rec)
    line(T, 'vla_sec', "C4/2 E4/1 | G4/3 | A4/2 G4/1 | E4/3 | B3/2 D4/1 | G4/3 | E4/2 D4/1 | B3/3 | A3/2 C4/1 | F4/3 | A4/2 E4/1 | C4/3 | D4/2 G4/1 | B4/3 | A4/1 G4/2 | D4/3", 32, .55, bus='via', lp=4200, pan=.2)
    line(T, 'recorder', motif('F4') + " D4/1 G4/2 | B4/3 | A4/1 G4/2 | -/3 | " + "A4/1 G4/2 | E4/1 A3/2 | -/3 | -/3", 48, .45, **rec)
    x = perc('OceanDrum_Sus_1_Mid.wav'); y = stretch(x, T.L, .12, 8); T.add('dust', y / np.sqrt((y ** 2).mean()) * .05 * (1 + .6 * lfo(T.L, .06, 3))[:, None].astype('f4'), 0)
    heart(T, range(0, 60, 1), kinds=('lub',), g=.6)
    T.fx('str', [('hp', 45, 2), ('lp', 3000, 1)], 'chamber', -6, rev2='hall', wet2=-12); T.fx('pizz', [('lp', 3000, 1)], 'chamber', -8); T.fx('rec', [('hp', 180, 2), ('hs', 8000, -2)], 'hall', -8); T.fx('via', [('hs', 6000, -3)], 'hall', -6); T.fx('dust', [('hp', 1100, 2), ('lp', 5200, 1)], 'room', -10); T.fx('sub', [('lp', 420, 2)])
    return dict(str=-23.5, pizz=-23, rec=-22, via=-22, dust=-39, sub=-32)
def H_pcs(T, bar): return T.harm[int(bar) % len(T.harm)][1]

@track(60, "[both] Dm Bbmaj7*3 Dm F/C*3 Gm Dm/F*3 Bb C*3 Dm*2 Bb*2 F*2 C*2 Gm*2 Dm/F*2 Am*2 Bb*2 F/A*2 C*2 Dm*2 G/B*2 Bb*2 C*2 Dm Bbmaj7*3 Gm F/A*3 Bb C*3 Dsus2*4", br=112)
def jupiter(T, H):
    RB = [('D2', 'D3'), ('A2', 'A3'), ('D3', 'D4'), ('F3', 'A4')]; VB = voicelead(H, RB, loop=False); VS = voicelead(H, R5, loop=False)
    dy = [(0, .55), (12, .75), (16, .7), (30, 1.0), (38, 1.2), (43, 1.25), (44, .7), (59, .4)]
    for (sb, n, ms) in VB:
        g = float(np.interp(sb, *zip(*dy))); br = sb < 16 or sb >= 44; dur = (1 if n == 1 else (1.15 if br else n)) * BAR
        for q, (inst, m) in enumerate(zip(('tuba', 'tbn', 'tbn', 'horn'), ms)):
            T.note(I(inst), m, sb * BAR, dur - (.45 if br else -.15), .55 * g + .1, bus='brass', att=.5 if br else .3, rel=.8, swell=[(0, .25), (.5, 1), (1, .3)] if br else [(0, .7), (.5, 1), (1, .75)], pan=(q - 1.5) * .28, lp=1500 + 1500 * g)
            if inst == 'horn' : T.note(I('horn'), m, sb * BAR + .03, dur - .4, .5 * g, bus='brass', att=.5, rel=.8, swell=[(0, .25), (.5, 1), (1, .3)], pan=-.35, lp=2200)
    # low heartbeat of the floaters = timpani + bass drum under the two 'breaths'
    for b in list(range(0, 16, 4)) + list(range(44, 56, 4)): hit(T, 'bassdrum_hit_mp1.wav', b * BAR, .7); hit(T, 'bassdrum_hit_pp1.wav', (b + 1) * BAR, .5)
    for b in range(16, 44, 2): hit(T, 'bassdrum_hit_mp2.wav', b * BAR, .5 + (b - 16) * .018)
    cresc_into(T, 'bassdrum_cresc_med.wav', 16, .5); cresc_into(T, 'susCymb1_cresc_7.5s.wav', 32, .4); cresc_into(T, 'bassdrum_cresc_med.wav', 32, .8); cresc_into(T, 'susCymb1_cresc_4s.wav', 40, .5); hit(T, '40tamtam.mf.aif', 32 * BAR, .7, dur=20, fade=9); hit(T, '40tamtam.pp.aif', 0, .7, dur=16, fade=7)
    T.pad([I(p) for p in STR], [v for v in VS if v[0] >= 16], 0, .5, bus='str', dyn=dy, att=.5, rel=1.4)
    line(T, 'vln_sec', "A5/6 | F5/6 | C5/3 | A5/3 | G5/6 | D5/3 | G5/3 | F5/6 | E5/6 | D5/3 | F5/3 | C5/3 | F5/3 | G5/6 | A5/3 | F5/3 | D5/3 | G5/3 | F5/6 | E5/6", 16, .5, bus='vl', att=.4, lp=6500, vcurve=[(0, .6), (.6, 1.1), (1, 1)])
    T.pad([I('vln_sec')], [(0, 16, [midi('A5')]), (44, 12, [midi('D5')]), (56, 4, [midi('A5')])], 0, .28, bus='hi', att=2.5, rel=3)
    vc(T, "A3/1 G3/2 | E3/1 A2/2 | D3/3 | -/3".replace('E3', 'E3'), 56, .4)
    T.pad([I('organ_ped')], [(v[0], v[1], [v[2][0]]) for v in VB if 16 <= v[0] < 44], 0, .5, bus='ped', dyn=dy, lp=700)
    metal(T, "D2 A2 D3 F3 A3 D4", 'metal', '40tamtam.bow.aif', win=.5, seed=9, mix=.75, dyn=[(0, 1), (16, .4), (44, 1), (60, 1)])
    T.fx('brass', [('hp', 38, 2), ('lp', 5000, 1)], 'vast', -9, rev2='hall', wet2=-6); T.fx('str', [('pk', 350, -1.5, 1)], 'hall', -5); T.fx('vl', [('hs', 7000, -3)], 'hall', -4); T.fx('hi', [('lp', 5000, 1)], 'vast', -5); T.fx('perc', [('hp', 30, 2), ('hs', 5000, -4)], 'hall', -7); T.fx('ped', None, 'hall', -10); T.fx('metal', None, 'vast', -6); T.fx('vc', None, 'vast', -7)
    return dict(brass=-20.5, str=-23, vl=-24, hi=-31, perc=-25, ped=-26, metal=-30, vc=-26)

@track(48, "[both] Dm9*8 Fmaj7/D*8 Am7/D*4 Bbmaj7/D*4 Gm9*8 Bbmaj7*4 Am7*4 Dsus2*8", lu=-22)
def europa_surface(T, H):
    V = dodge(T, voicelead(H, [('D2', 'D3'), ('A3', 'A4'), ('E4', 'F5'), ('A4', 'C6')]))
    for sb, n, ms in V:
        for j in range(0, n, 4):
            for q, m in enumerate(ms[1:]): T.note(I('glass'), m + 12 if m < 69 else m, (sb + j) * BAR + q * .9, 4 * BAR - .5, .3 - .04 * q, bus='glass', att=1.8, rel=2.8, pan=(q - 1) * .5, swell=[(0, .4), (.5, 1), (1, .4)], tune=T.r.normal(0, .02))
    T.pad([I('vln_sec'), I('vln_sec')], [(a, n, [m[2] + (12 if m[2] < 72 else 0), m[3] + (12 if m[3] < 76 else 0)]) for a, n, m in V], 0, .26, bus='hi', att=2.2, rel=2.4, lp=5000)
    T.pad([I('cb_nv')], [(a, n, [m[0]]) for a, n, m in V], 0, .35, bus='low', att=2, rel=2, lp=600)
    H1 = [(1, "A5 E5 D5"), (3, "G5 E5"), (6, "A5 F5 A4"), (9, "C6 A5 E5"), (12, "A5 G5"), (14, "E6 C6 A5"), (17, "G5 E5 C5"), (21, "D5 F5 A5"), (25, "D6 Bb5 A5"), (28, "G5 D5"), (30, "A5 F5 D5"), (33, "F5 D5 A4"), (37, "G5 E5 C5"), (41, "A5 G5 E5 A4"), (45, "D5")]
    for b, ns in H1:
        for i, n in enumerate(ns.split()): T.note(I('harp'), midi(n), b * BAR + i * (.4 if i < 2 else .8) + T.r.uniform(0, .05), 4, .42 - .05 * i, bus='harp', pan=T.r.uniform(-.5, .5), rel=1.5); T.notes.pop() if False else None
    for b, n in ((0, 'D6'), (8, 'E6'), (15, 'C6'), (22, 'D6'), (31, 'A5'), (39, 'E6'), (46, 'A5')): T.note(I('chimes'), midi(n), b * BAR + .8, 5, .3, bus='harp', pan=.3, rel=2)
    vc(T, "A3/3 | G3/3 | E3/3 | A2/3 | -/3 | D3/3 | F3/3 | E3/3 | -/3 | A3/3 | C4/3 | A3/3 | E3/3 | -/3", 2, .4, bus='vc', vib=(4.6, 9, .8), lp=3800); vc(T, "A3/1 G3/2 | E3/1 A2/2 | Bb2/3 | D3/3 | Bb3/3 | A3/3 | F3/3 | G3/3 | -/3 | D4/3 | A3/3 | F3/3 | D3/3 | F3/3 | A3/3 | -/3 | G3/3 | E3/3 | C3/3 | E3/3".replace("Bb2/3 | D3/3", "D3/3 | F3/3"), 20, .44, lp=3800, vib=(4.6, 9, .8)); vc(T, "A3/1 G3/2 | E3/1 A2/2 | -/3 | -/3", 40, .4, lp=3500)
    heart(T, range(4, 48), dyn=[(4, .1), (24, .7), (40, 1), (47, .5)]); air(T, .7, 9.6, 7, lo=700, hi=4200)
    T.fx('glass', [('hp', 250, 2)], 'ice', -4); T.fx('hi', [('hp', 300, 2), ('lp', 5500, 1)], 'ice', -4); T.fx('low', [('lp', 600, 2)], 'dark', -10); T.fx('harp', [('hp', 200, 2)], 'ice', -5); T.fx('vc', [('hp', 60, 2), ('hs', 6000, -4)], 'hall', -5); T.fx('sub', [('lp', 380, 2)], 'dark', -12); T.fx('air', None, 'ice', -4)
    return dict(glass=-24, hi=-29, low=-27, harp=-24, vc=-22, sub=-28, air=-39)

DIVE = "[aeo] Dm9*8 Bbmaj7/D*8 Gm9/D*8 Dm7*4 Am7*4 Bbmaj7*8 Fadd9/A*4 C*4 Dm9*12"
@track(60, DIVE, stems=('base', 'singer'), lu=-22)
def europa_dive(T, H):
    S1 = [(0, 0, 'A3', 5, 1, 'G3'), (2, 0, 'D3', 4, .8, 'E3'), (4, 0, 'A3', 2, .9), (4, 2, 'F3', 4, .9, 'A3'), (8, 0, 'D4', 5, 1, 'A3'), (10, 0, 'F3', 5, .8), (12, 1, 'A3', 5, .9, 'F3'), (16, 0, 'Bb3', 4, 1, 'G3'), (18, 0, 'A3', 4, .9, 'Bb3'), (20, 0, 'D3', 6, .9, 'G3'), (24, 0, 'A3', 1.2), (24, 1.5, 'G3', 3), (25, 1.5, 'E3', 1.3, 1, 'G3'), (26, 0, 'A2', 4), (28, 0, 'E4', 4, .9, 'C4'), (30, 0, 'C4', 5, .9, 'E4'), (32, 0, 'D4', 5, 1.1, 'A3'), (34, 0, 'F4', 4, 1, 'D4'), (36, 0, 'A3', 6, 1, 'Bb3'), (40, 0, 'A3', 1.2, 1.1), (40, 1.5, 'G3', 3, 1.1), (42, 0, 'C4', 6, 1.1, 'A3'), (44, 0, 'G3', 4, 1, 'C4'), (46, 0, 'E3', 5, .9, 'G3'), (48, 0, 'A3', 1.2, 1.1), (48, 1.5, 'G3', 2.5, 1.1), (49, .5, 'E3', 1.3, 1.1), (49, 2, 'A2', 4, 1.1), (51, 0, 'D3', 9, 1.1, 'A2')]
    V = dodge(T, voicelead(H, R4), [(e_[0], midi(e_[2])) for e_ in S1])
    for a, n, ms in V:      # blurred cello light: phase-randomised spectra of single pp cello tones
        for q, m in enumerate(ms):
            if T.dry: T.notes.append(('blur', m, a * BAR, n * BAR, .5)); continue
            z = min((z for z in I('cello').zones if z['vel'] == 1), key=lambda z: abs(z['midi'] - m)); L = int((n * BAR + 4) * SR)
            y = stretch(I('cello').wav(z)[int(.4 * SR):], L, .5, int(T.r.integers(1 << 30)), m - z['midi'], freeze=(.2, .9)); e = np.ones(L); k = int(2.5 * SR); e[:k] = np.sin(np.linspace(0, np.pi / 2, k)); e[-int(4 * SR):] = np.cos(np.linspace(0, np.pi / 2, int(4 * SR)))
            y *= (e / np.sqrt((y ** 2).mean()) * .05)[:, None].astype('f4'); y = y * np.array([1 - .25 * (q - 1.5) * .6, 1 + .25 * (q - 1.5) * .6], 'f4'); T.add('blur', y, a * BAR - 1.2, 1. if q else .9); T.notes.append(('blur', m, a * BAR, n * BAR, .5))
    T.pad([I('organ_ped'), I('cb')], [(a, n, [m[0], m[0]]) for a, n, m in V], 0, .4, bus='low', att=2, rel=2.5, lp=420)
    for b, tx in ((0, "A3/1 G3/2 | -/3 | E3/1 A2/2 | -/3"), (6, "F4/3 | -/3"), (10, "D4/1 A3/2 | -/3 | F3/3 | -/3"), (18, "Bb3/3 | A3/3 | -/3"), (24, "D4/3 | -/3 | A3/3 | -/3 | G4/1 E4/2 | -/3"), (32, "F4/1 D4/2 | A3/3 | -/3 | -/3 | D5/3 | -/3"), (40, "C5/3 | A4/3 | -/3 | -/3 | G4/3 | E4/3"), (48, motif('D4')), (55, "A3/3 | -/3")): pno(T, tx, b, .42, hold=7, lp=1100)
    heart(T, range(0, 60), dyn=[(0, .7), (30, 1), (60, .7)])
    # ---- singer layer: field voices + solo cello, call / answer on the pulse
    field(T, S1, 'sing', .5, bright=.55, att=.45, rel=2.2, pulses=.25); field(T, [(b + 1, (bt + .5) % 3, nname(midi(n) + 12 if midi(n) < 55 else midi(n)), d, .35) for b, bt, n, d, *_ in S1[::2]], 'sing2', .4, bright=.35, att=1.2, rel=3)
    vc(T, "-/3 | -/3 | A4/3 | F4/2 E4/1 | D4/3 | -/3 | Bb4/3 | A4/3 | F4/3 | D4/3 | -/3 | A4/2 Bb4/1 | D5/3 | Bb4/2 A4/1 | G4/3 | D4/3 | -/3 | A4/3 | F4/3 | C5/2 A4/1 | -/3 | E4/3 | G4/3 | A4/3 | F4/3 | D4/2 F4/1 | A4/3 | D5/3 | C5/2 A4/1 | F4/3 | D4/3 | -/3 | C5/3 | A4/3 | F4/3 | G4/3 | E4/3 | G4/2 E4/1 | C4/3 | E4/3", 8, .42, bus='s_vc', lp=3600, vib=(4.8, 12, .5))
    T.fx('blur', [('hp', 45, 2), ('lp', 2800, 1)], 'dark', -4); T.fx('low', [('lp', 420, 2)], 'dark', -9); T.fx('pno', [('hp', 60, 2), ('lp', 3600, 1)], 'dark', -3, rev2='ice', wet2=-9); T.fx('sub', [('lp', 380, 2)], 'dark', -8)
    T.fx('sing', [('hp', 80, 2), ('lp', 3600, 1)], 'dark', -4); T.fx('sing2', [('hp', 150, 2), ('lp', 2800, 1)], 'vast', 0); T.fx('s_vc', [('hp', 90, 2), ('lp', 3500, 1)], 'vast', -3)
    return dict(blur=-22, low=-25, pno=-23.5, sub=-25), dict(sing=-22, sing2=-29, s_vc=-25)

@track(36, "[aeo] Dm*4 Dm9*4 " + LULL_H + " Bbmaj9*2 F/A*2 Gm9*2 Bbadd9*6", loop=False, br=112)
def nereus_reveal(T, H):
    dy = [(0, .3), (8, .5), (12, .65), (16, .85), (22, 1), (26, 1.1), (30, .7), (33, .3), (36, 0)]
    heart(T, range(0, 34), dyn=[(0, 1.3), (6, 1.2), (12, .8), (26, .9), (30, 1.2), (33, .9)])
    T.pad([I('vln_sec')], [(1, 10, [midi('A5')])], 0, .22, bus='hi', att=3, rel=4)
    pno(T, "A4/1 G4/2 | E4/1 A3/2 | -/3 | -/3", 4, .42, hold=8)
    V = voicelead(H, R5, loop=False); T.pad([I(p) for p in STR], [v for v in V if v[0] >= 8 and v[0] < 34], 0, .45, bus='str', dyn=dy, att=.7, rel=2.0, lp=4200)
    vc(T, oct_(LULL, -1), 8, .55, vcurve=[(0, .8), (.4, .95), (.75, 1.15), (1, .85)])
    pno(T, " | ".join(["-/3"] * 8 + ["A4/3:.8 | C5/3:.9 | D5/3 | A4/3 | Bb4/3 | G4/3 | F4/3 | D4/3"]), 8, .4, hold=5); arp(T, [v for v in V if 16 <= v[0] < 30], "0 . 2 . 3 .", 0, .26, dyn=dy)
    line(T, 'vln_sec', "A4/1 G4/2 | F4/1 D4/2 | C5/3 | A4/3 | Bb4/2 A4/1 | G4/2 D4/1 | F4/3 | -/3", 24, .5, bus='vl', lp=5200, att=.2, vcurve=[(0, 1.05), (.5, 1), (1, .6)]); line(T, 'horn', "D4/3 | F4/3 | F4/3 | C4/3 | Bb3/3 | D4/3 | D4/3 | -/3", 24, .38, lp=2200, pan=.25)
    pno(T, "A4/1 G4/2 | -/3 | F4/1 D4/2 | -/3", 31, .36, hold=8, lp=1700); air(T, .6, 4.8, 3)
    T.fx('sub', [('lp', 420, 2)], 'dark', -12); T.fx('hi', [('lp', 5000, 1)], 'ice', -3); T.fx('pno', [('hp', 50, 2), ('lp', 4200, 1)], 'chamber', -9, rev2='hall', wet2=-11); T.fx('str', [('pk', 350, -1.5, 1), ('ls', 160, 1)], 'hall', -5); T.fx('vc', [('hp', 60, 2), ('hs', 7000, -3)], 'hall', -7); T.fx('vl', [('hs', 7000, -3)], 'hall', -4); T.fx('horn', None, 'hall', -4); T.fx('air', None, 'hall', -6)
    return dict(sub=-24, hi=-33, pno=-22, str=-22.5, vc=-19.5, vl=-23, horn=-26, air=-41)

@track(60, "[lyd] Fmaj7*4 C/E*4 Dm9*4 Am7*4 Fmaj7#11*4 Em7*4 Dm9*4 G*4 Cmaj9*4 Am7*4 Fmaj7*4 C/E*4 Dm9*4 Fmaj7*4 G*4")
def saturn_enceladus(T, H):
    V = voicelead(H, R5); VH = voicelead(H, [('F2', 'E3'), ('C3', 'C4'), ('G3', 'G4'), ('C4', 'D5'), ('G4', 'A5')]); dy = [(0, .5), (12, .7), (20, .8), (31, 1.05), (38, 1.1), (44, .9), (52, .7), (59, .5)]
    T.pad([I(p) for p in STR], V, 0, .43, bus='str', dyn=dy, att=.9, rel=1.5, lp=5000)
    for sb, n, ms in VH:    # harp plays lub-dub + the new third beat; hand chime answers on it
        for b in range(n):
            t = (sb + b) * BAR; k = (sb + b) % 4; g = float(np.interp(sb + b, *zip(*dy))) * .5 + .25
            T.note(I('harp'), ms[0], t, 3, .55 * g + .1, bus='harp', rel=1.2); T.note(I('harp'), ms[2], t + .4, 2.6, .45 * g + .05, bus='harp', rel=1.2, pan=.2); T.note(I('harp'), ms[[4, 3, 4, 3][k]], t + 1.6, 2.6, .42 * g + .05, bus='harp', rel=1.2, pan=-.25)
            if k == 1: T.note(I('harp'), ms[3], t + .8, 2.4, .3, bus='harp', rel=1., pan=.35)
            if k in (0, 2): T.note(I('chimes'), ms[4] + (12 if ms[4] < 74 else 0), t + 1.6, 4, .26 + .08 * (k == 0), bus='chime', rel=2, pan=.4 if k else -.4)
    line(T, 'vln_sec', "-/3 | -/3 | A4/3 | C5/2 E5/1 | G4/3 | C5/3 | B4/3 | G4/3".replace("B4/3", "E5/3") + " | F4/2 A4/1 | D5/3 | E5/2 D5/1 | A4/3 | C5/2 B4/1 | A4/3 | G4/2 E4/1 | C4/3", 0, .4, bus='vl', lp=5500, att=.25)
    vc(T, "A3/2 B3/1 | C4/3 | E4/2 F4/1 | A4/3 | G4/2 E4/1 | B3/3 | D4/2 E4/1 | G4/3 | A4/2 F4/1 | E4/2 D4/1 | A3/3 | F4/3 | D4/2 B3/1 | G3/3 | B3/2 D4/1 | G4/3", 16, .5, vcurve=[(0, .75), (.6, 1.1), (1, .9)])
    line(T, 'vln_sec', "E5/2 D5/1 | B4/2 G4/1 | C5/2 D5/1 | E5/3 | C5/2 A4/1 | G4/2 A4/1 | E5/3 | C5/3 | A4/1 G4/2 | E4/1 A3/2 | B4/3 | C5/3 | G4/3 | E4/3 | C5/3 | E4/3".replace("B4/3 | C5/3 | G4/3", "F4/3 | C5/3 | G4/3"), 32, .5, bus='vl', lp=6000, att=.2, vcurve=[(0, 1), (.5, 1), (1, .7)])
    line(T, 'psaltery', "D5/3 | -/3 | E5/3 | A5/3 | -/3 | A5/3 | C6/3 | -/3 | B5/3 | -/3 | D6/3 | -/3".replace('D5', 'D6').replace('E5', 'E6'), 48, .3, bus='psal', att=.5, rel=1.5)
    heart(T, range(60), kinds=('lub', 'dub', 'third'), g=.8); metal(T, "F3 C4 E4 G4 A4 C5", 'metal', '18crash.bow.aif', win=.3, seed=5, mix=.9)
    T.fx('str', [('hs', 6000, -1.5), ('pk', 350, -1.5, 1)], 'hall', -4); T.fx('harp', [('hp', 55, 2)], 'ice', -9, rev2='chamber', wet2=-10); T.fx('chime', [('hp', 400, 2)], 'ice', -3); T.fx('vl', [('hs', 7000, -2)], 'hall', -4); T.fx('vc', [('hp', 60, 2), ('hs', 7000, -3)], 'hall', -6); T.fx('psal', [('hs', 6000, -5)], 'ice', -2); T.fx('sub', [('lp', 1600, 1)], 'ice', -14); T.fx('metal', [('hp', 300, 2)], 'ice', -4)
    return dict(str=-22.5, harp=-22.5, chime=-28, vl=-23, vc=-21.5, psal=-31, sub=-29, metal=-34)

@track(60, "[aeo] Dm9*8 Bbmaj7*8 Gm9*8 Dm/F*4 Csus2*4 Bbmaj7*8 Fadd9/A*8 Gm9*4 Bbadd9*4 Dsus2*4", lu=-21)
def titan(T, H):
    V = dodge(T, voicelead(H, [('D2', 'D3'), ('A2', 'A3'), ('D3', 'D4'), ('F3', 'A4')])); dy = [(0, .5), (12, .8), (22, 1), (30, .8), (38, 1), (48, .9), (59, .45)]
    T.pad([I(p) for p in ('organ_ped', 'vc_sec', 'vla_sec', 'vla_sec')], V, 0, .42, bus='str', dyn=dy, att=1.6, rel=2.4, lp=1500)
    for sb, n, ms in V:
        for j in range(0, n, 4): T.note(I('tuba'), ms[0] if ms[0] >= 38 else ms[0] + 12, (sb + j) * BAR + .2, 3 * BAR, .38, bus='tuba', att=1.2, rel=1.6, swell=[(0, .2), (.5, 1), (1, .2)], lp=600)
    # solo contrabass: lullaby in double augmentation, tidal
    AUG = "A2/6 | F2/3 | D2/3 | -/6 | -/3 | D2/3 | F2/6 | G2/3 | Bb2/3 | G2/3 | F2/3 | D2/6 | Bb2/6 | A2/3 | G2/3 | D2/6 | -/6 | F2/6 | A2/3 | D3/3 | G2/6 | E2/3 | C2/3".replace('E2/3 | C2/3', 'D2/3 | C2/3')
    line(T, 'cb', AUG, 0, .6, bus='cbs', lp=2400, att=.35, rel=.9, vib=(4.2, 10, .8), pan=.05)
    line(T, 'cb', "F2/6 | G2/6 | D3/3 | Bb2/3 | F2/6 | C3/6 | A2/3 | G2/3 | F2/6 | A2/6 | Bb2/3 | A2/3 | G2/6 | D2/6 | F2/6 | A2/3 | G2/3 | E2/3 | D2/3", 32, .6, bus='cbs', lp=2400, att=.35, rel=.9, vib=(4.2, 10, .8), pan=.05)
    pno(T, motif('A3', tail=True).replace('E4/1', 'F4/1') , 4, .34, hold=8, lp=1100); pno(T, "D4/1 A3/2 | F3/3 | -/3 | -/3", 14, .32, hold=8, lp=1100); pno(T, "Bb3/3 | D4/3 | -/3 | A3/3", 20, .32, hold=8, lp=1100); pno(T, "A4/1 F4/2 | D4/1 A3/2 | -/3 | -/3 | -/3 | C4/3 | A3/3", 32, .34, hold=8, lp=1200); pno(T, "A4/1 G4/2 | F4/1 A3/2 | C4/3", 42, .34, hold=8, lp=1200); pno(T, "A4/1 G4/2 | E4/1 A3/2 | -/3", 57, .3, hold=8, lp=1100)
    line(T, 'bassoon', "D4/3 | C4/3 | A3/6 | -/6 | D4/2 F4/1 | E4/3 | D4/3 | A3/3 | C4/3 | A3/3 | F3/6 | A3/3 | G3/3".replace('E4/3', 'D4/3'), 36, .36, bus='bsn', lp=1800, att=.3, pan=-.25)
    heart(T, range(60), kinds=('lub', 'dub', 'third'), g=.55); heart(T, range(60), kinds=('deep',), bus='deep', g=1)
    x = stretch(perc('OceanDrum_Sus_2_Mid.wav'), T.L, .3, 5); T.add('tide', x / np.sqrt((x ** 2).mean()) * .05 * (1 + .8 * lfo(T.L, .1, 6))[:, None].astype('f4'), 0)
    T.fx('str', [('hp', 36, 2), ('lp', 1400, 1)], 'dark', -4); T.fx('tuba', [('lp', 700, 1)], 'dark', -6); T.fx('cbs', [('hp', 35, 2), ('pk', 800, 2, 1), ('hs', 5000, -3)], 'dark', -8); T.fx('pno', [('hp', 60, 2), ('lp', 1800, 1)], 'dark', -4); T.fx('bsn', [('lp', 2200, 1)], 'dark', -5); T.fx('sub', [('lp', 420, 2)], 'dark', -9); T.fx('deep', [('hp', 24, 2), ('lp', 260, 2)], 'dark', -12); T.fx('tide', [('hp', 90, 2), ('lp', 700, 1)], 'dark', -6)
    return dict(str=-23, tuba=-26, cbs=-20.5, pno=-24, bsn=-25, sub=-30, deep=-25, tide=-36)

@track(40, "[aeo] Dm9*16 Am7*8 Fmaj7*8 Dm9*8", lu=-29, br=96)
def uranus_silence(T, H):
    for b, n, d in ((1, 'A6', 6), (9, 'E6', 5), (17, 'G6', 5), (25, 'A6', 4), (31, 'C7', 3), (35, 'A6', 4)):
        T.note(I('violin'), midi(n), b * BAR, d * BAR, .25, bus='vn', att=2.8, rel=3.0, swell=[(0, .3), (.5, 1), (1, .2)], pan=.15, lp=6000)
    for b, n, d in ((6, 'E6', 4), (14, 'D6', 3), (21, 'E6', 4), (28, 'F6', 3), (38, 'E6', 3)): T.note(I('glass'), midi(n), b * BAR, d * BAR, .25, bus='gl', att=2.5, rel=3, pan=-.4, swell=[(0, .3), (.5, 1), (1, .2)])
    for b, n, v in ((0, 'D3', .3), (7, 'A3', .26), (12, 'E4', .26), (16, 'A2', .3), (22, 'G4', .24), (24, 'F2', .3), (30, 'E4', .24), (33, 'A3', .26), (39, 'D4', .22)): T.note(I('piano'), midi(n), b * BAR, 10, v, bus='pno', lp=1500, rel=2)
    x = stretch(perc('21ride.bow.aif'), T.L, .5, 3); x = tuned(x, [midi(q) for q in ('D5', 'A5', 'E6')], q=140, mix=.97); T.add('dust', x / np.sqrt((x ** 2).mean()) * .05 * (1 + .9 * lfo(T.L, .05, 3))[:, None].astype('f4'), 0)
    T.fx('vn', [('hp', 500, 2), ('hs', 6000, -4)], 'vast', -2); T.fx('gl', [('hp', 400, 2)], 'vast', -2); T.fx('pno', [('hp', 45, 2), ('lp', 3000, 1)], 'vast', -8, rev2='room', wet2=-14); T.fx('dust', [('hp', 400, 2)], 'vast', -3)
    return dict(vn=-30, gl=-33, pno=-26, dust=-40)

@track(48, "[aeo] Dsus2*8 Bbmaj7/D*8 Gm9/D*8 Am7/D*8 Bbmaj7*8 Csus2*4 Am7*4", lu=-23)
def triton_base(T, H):
    V = voicelead(H, [('D2', 'D3'), ('A3', 'A4'), ('D4', 'E5'), ('G4', 'A5')]); V2 = [(a + j, 4, m) for a, n, m in V for j in range(0, n, 4)]
    fieldpad(T, V2, idx=(1, 2, 3), v=.32, bright=.42, beatrate=.6, dyn=[(0, .4), (10, .8), (20, 1), (30, .8), (40, 1), (47, .5)])
    for a, n, ms in V2: T.note(I('glass'), ms[3] if ms[3] >= 70 else ms[3] + 12, a * BAR + 1.2, 3 * BAR, .28, bus='glass', att=2.2, rel=3, pan=T.r.uniform(-.5, .5), swell=[(0, .4), (.5, 1), (1, .3)])
    T.pad([I('cb_nv'), I('vc_sec')], [(a, n, [m[0], m[0] + (7 if (m[0] + 7) % 12 in H_pcs(T, a) else 12)]) for a, n, m in V], 0, .3, bus='low', att=2.5, rel=2.5, lp=700)
    for b, x in ((2, 'A4/1 G4/2 | E4/1 A3/2 | -/3 | -/3'), (12, "F4/1 D4/2 | A3/3 | -/3 | -/3"), (18, "A4/1 G4/2 | D4/1 Bb3/2 | -/3 | -/3"), (26, "E4/1 C4/2 | A3/3 | -/3 | -/3"), (34, "A4/1 F4/2 | D4/1 A3/2 | -/3 | -/3"), (42, "D4/1 G3/2 | -/3 | -/3")): pno(T, x, b, .34, hold=8, lp=1400)
    T.note(I('violin'), midi('A6'), 20 * BAR, 6 * BAR, .22, bus='vn', att=3, rel=3); T.note(I('violin'), midi('G6'), 40 * BAR, 4 * BAR, .2, bus='vn', att=3, rel=3)
    heart(T, range(48), kinds=('lub', 'dub', 'third'), g=.5, dyn=[(0, .4), (24, 1), (47, .4)]); heart(T, range(48), kinds=('deep',), bus='deep', g=.8)
    for b in (5, 17, 23, 37, 44): hit(T, 'bassdrum_roll_pp.wav', b * BAR, .6, 'gey', lp=160)
    T.fx('choir', [('hp', 140, 2), ('hs', 4000, -4)], 'ice', -3); T.fx('glass', [('hp', 400, 2)], 'ice', -3); T.fx('low', [('lp', 700, 1)], 'dark', -8); T.fx('pno', [('hp', 60, 2), ('lp', 2600, 1)], 'ice', -9, rev2='room', wet2=-14); T.fx('vn', [('hs', 5000, -5)], 'vast', -2); T.fx('sub', [('lp', 1200, 1)], 'ice', -12); T.fx('deep', [('hp', 24, 2), ('lp', 260, 2)], 'dark', -12); T.fx('gey', [('lp', 200, 2)], 'dark', -6)
    return dict(choir=-23, glass=-30, low=-27, pno=-24, vn=-35, sub=-30, deep=-29, gey=-33)

@track(46, "[aeo] Dm*4 Dm9*4 Bbmaj7*4 Fadd9/A*2 C*2 Gm9*2 Dm/F*2 Bbmaj7*2 F/A*2 Gm7*2 A7sus4*2 Bb*2 C*2 [maj] D*2 G/D*2 D*2 A7sus4*2 Dadd9*6", loop=False, br=112, lu=-19)
def triton_finale_answer(T, H):
    dy = [(0, .3), (8, .45), (16, .65), (24, .9), (28, 1.05), (31.5, 1.25), (32, 1.3), (39, 1.1), (41, .6), (44, .25), (46, 0)]
    heart(T, range(0, 44), kinds=('lub', 'dub'), dyn=[(0, 1.4), (6, 1.1), (30, 1.2), (40, 1.1), (43, .7)]); heart(T, range(8, 42), kinds=('third',), dyn=[(8, .5), (20, 1), (41, .4)]); heart(T, range(12, 41), kinds=('deep',), bus='deep')
    V = voicelead(H, R5, loop=False); VC = voicelead(H, [('D3', 'D4'), ('A3', 'A4'), ('D4', 'E5'), ('A4', 'B5')], loop=False)
    fieldpad(T, [v for v in VC if v[0] >= 2 or True], idx=(1, 2, 3), v=.3, dyn=[(0, .0), (2, .4), (8, .5), (20, .8), (32, 1.2), (40, .9), (45, .4)], bright=.5, beatrate=.6)
    T.pad([I(p) for p in STR], [v for v in V if v[0] >= 8], 0, .5, bus='str', dyn=dy, att=.6, rel=2)
    vc(T, "A3/1 G3/2 | E3/1 A2/2 | -/3 | -/3 | A3/2 F3/1 | D3/3 | A3/3 | -/3 | A3/2 C4/1 | F4/3 | E4/2 D4/1 | C4/3 | D4/2 Bb3/1 | A3/3 | A3/2 D4/1 | F4/3", 4, .55, vcurve=[(0, .75), (1, 1.05)])
    VH = voicelead(H, [('D3', 'D4'), ('A3', 'A4'), ('D4', 'E5'), ('A4', 'B5')], loop=False)
    for sb, n, ms in VH:
        if 8 <= sb < 40:
            for b in range(n):
                t = (sb + b) * BAR; g = .35 + .2 * float(np.interp(sb + b, *zip(*dy))); T.note(I('harp'), ms[0], t, 2.5, g, bus='harp', rel=1); T.note(I('harp'), ms[1], t + .4, 2.2, g * .85, bus='harp', rel=1, pan=.2); T.note(I('harp'), ms[3], t + 1.6, 2.2, g * .8, bus='harp', rel=1, pan=-.3)
                if b % 2 == 0: T.note(I('chimes'), ms[3] + (12 if ms[3] < 74 else 0), t + 1.6, 4, .3, bus='harp', pan=.4, rel=2)
    line(T, 'cb', "A2/3 | F2/3 | G2/3 | E2/3 | D2/3 | Bb2/3 | A2/3 | F2/3 | D2/3 | F2/3 | A2/3 | C3/3 | Bb2/3 | G2/3 | A2/3 | E2/3", 12, .6, bus='cbs', att=.3, lp=2200, vib=(4.3, 9, .7))
    line(T, 'violin', "A5/3 | F5/3 | D5/3 | F5/3 | C6/3 | A5/3 | Bb5/3 | D6/3 | D6/3 | E6/3 | D6/3 | F6/3 | E6/3 | G6/3", 18, .4, bus='vn', lp=6500, att=.4, vib=None, pan=.2)
    for a, n, ms in VC:     # moon metal + venus organ + mars recorder join
        if 20 <= a < 40:
            for q in (1, 2): T.note(I('vibes_bow'), ms[q], a * BAR, n * BAR, .35, bus='vib', att=.8, rel=2, pan=(q - 1.5) * .8)
            for m in ms[:3]: T.note(I('ren_organ'), m, a * BAR, n * BAR + .2, .32, bus='org', att=.6, rel=1.2, lp=1800)
    line(T, 'recorder', "D4/2 F4/1 | A4/3 | C5/2 A4/1 | F4/3 | Bb4/2 A4/1 | G4/2 D4/1 | E4/2 G4/1 | A4/3 | Bb4/3 | D5/3 | C5/3 | E5/3", 20, .5, bus='rec', lp=5200, vib=(4.8, 9, .5), pan=-.3)
    VB = voicelead(H, [('D2', 'D3'), ('A2', 'A3'), ('D3', 'D4'), ('F3', 'A4')], loop=False)
    for sb, n, ms in VB:
        if 24 <= sb < 42:
            g = float(np.interp(sb, *zip(*dy))); nn_ = min(n, 3)
            for q, (i_, m) in enumerate(zip(('tuba', 'tbn', 'tbn', 'horn'), ms)): T.note(I(i_), m, sb * BAR, nn_ * BAR + .1, .5 * g + .05, bus='brass', att=.35, rel=1.4, swell=[(0, .6), (.6, 1), (1, .8 if sb < 40 else .1)], pan=(q - 1.5) * .28, lp=2600)
    # arrival: the lullaby in D major, the plumb line finally touches ground
    TH = "A4/2 G4/1 | F#4/2 D4/1 | B4/2 A4/1 | G4/2 B4/1 | A4/2 F#4/1 | A4/1 D5/2 | E5/2 D5/1 | A4/2 E4/1 | D4/3 | -/3"
    line(T, 'vln_sec', oct_(TH, 1), 32, .75, bus='vl', att=.12, lp=8000, vcurve=[(0, 1), (.75, 1), (1, .5)]); line(T, 'vln_sec', TH, 32, .7, bus='vl', att=.12, lp=8000, vcurve=[(0, 1), (.75, 1), (1, .6)], pan=.2); vc(T, TH, 32, .75, vcurve=[(0, 1.1), (.8, 1), (1, .7)])
    line(T, 'horn', "A4/1 G4/2 | F#4/1 A3/2 | D4/6 | A4/1 F#4/2 | D4/3 | D4/3 | E4/3 | D4/3", 32, .6, bus='brass', lp=3500, pan=-.3)
    cresc_into(T, 'bassdrum_cresc_med.wav', 32, .9); cresc_into(T, 'susCymb1_cresc_7.5s.wav', 32, .55); hit(T, '40tamtam.mf.aif', 32 * BAR, .6, dur=20, fade=9); hit(T, 'bassdrum_hit_mf1.wav', 32 * BAR, .9)
    for b in range(33, 40): hit(T, 'bassdrum_hit_mp1.wav', b * BAR, .5)
    pno(T, "D2+A2/3 | -/3 | -/3 | -/3 | A4/1 G4/2 | E4/1 A3/2 | D4+F#3/3 | -/3 | -/3 | -/3".replace("| -/3 | -/3 | -/3 | A4/1", "| A4/1").replace("D4+F#3/3 | -/3 | -/3 | -/3", "F#3+D4/3 | -/3 | -/3"), 40, .42, hold=9); arp(T, [v for v in voicelead(H, RP, loop=False) if 24 <= v[0] < 40], "0 2 3 4 3 2", 0, .34, dyn=dy, bus='pno')
    for b, E_ in dict(sub=([('lp', 1500, 1)], 'chamber', -14), deep=([('hp', 24, 2), ('lp', 260, 2)], 'dark', -12), choir=([('hp', 140, 2), ('hs', 5000, -3)], 'ice', -4), str=([('pk', 350, -1.5, 1)], 'hall', -5), vc=([('hp', 60, 2), ('hs', 7000, -3)], 'hall', -7), harp=([('hp', 90, 2)], 'ice', -8), cbs=([('hp', 34, 2)], 'hall', -9), vn=([('hs', 6000, -4)], 'ice', -4), vib=(None, 'vast', -6), org=([('lp', 2500, 1)], 'dark', -6), rec=([('hs', 7000, -2)], 'hall', -5), brass=([('hp', 36, 2)], 'hall', -5), vl=([('hs', 8000, -2)], 'hall', -5), perc=([('hp', 28, 2), ('hs', 6000, -3)], 'hall', -7), pno=([('hp', 50, 2), ('lp', 5000, 1)], 'chamber', -9)).items(): T.fx(b, E_[0], E_[1], E_[2])
    return dict(sub=-25, deep=-28, choir=-24, str=-22, vc=-21.5, harp=-25, cbs=-25, vn=-29, vib=-29, org=-29, rec=-25.5, brass=-20.5, vl=-19, perc=-24, pno=-24)

@track(46, "[aeo] Dm9*4 Gm9/D*4 Bbmaj7*4 Dsus2*4 [lyd] Fmaj7*6 Em7*4 Fmaj9#11*4 Am7*4 Cmaj9/E*4 Fmaj7#11*8", loop=False, br=96, lu=-21)
def triton_finale_listen(T, H):
    heart(T, range(0, 11), dyn=[(0, 1.3), (4, .9), (8, .5), (10, .2)]); heart(T, range(0, 7), kinds=('third',), dyn=[(0, .8), (6, .2)]); heart(T, range(0, 5), kinds=('deep',), dyn=[(0, .9), (4, .3)])
    V = voicelead(H, [('C2', 'C3'), ('G3', 'G4'), ('C4', 'D5'), ('G4', 'A5')], loop=False)
    fieldpad(T, V, idx=(1, 2, 3), v=.3, bright=.45, beatrate=.5, dyn=[(0, .7), (4, .5), (8, .3), (11.9, .15), (12, 0), (15.9, 0), (16, .3), (22, .6), (30, 1), (38, .8), (45, .3)])
    vc(T, "A3/1 G3/2 | E3/1 A2/2 | -/3 | -/3 | A3/1:.8 G3/2:.8 | -/3 | -/3 | -/3 | A3/3:.5 | -/9", 0, .5)
    pno(T, "D2/3 | -/9 | G2/3 | -/9 | Bb1/3 | -/9", 0, .34, hold=10, lp=1200)
    # something of their own: exact inversion of the plumb line, A3 B3 D4 A4 E4, on a rhythm that is no heart (2+3+1 / 3+2+1 eighths)
    INV = ['A3', 'B3', 'D4', 'A4', 'E4']; pats = [(0, 2, 5), (0, 3, 5), (0, 2, 3), (1, 3, 5)]; k = 0
    for b in range(16, 44):
        pool = [midi(x) for x in INV] if b < 22 or b >= 26 else [midi(x) for x in ('B3', 'D4', 'E4', 'G4', 'D4')]
        dens = np.interp(b, [16, 20, 34, 43], [.35, .7, 1, .3]); g = np.interp(b, [16, 20, 32, 43], [.5, .8, 1.1, .4])
        for i, e in enumerate(pats[(b * 5) % 4]):
            if T.r.random() > dens and i: continue
            m = pool[k % 5]; k += 1; t = b * BAR + e * .4
            if m % 12 not in H_pcs(T, b) and m % 12 not in (9, 4): m += 0
            T.note(I('chimes'), m + 12 if m + 12 >= 60 else m + 24, t, 4, .34 * g, bus='bell', pan=T.r.uniform(-.6, .6), rel=2); T.add('ping', field_note(m, .5, int(T.r.integers(1 << 30)), att=.03, rel=1.1, bright=.5), t, .5 * g); T.notes.append(('ping', m, t, .5, g))
    T.pad([I(p) for p in STR], [v for v in voicelead(H, R5, loop=False) if v[0] >= 16], 0, .4, bus='str', dyn=[(16, .2), (24, .5), (32, 1), (38, .8), (45, .2)], att=1.5, rel=3, lp=4500)
    vc(T, "A3/2 B3/1 | D4/3 | A4/3 | E4/3 | A3/2 B3/1 | C4/3 | E4/3 | A4/3 | G4/3 | E4/3 | D4/3 | B3/3 | C4/6 | -/3 | -/3", 26, .45, vcurve=[(0, .6), (.45, 1.1), (1, .6)], lp=5000)
    pno(T, "A3/1 B3/2 | D4/1 A4/2 | E4/3 | -/3 | -/3 | -/3", 38, .36, hold=9); air(T, 1, 7.2, 4, dyn=[(0, .4), (10, .8), (13, 1.2), (18, .5), (46, .3)], lo=400, hi=2600)
    T.fx('sub', [('lp', 1200, 1)], 'ice', -12); T.fx('choir', [('hp', 140, 2), ('hs', 5000, -3)], 'ice', -3); T.fx('vc', [('hp', 60, 2), ('hs', 7000, -3)], 'hall', -5); T.fx('pno', [('hp', 45, 2), ('lp', 3800, 1)], 'ice', -9, rev2='chamber', wet2=-12); T.fx('bell', [('hp', 200, 2), ('hs', 7000, -2)], 'ice', -4); T.fx('ping', [('hp', 120, 2)], 'ice', -3); T.fx('str', [('pk', 350, -1.5, 1)], 'hall', -4); T.fx('air', None, 'ice', -4)
    return dict(sub=-26, choir=-24, vc=-22, pno=-23, bell=-25, ping=-26, str=-23.5, air=-37)

@track(48, "[maj] " + HOME_H + " Gmaj7*2 D/F#*2 Em7*2 Bm7*2 Gadd9*2 D/A*2 Asus4*2 A*2 " + HOME_H)
def homecoming(T, H):
    dy = [(0, .5), (10, .7), (18, .9), (28, 1.05), (32, 1.1), (42, 1), (47, .5)]; V = strings(T, H, v=.46, dyn=dy, att=.6, rel=1.3, lp=5500)
    arp(T, voicelead(H, RP), ["0 2 3 4 3 2", "0 1 3 4 2 3"], v=.35, dyn=[(0, .8), (30, 1), (46, .7)], skip=.03)
    pno(T, HOME, 0, .5, hold=3.2, lp=2700)
    vc(T, "B3/2 D4/1 | F#4/3 | A4/2 F#4/1 | D4/3 | E4/2 G4/1 | B4/3 | F#4/2 D4/1 | B3/3 | D4/2 G4/1 | B4/3 | A4/2 F#4/1 | D4/3 | E4/3 | D4/3 | C#4/2 E4/1 | A3/3", 16, .55, vcurve=[(0, .8), (.6, 1.15), (1, .85)])
    line(T, 'vln_sec', HOME, 32, .58, bus='vl', att=.14, lp=7000); vc(T, oct_(HOME, -1), 32, .5); line(T, 'horn', "D4/6 | D4/6 | B3/3 | D4/3 | D4/6 | A3/3 | D4/3 | E4/3 | B3/3 | D4/3 | E4/3 | D4/3 | -/3", 32, .4, lp=2600, pan=.25)
    heart(T, range(48), g=.8); air(T, .4)
    T.fx('str', [('pk', 350, -1.5, 1), ('ls', 160, 1)], 'hall', -5); T.fx('pno', [('hp', 55, 2), ('lp', 5500, 1), ('pk', 300, -1, 1)], 'chamber', -9, rev2='hall', wet2=-12); T.fx('vc', [('hp', 60, 2), ('hs', 7000, -3)], 'hall', -6); T.fx('vl', [('hs', 7500, -2)], 'hall', -5); T.fx('horn', None, 'hall', -4); T.fx('sub', [('lp', 420, 2)]); T.fx('air', None, 'hall', -6)
    return dict(str=-22.5, pno=-21, vc=-21.5, vl=-21.5, horn=-25.5, sub=-31, air=-42)

CRED = "[both] " + LULL_H + " " + LULL_H + " Dm9*4 Fadd9/C*4 G/B*4 Dm/A*2 Am7*2 Dm*2 Bb*2 F*2 C*2 Gm*2 Dm/F*2 Bb*2 C*2 [maj] " + HOME_H + " [mix] Dadd9*4 Dadd9*6"
@track(90, CRED, loop=False, br=96)
def credits(T, H):
    VP = voicelead(H, RP, loop=False); V = voicelead(H, R5, loop=False)
    pno(T, LULL, 0, .5, hold=3.4); arp(T, [v for v in VP if v[0] < 16], ["0 . 2 . 3 .", "0 . 2 . 1 ."], 0, .28, hold=3.6)
    dy = [(16, .5), (31, .85), (32, .6), (47, .95), (48, .9), (62, 1.25), (64, 1.0), (78, 1.0), (80, .4), (85, 0)]
    T.pad([I(p) for p in STR], [v for v in V if 16 <= v[0] < 82], 0, .47, bus='str', dyn=dy, att=.6, rel=2.2)
    vc(T, oct_(LULL, -1), 16, .58, vcurve=[(0, .85), (.7, 1.1), (1, .85)]); arp(T, [v for v in VP if 16 <= v[0] < 32], ["0 . 2 3 . 2", "0 . 2 . 3 4"], 0, .27, hold=3)
    arp(T, [v for v in VP if 32 <= v[0] < 48], ["0 2 3 2 4 2", "0 2 3 2 4 3"], 0, .36, dyn=[(32, .7), (47, 1.1)], hold=1.6)
    for sb, n, ms in V:
        if 32 <= sb < 64:
            for b in range(n): T.note(I('cb_pizz'), ms[0], (sb + b) * BAR, 1.6, .5, bus='pizz'); T.note(I('vc_pizz'), ms[1], (sb + b) * BAR + .4, 1.2, .35, bus='pizz', pan=.2)
    line(T, 'horn', "A3/3 | D4/3 | E4/3 | D4/3 | C4/3 | F4/3 | G4/3 | F4/3 | D4/3 | G4/3 | B4/3 | D4/3 | F4/3 | D4/3 | E4/3 | G4/3", 32, .5, lp=3200, pan=.25, bus='horn'); line(T, 'recorder', "-/3 | A4/2 F4/1 | E4/3 | -/3 | C5/2 A4/1 | G4/3 | F4/3 | -/3 | B4/2 G4/1 | D4/3 | G4/3 | -/3 | A4/3 | F4/3 | E4/3 | -/3", 32, .42, bus='rec', lp=5200, vib=(4.8, 8, .5), pan=-.3)
    for sb, n, ms in voicelead(H, [('D2', 'D3'), ('A2', 'A3'), ('D3', 'D4'), ('F3', 'A4')], loop=False):
        if 48 <= sb < 80:
            g = float(np.interp(sb, *zip(*dy))) * (1 if sb < 64 else .62)
            for q, (i_, m) in enumerate(zip(('tuba', 'tbn', 'tbn', 'horn'), ms)): T.note(I(i_), m, sb * BAR, n * BAR + .1, .55 * g, bus='brass', att=.35, rel=.8, swell=[(0, .7), (.5, 1), (1, .75)], pan=(q - 1.5) * .28, lp=2300)
    line(T, 'vln_sec', "A5/3 | F5/3 | D5/3 | F5/3 | A5/3 | C6/3 | G5/3 | E5/3 | D5/3 | Bb5/3 | A5/3 | F5/3 | D5/3 | F5/3 | E5/3 | G5/3", 48, .6, bus='vl', att=.25, lp=7000)
    cresc_into(T, 'bassdrum_cresc_med.wav', 48, .6); cresc_into(T, 'susCymb1_cresc_7.5s.wav', 48, .4); cresc_into(T, 'susCymb1_cresc_4s.wav', 64, .45); hit(T, '40tamtam.mf.aif', 48 * BAR, .5, dur=18, fade=8)
    for b in range(48, 64, 2): hit(T, 'bassdrum_hit_mp1.wav', b * BAR, .6)
    line(T, 'vln_sec', HOME, 64, .62, bus='vl', att=.14, lp=7500); vc(T, oct_(HOME, -1), 64, .55); arp(T, [v for v in VP if 64 <= v[0] < 80], ["0 2 3 4 3 2", "0 1 3 4 2 3"], 0, .33)
    fieldpad(T, [v for v in voicelead(H, [('D3', 'D4'), ('A3', 'A4'), ('D4', 'E5'), ('A4', 'B5')], loop=False) if 64 <= v[0] < 86], idx=(1, 2, 3), v=.3, bright=.45, beatrate=.6)
    pno(T, "D3+A3/3 | -/3 | A4/1 G4/2 | E4/1 A3/2 | F#3+D4/3 | -/3 | D2+A2/3:.6 | -/3 | -/3 | -/3", 80, .45, hold=9)
    heart(T, list(range(16, 80)) + list(range(80, 88)), dyn=[(16, .3), (32, 1), (79, .9), (87, .8)])
    for b, E_ in dict(pno=([('hp', 50, 2), ('lp', 5200, 1)], 'chamber', -9), str=([('pk', 350, -1.5, 1)], 'hall', -5), vc=([('hp', 60, 2), ('hs', 7000, -3)], 'hall', -6), pizz=([('lp', 3500, 1)], 'chamber', -8), horn=(None, 'hall', -4), rec=(None, 'hall', -5), brass=([('hp', 36, 2)], 'hall', -5), vl=([('hs', 8000, -2)], 'hall', -5), perc=([('hp', 28, 2), ('hs', 6000, -3)], 'hall', -7), choir=([('hp', 140, 2)], 'ice', -4), sub=([('lp', 420, 2)], 'room', -16)).items(): T.fx(b, E_[0], E_[1], E_[2])
    return dict(pno=-21.5, str=-22, vc=-20.5, pizz=-25, horn=-24, rec=-26, brass=-20.5, vl=-20.5, perc=-26, choir=-28, sub=-30)

@track(48, "[dor] Dm9*4 Cadd9*4 Fmaj7*4 G6*4 Am7*4 Fmaj7*4 Cmaj7*4 Em7*4 Dm9*4 G*4 Fmaj7*4 Am7*4", lu=-22, br=96)
def optional_worlds(T, H):
    dy = [(0, .5), (12, .8), (22, 1), (34, .9), (47, .5)]; strings(T, H, v=.36, dyn=dy, att=1.2, rel=1.8, lp=3200, R=R4, parts=['cb', 'vc_sec', 'vla_sec', 'vln_sec'])
    VV = voicelead(H, [('F3', 'F4'), ('C4', 'C5'), ('G4', 'G5')]); arp(T, VV, ["0 . . 1 . .", ". . 2 . . .", "0 . . . 1 .", ". . 2 . . 1"], v=.36, inst='vibes', bus='vibes', hold=5, dyn=dy)
    line(T, 'clar', "-/3 | A3/2 D4/1 | F4/3 | E4/3 | G4/2 E4/1 | D4/3 | -/3 | -/3 | C4/2 E4/1 | A4/3 | G4/1 F4/2 | C4/3 | D4/3 | B3/3 | -/3 | -/3 | E4/2 G4/1 | A4/3 | C5/2 A4/1 | E4/3 | F4/3 | C4/3 | -/3 | -/3", 0, .42, lp=3400, vib=(4.6, 5, .5), pan=-.2)
    line(T, 'flute', "G4/2 E4/1 | C5/3 | B4/3 | G4/3 | B4/2 A4/1 | G4/3 | E4/3 | -/3 | A4/1 G4/2 | E4/1 D4/2 | F4/3 | -/3 | B4/3 | D5/2 B4/1 | G4/3 | -/3 | C5/3 | A4/3 | E4/3 | -/3 | A4/1 G4/2 | E4/1 A3/2 | C4/3 | -/3".replace('A3/2', 'C4/2'), 24, .38, lp=4500, vib=(4.8, 8, .5), pan=.2)
    pno(T, "D2/3 | -/9 | C2/3 | -/9 | F2/3 | -/9 | G2/3 | -/9 | A2/3 | -/9 | F2/3 | -/9 | C2/3 | -/9 | E2/3 | -/9 | D2/3 | -/9 | G2/3 | -/9 | F2/3 | -/9 | A2/3 | -/9", 0, .32, hold=10, lp=1200); air(T, .8, 7.2)
    T.fx('str', [('lp', 3600, 1)], 'hall', -5); T.fx('vibes', [('hs', 6000, -3)], 'vast', -8); T.fx('clar', [('hs', 5000, -3)], 'hall', -5); T.fx('flute', [('hs', 6000, -3)], 'hall', -5); T.fx('pno', [('hp', 45, 2), ('lp', 2500, 1)], 'hall', -7); T.fx('air', None, 'vast', -4)
    return dict(str=-23.5, vibes=-23.5, clar=-23, flute=-23.5, pno=-26, air=-39)

# ---------------------------------------------------------------- stingers
@track(5, "[lyd] Dm9*1 Fmaj7#11*1 Cadd9*3", loop=False, lu=-19, br=112)
def st_discovery(T, H):
    for i, n in enumerate("D3 A3 E4 A4 D5".split()): T.note(I('harp'), midi(n), i * .2, 5, .5 + .03 * i, bus='harp', pan=(i - 2) * .2, rel=1.5)
    for i, n in enumerate("F3 C4 E4 B4 E5".split()): T.note(I('harp'), midi(n), BAR + i * .2, 5, .5, bus='harp', pan=(2 - i) * .2, rel=1.5)
    pno(T, "A4/1 G4/2 | E4/1 B4/2 | E5/3", 0, .5, hold=6); T.pad([I(p) for p in STR], [(0, 1, [38, 57, 64, 69, 72]), (1, 1, [41, 60, 64, 69, 76]), (2, 2, [48, 55, 64, 67, 74])], 0, .5, bus='str', dyn=[(0, .6), (1, .9), (2, 1)], att=.5, rel=2.2)
    T.note(I('chimes'), midi('G5'), 2 * BAR, 5, .4, bus='harp', rel=2)
    T.fx('harp', [('hp', 90, 2)], 'ice', -7); T.fx('pno', [('lp', 5000, 1)], 'hall', -8); T.fx('str', None, 'hall', -4); return dict(harp=-20, pno=-21, str=-23)
@track(3, "[aeo] Dsus2*3", loop=False, lu=-21, br=112)
def st_objective(T, H):
    pno(T, "D3+A3/1 A4/2 | D5+E4/3 | -/3", 0, .42, hold=6); T.note(I('vibes_bow'), midi('A4'), .3, 3, .35, bus='vib', att=.7, rel=2)
    T.fx('pno', [('lp', 4500, 1)], 'chamber', -8, rev2='hall', wet2=-10); T.fx('vib', None, 'hall', -4); return dict(pno=-20, vib=-28)
@track(6, "[aeo] Dm9*1 Bbmaj7*1 Fadd9/A*1 Csus2*3", loop=False, lu=-19, br=112)
def st_life_found(T, H):
    T.pad([I(p) for p in STR], [(0, 1, [38, 57, 60, 65, 76]), (1, 1, [46, 53, 62, 69, 74]), (2, 1, [45, 53, 60, 67, 77]), (3, 2, [48, 55, 62, 67, 79])], 0, .55, bus='str', dyn=[(0, .5), (1, .75), (2, 1), (3, 1)], att=.5, rel=2.6)
    vc(T, "A4/2 G4/1 | F4/2 A4/1 | C5/3 | D5/6", 0, .6); fieldpad(T, [(0, 1, [62, 69, 76]), (1, 1, [62, 69, 74]), (2, 1, [65, 72, 77]), (3, 2, [67, 74, 79])], v=.35, bright=.4); heart(T, range(4))
    for i, n in enumerate("C4 G4 D5 G5 C6".split()): T.note(I('harp'), midi(n), 3 * BAR + i * .13, 5, .45, bus='harp', pan=(i - 2) * .25, rel=2)
    T.fx('str', None, 'hall', -4); T.fx('vc', None, 'hall', -5); T.fx('choir', None, 'ice', -3); T.fx('harp', None, 'ice', -6); T.fx('sub', [('lp', 420, 2)]); return dict(str=-21, vc=-20, choir=-25, harp=-25, sub=-29)
@track(4, "[aeo] Dm*4", loop=False, lu=-19, br=112)
def st_crash(T, H):
    hit(T, 'bassdrum_hit_ff.wav', 0, 1); hit(T, 'gong_scrape_mf.wav', .1, .3, lp=2500); hit(T, '40tamtam.pp.aif', 0, .8, dur=8, fade=5, lp=1500)
    for i_, m in (('tuba', 38), ('tbn', 38), ('tbn', 45), ('cb', 38)): T.note(I(i_), m, 0, 2.6, .6, bus='low', att=.03, rel=2.2, swell=[(0, 1), (.25, .6), (1, .1)], lp=1100)
    pno(T, "D1+D2+A2/3 | -/3 | A3/3:.6 | -/3", 0, .6, hold=8, lp=900); T.add('sub', beat('lub'), 1 * BAR, .8); T.add('sub', beat('dub'), 1 * BAR + .4, .8); T.add('sub', beat('lub'), 2.1 * BAR, .5)
    T.fx('perc', [('hp', 26, 2), ('lp', 3000, 1)], 'dark', -8); T.fx('low', None, 'dark', -6); T.fx('pno', [('lp', 1800, 1)], 'dark', -5); T.fx('sub', [('lp', 420, 2)]); return dict(perc=-20, low=-22, pno=-23, sub=-25)

def render(name):
    import engine; d = TR[name]; H = d['harm']; engine.AVOID.clear()
    T = Track(name, d['bars'], H, d['loop']); T.dry = True; d['f'](T, H); av = {}
    for b, m, t, dur, v, g in [n for n in T.notes if len(n) == 6 and n[5] and n[3] > 1.1]:
        q = t / BAR
        while q < (t + min(dur, 4)) / BAR - .15: k = int(q + 1e-6); av.setdefault(k % T.bars, []).append((m, min((t + min(dur, 4)) / BAR, k + 1) * BAR - q * BAR)); q = k + 1
    engine.AVOID.update(av); T = Track(name, d['bars'], H, d['loop']); res = d['f'](T, H); mixes = res if isinstance(res, tuple) else (res,)
    chk = T.check(); rep = dict(name=name, seconds=T.L / SR, loop=d['loop'], stems={})
    lv = [T.mix({k: v for k, v in m.items()}) if not isinstance(res, tuple) else None for m in mixes]
    if isinstance(res, tuple):
        allb = dict(T.bus); lv = []
        for m in mixes: T.bus = {k: allb[k] for k in m}; lv.append(T.mix(m))
        left = set(allb) - set().union(*mixes); assert not left, left
    os.makedirs(OUT + '/pre', exist_ok=True)
    for st_, x in zip(d['stems'], lv): write(f"{OUT}/pre/{name if st_ == 'base' else name + '_' + st_}.wav", x)
    json.dump(dict(notes=[(b, int(m), float(t), float(dd), float(v)) for b, m, t, dd, v in T.notes], gains=T.mixinfo, rep=rep), open(f'{OUT}/{name}.json', 'w'))
if __name__ == '__main__':
    import time; os.makedirs(OUT, exist_ok=True)
    for n in (sys.argv[1:] or TR):
        t = time.time(); print(n, flush=True); render(n); print(f'   {time.time() - t:.0f}s', flush=True)
