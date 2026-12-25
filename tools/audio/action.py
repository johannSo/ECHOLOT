"""Third pass: fight, building, tension (docs/ACTION.md). Prospector robot, scanner beam against targets, antenna carrier, listening
posts, ice against the hull, near lightning, Titan's gust front. Same material and tools as build_sfx.py (CC0 recordings + synthesis).
World sounds are rendered dry and full-band: the game sends them through ground and boots, thin or dense air (AudioEngine MEDIA).
Everything a player has to recognise in a vacuum therefore carries its identity between 90 and 600 Hz.
Run after encode.py and extra.py:  python action.py [job ...]   (merges itself into manifest.json + credits/audio.md)"""
import os, sys, json
import build_sfx as B
from build_sfx import *
from encode import enc, ROOT, A
OUT = BASE + '/action'; os.makedirs(OUT, exist_ok=True); B.OUT = OUT; B.META = META = {}; X = {}
SPEED, REACH = 9., 10.                                # shock ring, same numbers as game/machines.ts
def out(name, x, *a, **k):
    """one-shots: take the sub-sonic offset out first, otherwise the mean of a sub sweep leaves a step at the end"""
    if not (len(a) > 2 and a[2]): x = fade(sos(st(x) if x.ndim == 1 else x, 'high', 24).astype('f4'), .0003, .02)
    B.out(name, x, *a, **k)
def job(f): X[f.__name__] = f; return f
def sw(f): return 2 * np.pi * np.cumsum(f) / SR       # frequency curve -> phase
def sub(d, f0, f1, k, tau, a=.0015): t = T(d); return st(np.sin(sw(f1 + (f0 - f1) * np.exp(-t / k))) * np.exp(-t / tau) * np.minimum(1, t / a))
def edge(t, a, b, r=.02): return np.clip((t - a) / r, 0, 1) * np.clip((b - t) / r, 0, 1)
def loud(x, i=.25):
    """drive into soft saturation: keeps weight audible on small speakers"""
    x = x / (np.abs(x).max() + 1e-9); return np.tanh(x / i) / np.tanh(1 / i)
def servo(f, seed=0, rough=.35):
    """geared motor following a frequency curve: motor line, tooth mesh, brush noise"""
    n = len(f); p = sw(f); y = np.sin(p) + .55 * np.sin(2 * p + 1) + .35 * np.sin(3.01 * p) + .22 * np.sin(5.02 * p + 2); y *= 1 + rough * np.sin(p / 7) * np.sin(p / 11 + 1)
    return y / 2 + sos(noise(n / SR + .001, seed, .4)[:n], 'band', [500, 2600]) * .10
def sparks(d, seed, rate_=170, tau=.12):
    r = R(seed); n = int(d * SR); y = np.zeros(n); t = np.cumsum(r.exponential(1 / rate_, int(d * rate_ * 2)))
    for q in t[t < d - .01]: k = int(q * SR); L = int(r.uniform(.0006, .004) * SR); y[k:k + L] += r.standard_normal(min(L, n - k)) * np.exp(-np.arange(min(L, n - k)) / (L / 3)) * r.uniform(.2, 1) * np.exp(-q / tau)
    return sos(y, 'band', [350, 9000])
def bed(key, a, d, seed, *f, r_=1., ev=.8): return nz(flt(even(decor(rate(raw(key, a, d * r_ + .4), r_), seed), .5, ev), *f), -22)
def beep(f, d, tau, a=.002): t = T(d); return st((np.sin(2 * np.pi * f * t) + .22 * np.sin(4.01 * np.pi * f * t) * np.exp(-t / tau * 2) + .07 * np.sin(2 * np.pi * f * 3.98 * t) * np.exp(-t / tau * 4)) * np.exp(-t / tau) * np.minimum(1, t / a))

@job
def schuerfer():
    tub = onsets(raw('Giant_Tub'), 10, .4, length=1., n=3); th = onsets(raw('R16-35'), 10, .3, length=.8, n=2); cl = onsets(raw('R15-07'), 12, .3, length=.8, n=4); lk = onsets(raw('MECHLock'), 12, .3, length=.4, n=4); ck = onsets(raw('MECHClik'), 12, .25, length=.12, n=6); pile = onsets(raw('Pile_Driver'), 8, .4, length=.7, n=3)
    peb = raw('Small_Stones'); deb = raw('Falling_rock', 1, 6); slide = raw('G43-05', 8, 8); cem = onsets(raw('Cement_slab'), 8, .3, length=.8, n=1)
    # rolling: worn gear motor, gravel under six wheels, one bearing that complains once per turn (4 turns = 7 s at 0.9 m/s)
    n = int(9 * SR); t = T(9); turn = 4 / 7.
    mo = servo(74 * (1 + .025 * np.sin(2 * np.pi * turn * t) + .012 * np.sin(2 * np.pi * 8 / 7. * t)), 1, .5); mo = nz(flt(st(mo), ('lp', 900, 1), ('pk', 220, 5, 1.2)), -25)
    ix = nz(flt(bed('Intex', 6, 6, 2, r_=.45), ('lp', 1100, 1), ('hp', 80, 2), ('pk', 210, 4, 1.4)), -27)[:n]; ix = np.pad(ix, ((0, n - len(ix)), (0, 0)))
    gr = nz(flt(even(decor(rate(slide, .8), 3), .8, .7), ('hp', 130, 1), ('lp', 2900, 1)), -26)[:n]; lump = np.zeros((n, 2), 'f4'); r = R(8)
    for i in range(120): x = st(sos(noise(.09, 900 + i, .8), 'band', [70, r.uniform(300, 2400)]) * np.exp(-T(.09) / r.uniform(.006, .02))); k = int(r.uniform(0, 8.9) * SR); lump[k:k + len(x)] += (x * r.uniform(.06, .5) ** 1.3)[:n - k].astype('f4')
    sq = pk(fade(flt(rate(raw('R16-30', 1.5, 1.2), .62), ('lp', 1500, 1), ('hp', 180, 2)), .15, .4)[:int(.9 * SR)], -15); ex = place(9, *[(q / turn + .5, sq, (1, .6, .85, .5, 1, .6)[q % 6]) for q in range(5)])
    m = min(len(mo), len(gr), len(ix)); out('schuerfer_drive_loop', loopify((mo[:m] + ix[:m] + gr[:m] + lump[:m] + ex[:m]) * (1 + .14 * np.sin(2 * np.pi * 8 / 7. * t[:m]))[:, None], 7, 1.5), 'air', 'machine', True, lu=-25, mono=True, br=56)
    # feet: hydraulics press down, four thuds a hair apart, gravel gives way
    d = 1.35; t = T(d); hy = servo(np.interp(t, [0, .1, .5, .62], [70, 190, 150, 60]), 2, .4) * edge(t, .0, .56, .05); ev = [(0, nz(flt(st(hy), ('lp', 1300, 1)), -24), 1), (0, pk(flt(lk[0], ('lp', 3000, 1)), -14), 1)]
    for i, q in enumerate((.30, .39, .47, .58)): ev += [(q, pk(flt(damp(rate(th[i % 2], .5 + .05 * i), .07), ('lp', 1100, 1)), -9), 1), (q, sub(.4, 96 - 7 * i, 52, .02, .07), .28 + .1 * i), (q + .01, fade(pk(flt(rate(peb[int((1.1 * i + .2) * SR):][:int(.5 * SR)], .8), ('lp', 2600, 1)), -17), .01, .3), 1)]
    out('schuerfer_anchor', fade(place(d, *ev), .001, .4), 'air', 'machine', peak=-5, mono=True, br=56)
    # blows: one, two, THREE. The first two answer each other with the pawl of the lifting hammer, the third lets go completely
    for i, (q, w, d, f0) in enumerate(((1., .85, .5, 104), (1.07, .92, .5, 112), (.74, 1.2, 1.5, 88))):
        big = i == 2; ev = [(0, sub(d, f0, f0 * .40, .035, .20 if big else .085), w), (0, st(loud(sub(d, f0 * 1.9, f0 * .98, .03, .10 if big else .05), .3)), .34 * w), (0, pk(flt(rate(tub[0], .55 * q), ('lp', 900, 1), ('pk', 260, 5, 1.2)), -4), .7), (0, pk(flt(damp(rate(cl[0], .62 * q), .10 if big else .05), ('lp', 3400, 1)), -8), .8), (.001, pk(flt(rate(pile[0], .8 * q), ('lp', 4000, 1)), -8), .8), (.004, pk(flt(rate(cem[0], .8 * q), ('lp', 3000, 1)), -9), .7 if big else .45), (0, st(sos(noise(.05, 60 + i), 'band', [300, 3500]) * np.exp(-T(.05) / .006)), .35)]
        if big: ev += [(.05, fade(pk(flt(rate(deb, .75)[:int(1.4 * SR)], ('lp', 2600, 1)), -13), .02, .9), 1), (.03, fade(st(sos(noise(1.4, 71, 1.3), 'band', [35, 190]) * np.exp(-T(1.4) / .33)), .02, .5), .16)]
        else: ev += [(.17, pk(flt(ck[i], ('lp', 3800, 1)), -12), 1), (.17, st(modal(.2, ((230, .5, .02), (410, .4, .012), (890, .2, .006)), i)), .10), (.215, pk(flt(ck[i + 2], ('lp', 3000, 1)), -19), 1)]
        body = place(d, *[q for q in ev if q[0] < .15]); t = T(d)[:len(body)]; body *= np.exp(-np.maximum(0, t - (.10 if big else .03)) / (.30 if big else .060))[:, None].astype('f4')   # dry ground: three blows a third of a second apart must stay three
        out(f'schuerfer_blow_{i + 1}', fade(np.tanh(1.25 * (body + place(d, *[q for q in ev if q[0] >= .15]))), .0006, .5 if big else .25), 'air', 'machine', peak=-1.5 if big else -4, mono=True, br=64)
    # ring: surface wave running out. The file is a clock: it passes the listener REACH / SPEED s after its start (foley jumps in later for shorter distances)
    P0 = REACH / SPEED; d = P0 + 1.2; t = T(d); u = np.maximum(0, P0 - t) * SPEED; g = 1 / (1 + u / 1.1) * np.where(t > P0, np.exp(-(t - P0) / .16), 1); lo = sos(noise(d, 80, 1.2), 'band', [38, 300]) * g; lo2 = np.sin(sw(48 + 52 * np.minimum(1, t / P0) ** 2)) * g
    his = sos(noise(d, 81, .3), 'band', [700, 5200]) * (g ** 1.3 * .5 + .10 * np.exp(-np.abs(t - P0 - .12) / .25) * (t > P0)); r = R(82); pt = np.zeros((len(t), 2), 'f4')
    for i in range(170):   # pebbles jump when the front reaches them, fall back afterwards
        q = P0 + (r.exponential(.3) if i % 3 else -r.exponential(.16)); q = max(.02, min(d - .1, q)); c = modal(.05, ((r.uniform(900, 3600), .5, .004), (r.uniform(300, 700), .3, .007)), i, .0008); k = int(q * SR); pt[k:k + len(c)] += st(c)[:len(pt) - k] * r.uniform(.02, .12)
    out('schuerfer_ring', fade(np.tanh(1.2 * place(d, (0, st(nz(lo, -17)), 1), (0, st(lo2), .32), (0, st(nz(his, -31)), 1), (0, pt, .8), (P0 - .02, sub(.7, 92, 40, .04, .12, .012), .6), (P0 - .03, fade(pk(flt(rate(deb[int(.6 * SR):], .9)[:int(.9 * SR)], ('lp', 3200, 1)), -14), .03, .6), 1))), .02, .6), 'air', 'machine', peak=-3, mono=True, br=64)
    # horn: latch, six petals on a rising servo, then the open bell answers with its own hollow fifth and breathes. Nothing else in the game rises like this
    d = 3.2; t = T(d); f = np.interp(t, [0, .04, .42, .5, d], [120, 135, 430, 440, 440]); s = servo(f, 5, .3) * edge(t, .02, .47, .03); hol = sum(a * np.sin(2 * np.pi * q * t + .25 * np.sin(2 * np.pi * 5.2 * t) + p) for q, a, p in ((196, 1, 0), (294, .75, 1), (392, .5, 2), (588, .25, 0), (882, .1, 1)))
    br = fftfilt_circ(noise(d, 86, .5).astype('f4')[:len(t)], eq(('pk', 196, 26, 9), ('pk', 294, 24, 9), ('pk', 392, 20, 9), ('hp', 120, 2), ('lp', 1500, 1))); br /= rms(br); env = np.clip((t - .30) / .28, 0, 1) ** 1.5 * np.exp(-np.maximum(0, t - .7) / 1.3) * (1 + .18 * np.sin(2 * np.pi * 1.6 * t))
    ev = [(0, pk(flt(lk[1], ('lp', 3600, 1)), -8), 1), (0, st(modal(.25, ((148, .7, .035), (310, .4, .02), (720, .2, .01)), 7)), .4), (0, nz(flt(st(s), ('lp', 2200, 1)), -17), 1), (0, st(hol * env), .17), (0, st(br * env), .045)] + [(.10 + .36 * (i / 5) ** .8, pk(flt(rate(ck[i], .8 + .06 * i), ('lp', 4200, 1)), -13 + i * .6), 1) for i in range(6)] + [(.47, st(modal(.5, ((392, .5, .07), (587, .35, .05), (1180, .15, .03)), 8)), .28)]
    out('schuerfer_open', fade(place(d, *ev), .0008, .9), 'air', 'machine', peak=-5, mono=True, br=64)
    d = 1.0; t = T(d); f = np.interp(t, [0, .3, .36], [430, 140, 90]); s = servo(f, 6, .3) * edge(t, 0, .34, .02)
    ev = [(0, nz(flt(st(s), ('lp', 2000, 1)), -17), 1)] + [(.03 + .28 * (i / 5) ** 1.2, pk(flt(rate(ck[5 - i], 1.1 - .06 * i), ('lp', 3800, 1)), -14), 1) for i in range(6)] + [(.35, pk(flt(damp(rate(cl[1], .7), .07), ('lp', 2600, 1)), -6), 1), (.35, sub(.4, 150, 88, .02, .05), .5), (.35, st(modal(.3, ((176, .6, .05), (330, .3, .03)), 9)), .35)]
    out('schuerfer_close', fade(place(d, *ev), .001, .4), 'air', 'machine', peak=-6, mono=True, br=56)
    # overload lands: arc in the horn, struck petals, the drive stumbles
    d = 1.5; t = T(d); f = np.interp(t, [0, .08, .2, .3, .45, .6, 1.0], [520, 260, 330, 170, 230, 120, 60]); s = servo(f, 10, .9) * edge(t, .03, .95, .06) * (.5 + .5 * np.sign(np.sin(2 * np.pi * 17 * t))) ** .5 * np.exp(-t / .34)
    ev = [(0, st(sparks(1.2, 11, 260, .22)), 1.1), (0, pk(flt(rate(cl[2], .9), ('lp', 5000, 1)), -7), .8), (0, st(modal(.9, ((311, .6, .16), (466, .5, .12), (739, .35, .09), (1318, .2, .06)), 12)), .42), (0, sub(.5, 170, 72, .03, .07), .55), (0, nz(flt(st(s), ('lp', 1800, 1)), -20), 1), (.34, st(sparks(.4, 13, 200, .07)), .5), (.62, st(sparks(.3, 14, 160, .05)), .35)]
    out('schuerfer_hit', fade(place(d, *ev), .0006, .6), 'air', 'machine', peak=-3, mono=True, br=64)
    # last one: arc, motor runs down, hammer falls out of its pawl, feet lose pressure, petals sag, silence
    d = 4.6; t = T(d); f = 34 + 250 * np.exp(-t / .75); s = servo(f, 15, .6) * edge(t, .02, 3.4, .1) * np.exp(-t / 1.5); h = flt(raw('R17-35', 1, 3), ('hp', 250, 1), ('lp', 3200, 1)); gr_ = flt(rate(raw('R26-05', 6, 2.4), .55), ('lp', 900, 1), ('hp', 70, 2))
    ev = [(0, st(sparks(1.8, 16, 240, .35)), 1.), (0, pk(flt(rate(cl[3], .8), ('lp', 4200, 1)), -8), .8), (0, sub(.6, 180, 60, .04, .1), .6), (0, nz(flt(st(s), ('lp', 1600, 1)), -17), 1), (1.32, pk(flt(rate(tub[1], .5), ('lp', 900, 1)), -5), .8), (1.32, sub(.8, 88, 38, .03, .14), .7), (1.36, fade(pk(flt(deb, ('lp', 2400, 1))[:int(1.2 * SR)], -17), .02, .8), 1), (1.7, fade(pk(h[:int(1.6 * SR)], -19), .05, 1.2), 1), (1.9, fade(pk(gr_[:int(1.9 * SR)], -14), .3, .8), 1)] + [(q, pk(flt(rate(ck[i], .6), ('lp', 2600, 1)), -15 - i), 1) for i, q in enumerate((2.3, 2.52, 2.83, 3.3))] + [(3.52, pk(flt(damp(rate(cl[1], .6), .08), ('lp', 1500, 1)), -13), 1)]
    out('schuerfer_off', fade(place(d, *ev), .0006, 1.), 'air', 'machine', peak=-3, mono=True, br=64)
@job
def beam():
    # charge heard through the suit scanner. The game raises rate and level with progress: a ladder of partials that climbs an octave and a half
    n = 2 * SR; t = np.arange(n) / SR; w = lambda f, p=0: np.sin(2 * np.pi * f * t + p); fl = .62 + .38 * (.5 + .5 * w(19)) ** 2; y = (w(220) + .6 * w(330, 1) + .42 * w(440.5, 2) + .28 * w(660, 1) + .16 * w(880.5) + .10 * w(1320, 2) + .05 * w(1980)) * fl + .22 * np.sin(2 * np.pi * 110 * t + 2.4 * w(27.5)); z = fftfilt_circ(noise(2, 21, .4).astype('f4')[:n], eq(('hp', 900, 2), ('lp', 4200, 2))); z = z / rms(z) * .10 * (.4 + .6 * (.5 + .5 * w(38)) ** 3)
    out('beam_hit_loop', st(np.tanh(y * .55) + z), 'ui', 'machine', True, lu=-27, mono=True, br=56)
    # the scanner confirms: discharge, then a clear high fifth. Same family as scan_confirm, but shorter and struck
    ck = onsets(raw('MECHClik'), 12, .25, length=.1, n=2); out('beam_confirm', fade(verb(place(.9, (0, pk(flt(ck[0], ('hp', 300, 1)), -8), 1), (0, sub(.2, 420, 160, .015, .03), .5), (.012, beep(880, .8, .13), .42), (.075, beep(1318.5, .8, .20), .40)), 'chamber', -14, .3), .0005, .4), 'ui', 'machine', peak=-9, mono=True, br=56)
    # overloaded: a spark, 90 ms of dry buzz, relay drops, nothing. No tail at all
    t = T(.24); bz = np.sign(np.sin(2 * np.pi * 100 * t)) * .5 + np.sign(np.sin(2 * np.pi * 203 * t + 1)) * .3; bz = sos(bz + sos(noise(.24, 22), 'band', [900, 5000]) * .35 * (np.sin(2 * np.pi * 100 * t) > .2), 'band', [160, 3800]) * edge(t, .002, .094, .0025)
    out('beam_jam', fade(place(.24, (0, st(sparks(.05, 23, 500, .02)), 1.4), (0, st(bz), .7), (.094, pk(flt(ck[1], ('lp', 5000, 1)), -7), 1), (.094, st(modal(.1, ((190, .6, .012), (430, .3, .006)), 24)), .4)), .0004, .06), 'ui', 'machine', peak=-7, mono=True, br=56)
@job
def knock():
    sl = raw('Glove_Slap'); c = onsets(raw('Swish'), 12, .3, length=.5, n=6); ox = nz(even(raw('Oxygen', 3, 6), .2, .9), -20)
    # breath driven out, half a gasp back in: same vocal tract as the breathing loops
    def br(d, seed, f1, f2, f3, sh): m = int(d * SR); u = np.linspace(0, 1, m); s = ox[seed * 4000:][:m].mean(1) * .25 + noise(d + .01, seed, .4)[:m] * .08; b = flt(s, ('hp', 170, 2), ('pk', f1, 9, 1.6), ('pk', f2, 6.5, 2.), ('pk', f3, 5, 3), ('lp', 4200, 2)); return st(b / rms(b) * .1 * np.sin(np.pi * u ** sh) ** 1.3)
    ev = [(0, sub(.7, 92, 40, .03, .11), .95), (0, st(loud(sub(.3, 190, 105, .02, .035), .3)), .3), (0, pk(flt(sl, ('lp', 2400, 1)), -6), .8), (.004, st(modal(.35, ((385, .5, .03), (715, .35, .02), (1180, .22, .012), (2150, .08, .006)), 31)), .30), (.02, pk(flt(c[0], ('lp', 1900, 1), ('hp', 160, 2)), -10), 1), (.05, br(.42, 1, 600, 1300, 2500, .32), 2.3), (.22, pk(flt(c[1], ('lp', 1600, 1), ('hp', 160, 2)), -14), 1), (.24, st(modal(.2, ((640, .4, .012), (1500, .3, .006)), 33)), .10), (.72, br(.40, 5, 1050, 2300, 3400, .8), 1.3)]
    out('knock_suit', fade(verb(place(1.35, *ev), 'room', -20, .15), .0008, .3), 'suit', 'machine', peak=-3, mono=True, br=64)
@job
def posts():
    lk = onsets(raw('MECHLock'), 12, .3, length=.4, n=4); ck = onsets(raw('MECHClik'), 12, .25, length=.12, n=6); th = onsets(raw('R16-35'), 10, .3, length=.8, n=2); cl = onsets(raw('R15-07'), 12, .3, length=.8, n=4); peb = raw('Small_Stones'); rt = raw('G27-01', 3, 4); mt = raw('MECHSwtch')
    foot = lambda i: place(.5, (0, pk(flt(damp(rate(th[i % 2], .8 + .08 * i), .05), ('lp', 1600, 1)), -10), 1), (0, sub(.3, 120 - 9 * i, 66, .02, .045), .4), (.006, fade(pk(flt(peb[int((.3 + 1.7 * i) * SR):][:int(.4 * SR)], ('lp', 3200, 1)), -16), .004, .25), 1)); s = sos(noise(.5, 41, .6), 'band', [420, 2600]) * np.interp(T(.5), [0, .08, .38, .42, .5], [0, .8, 1, 0, 0]); tele = nz(flt(st(s), ('pk', 1150, 6, 2)), -29)
    # three legs find the ground, mast slides up, clamp, battery lid, and the receiver wakes with one quiet tone
    out('post_set', fade(place(2.5, (0, foot(0), 1), (.17, foot(1), .8), (.36, foot(2), 1.1), (.55, tele, 1), (.97, pk(flt(lk[0], ('lp', 4500, 1)), -8), 1), (.97, st(modal(.3, ((262, .5, .03), (520, .3, .02), (1150, .2, .01)), 42)), .3), (1.28, pk(flt(ck[0], ('lp', 5000, 1)), -14), 1), (1.55, beep(880, .9, .22, .01), .055), (1.55, beep(440, .9, .25, .01), .07)), .001, .5), 'suit', 'build', peak=-7, mono=True, br=56)
    out('post_take', fade(place(1.7, (0, pk(flt(lk[1], ('lp', 4000, 1)), -9), 1), (.16, tele[::-1].copy(), .9), (.68, pk(flt(damp(rate(cl[2], .9), .05), ('lp', 2400, 1)), -13), 1), (.86, fade(pk(flt(peb[int(3 * SR):][:int(.6 * SR)], ('lp', 2600, 1)), -14), .05, .3), 1), (.9, sub(.3, 90, 62, .02, .05), .25)), .001, .4), 'suit', 'build', peak=-9, mono=True, br=56)
    # ground anchor: two strokes on the head, ratchet takes up the slack, the guy line comes under tension
    hm = onsets(raw('Stake,_Hammer'), 8, .3, length=.5, n=3); ra = flt(rate(trim(rt), .95)[:int(.62 * SR)], ('hp', 140, 1), ('lp', 4200, 1)); t = T(1.3); pl = np.sin(sw(118 + 34 * np.minimum(1, t / .16))) + .5 * np.sin(2 * sw(118 + 34 * np.minimum(1, t / .16)) + 1) + .3 * np.sin(3.02 * sw(118 + 34 * np.minimum(1, t / .16))) + .12 * np.sin(5.1 * sw(118 + 34 * np.minimum(1, t / .16)))
    hit = lambda i: place(.5, (0, pk(flt(rate(hm[i % len(hm)], .8), ('lp', 5000, 1)), -7), 1), (0, sub(.3, 110, 60, .02, .05), .5), (0, st(modal(.4, ((540, .4, .05), (1340, .25, .03), (2600, .1, .015)), 44 + i)), .16))
    out('anchor_set', fade(place(2.4, (0, hit(0), .85), (.30, hit(1), 1.), (.66, fade(pk(ra, -11), .02, .12), 1), (1.22, st(pl * np.exp(-t / .24) * np.minimum(1, t / .004)), .26), (1.22, pk(flt(lk[2], ('lp', 4000, 1)), -10), 1)), .0008, .5), 'air', 'build', peak=-4, mono=True, br=56)
@job
def signals_():
    # antenna carrier: one steady 784 Hz, above the drones of the score (the Moon holds an A at 440), clean, a trace of the second harmonic, the slow breathing of the path. Deliberately without any beat
    n = 8 * SR; t = np.arange(n) / SR; y = (np.sin(2 * np.pi * 784 * t + .12 * np.sin(2 * np.pi * .25 * t)) + .10 * np.sin(2 * np.pi * 1568 * t + 1) + .035 * np.sin(2 * np.pi * 2352 * t + 2) + .05 * np.sin(2 * np.pi * 392 * t)) * (1 + .03 * np.sin(2 * np.pi * .375 * t))
    out('carrier_loop', st(y), 'signal', 'build', True, lu=-30, mono=True, br=48)
    # counting tube on a tiny speaker: one impulse, one resonance, gone after 15 ms
    for i, (f, g) in enumerate(((2650, 1), (2900, .8), (2480, .9), (3150, .7))): out(f'geiger_{i + 1}', fade(st(modal(.05, ((f, .8, .0019), (f * .37, .25, .0022), (f * 1.9, .25, .0009)), 50 + i, .0002)) * g, .0002, .02), 'suit', 'build', peak=-6 + 20 * np.log10(g), mono=True, br=56)
@job
def icefight():
    r = R(55); br_ = onsets(raw('ICEBrk'), 8, .3, length=.7, n=2); dr = onsets(raw('ICECrsh_Dropping'), 6, .3, length=1.4, n=1); sl = onsets(raw('Cement_slab'), 6, .3, length=1.2, n=1); fr = raw('ICEFric'); tub = onsets(raw('Giant_Tub'), 10, .4, length=1., n=3); th = onsets(raw('R16-35'), 10, .3, length=.8, n=2)
    def shards(d, seed, k, lo, hi):
        q = R(seed); y = np.zeros((int(d * SR), 2), 'f4')
        for i in range(k): f = q.uniform(lo, hi); c = modal(.12, ((f, .5, .011), (f * 1.71, .3, .006), (f * 2.9, .12, .003)), seed + i, .0005); a = int(min(d - .13, .02 + q.exponential(d * .22)) * SR); p = q.uniform(.2, .8); y[a:a + len(c)] += (np.stack([c * np.sqrt(1 - p), c * np.sqrt(p)], 1) * q.uniform(.03, .22)).astype('f4')
        return y
    # breaks in the beam: heard through the scanner, which reads the surface like a laser microphone
    for i, q in enumerate((1., 1.15, .82)): out(f'ice_shatter_{i + 1}', fade(verb(place(1.7, (0, pk(flt(rate(br_[i % 2], q), ('hp', 120, 1)), -4), .9), (.01, pk(flt(rate(dr[0], q * 1.05), ('hp', 100, 1)), -5), .8), (0, sub(.4, 210 * q, 90, .02, .05), .45), (.02, shards(1.5, 60 + 40 * i, 60, 1200, 5200), .9), (.12 + .05 * i, pk(rate(br_[(i + 1) % 2], 1.35 * q), -13), .8)), 'ice', -20, .3), .0006, .8), 'ui', 'ice', peak=-5, br=72)
    # strikes the ship: hull rings, block bursts, pieces scrape away along the plating
    cr = flt(rate(raw('R16-30', 1.5, 3), .5), ('lp', 900, 1), ('hp', 70, 2))
    for i, q in enumerate((1., .86)):
        sc = fade(pk(flt(rate(fr[int(1.5 * i * SR):][:int(2.4 * SR)], .7), ('lp', 1700, 1), ('hp', 160, 1)), -15), .1, .9); out(f'ice_hull_{i + 1}', fade(verb(place(2.8, (0, sub(1., 96 * q, 36, .035, .17), .85), (0, st(loud(sub(.5, 205 * q, 108, .02, .05), .3)), .25), (0, pk(flt(rate(tub[i], .55 * q), ('lp', 1500, 1)), -3), .8), (.004, pk(flt(rate(sl[0], .8 * q), ('lp', 2600, 1)), -6), .8), (.03, pk(flt(damp(rate(th[i % 2], .5), .15), ('lp', 1200, 1)), -9), .7), (.05, flt(shards(1.6, 70 + 50 * i, 45, 500, 2600), ('lp', 2400, 1)), .8), (.28, sc, 1), (.15, fade(pk(cr[:int(2 * SR)], -15), .05, 1.2), 1)), 'room', -12, .4), .002, 1.2), 'structure', 'ice', peak=-2, br=80)
@job
def bolt():
    # strike on the hull: light, spark and bang are one, then the cloud answers for seconds. Loose things in the cabin settle
    a = raw('strong_but_dull'); b = raw('strong;_distant'); e = lambda x: x[max(0, int(np.argmax(np.convolve(np.abs(x).mean(1), np.ones(480) / 480, 'same'))) - 1200):]; tub = onsets(raw('Giant_Tub'), 10, .4, length=1., n=2); ro = raw('G43-09', 30, 7) if any('G43-09' in p for p in os.listdir(RAW)) else flt(noise(7, 91, 1.6, 2).astype('f4'), ('lp', 120, 2)); d = 6.5; t = T(d)
    A_, B_ = decor(e(a), 4), decor(e(b), 5); ck = onsets(raw('MECHClik'), 12, .25, length=.12, n=6); tail = nz(flt(ro[:int(d * SR)], ('lp', 170, 2), ('hp', 26, 2)), -20); tail = np.pad(tail, ((0, int(d * SR) - len(tail)), (0, 0))) * (np.minimum(1, t / .15) * np.exp(-t / 1.7) * (1 + .5 * lfo(len(t), 1.8, 7)))[:, None].astype('f4')
    ev = [(0, st(sparks(.5, 92, 700, .05)), 1.6), (0, st(sos(noise(.4, 93), 'band', [250, 9000]) * np.exp(-T(.4) / .022)), .55), (0, sub(1.2, 130, 34, .05, .24), .9), (.002, fade(pk(flt(damp(A_[:int(4.5 * SR)], .75), ('lp', 5000, 1)), -2), .0005, 1.5), .9), (.002, pk(flt(rate(tub[0], .5), ('lp', 1500, 1)), -5), .7), (.16, fade(pk(flt(damp(B_[:int(5.5 * SR)], 1.5) * (1 + .5 * lfo(min(len(B_), int(5.5 * SR)), 1.3, 12))[:, None].astype('f4'), ('lp', 1400, 1)), -7), .02, 2.5), .9), (0, tail, 1.1)] + [(q, pk(flt(ck[i], ('lp', 4000, 1)), -20 - 1.5 * i), 1) for i, q in enumerate((.21, .33, .52, .78))]
    out('bolt_near', fade(np.tanh(1.3 * place(d, *ev)), .0004, 2.6), 'structure', 'bolt', peak=-1.5, br=88)
@job
def storm():
    # Titan's air is four times denser than ours and cold: heavy, dark, slow, with body where thin wind only hisses. The three guy lines hum in it
    W = lambda k, a, d, r_, *f, s=1, ev=.6: nz(flt(even(decor(rate(raw(k, a, d * r_ + .5), r_), s, .9), 2.0, ev), *f), -22)
    a = W('G55-10', 8, 19, .55, ('lp', 700, 1), ('hp', 38, 2), s=7, ev=.4); b = W('G56-18', 10, 19, .6, ('lp', 1500, 1), ('hp', 60, 1), s=8, ev=.4); m = min(len(a), len(b)); n = m; g = (.62 + .38 * lfo(n, .28, 9)); lo = nz(sos(noise(n / SR + .001, 94, 1.5, 2)[:n], 'band', [28, 120]) * np.maximum(.1, 1 + .8 * lfo(n, 2.2, 10))[:, None], -21)
    t = np.arange(n) / SR; ae = sum(q * np.sin(sw(f * (1 + .035 * lfo(n, .28, 9) + .008 * lfo(n, 1.4, 20 + i))) + i) for i, (f, q) in enumerate(((163, 1), (171, .8), (244, .5), (329, .35)))) * np.clip(lfo(n, .28, 9) + .35, 0, 2) ** 1.5; x = (a[:m] * .9 + b[:m] * .8 + lo) * g[:, None] + nz(st(ae), -33); out('gust_loop', loopify(x.astype('f4'), 14, 4), 'air', 'storm', True, lu=-21, br=80)
    src = [('R16-30', 1.5, 2.2, .55), ('R26-05', 6, 2.2, .7), ('R16-42', 8, 2., .42)]; r = R(3); ck = onsets(raw('MECHClik'), 12, .25, length=.12, n=4)
    for i, (k, a_, d, q) in enumerate(src):
        x = raw(k); e = S.fftconvolve(np.abs(x).mean(1), np.ones(SR // 2) / (SR // 2), 'same'); p = int(np.argmax(e[SR:-SR * 3])) + SR // 2; y = flt(rate(x[p:p + int(d * SR)], q), ('lp', 2400, 1), ('hp', 85, 2), ('pk', 310, 5, 1.2)); y = pk(y[:int(2.2 * SR)], -6); t = T(2.2)[:len(y)]
        out(f'mast_creak_{i + 1}', fade(place(2.3, (0, y * (np.sin(np.pi * np.linspace(0, 1, len(y)) ** .7) ** 1.2)[:, None].astype('f4'), 1), (.3, st(np.sin(2 * np.pi * (96 + 11 * i) * T(1.6)) * np.sin(np.pi * T(1.6) / 1.6) ** 2 * (1 + .5 * np.sin(2 * np.pi * 9 * T(1.6)))), .07), (r.uniform(.5, 1.1), pk(flt(ck[i], ('lp', 2600, 1)), -18), 1)), .06, .7), 'air', 'storm', peak=-7, mono=True, br=56)
    # goes over: a line parts, the lattice groans faster and faster (a 5 m mast takes about four seconds in Titan's gravity; the game cuts this off when it lands)
    cl = onsets(raw('R15-07'), 12, .3, length=.8, n=4); tub = onsets(raw('Giant_Tub'), 10, .4, length=1., n=3); pipe = onsets(raw('R16-34'), 10, .3, length=1., n=3); peb = raw('Small_Stones'); d = 4.8; t = T(d); u = np.minimum(1, t / 4.2); f = 62 + 95 * u ** 2.5; tw = T(.5)
    gr_ = np.concatenate([rate(raw('R26-05', 6, 3), .8), rate(raw('R16-30', 1.5, 3), .5)]); gr_ = nz(flt(evenc(gr_, .5, .6), ('lp', 2000, 1), ('hp', 90, 2)), -17); gr_ = np.concatenate([gr_, gr_])[:len(t)] * (.16 + .84 * u ** 1.6)[:, None].astype('f4'); wh = st(sos(noise(d, 95, .8), 'band', [110, 900]) * u ** 4)
    out('mast_fall', fade(np.tanh(1.1 * place(d, (0, st(np.sin(sw(420 * np.exp(-tw / .09) + 95)) * np.exp(-tw / .10)), .7), (0, st(sparks(.1, 96, 300, .02)), .7), (.02, st(modal(.6, ((236, .5, .09), (518, .35, .06), (1210, .2, .03)), 97)), .35), (.06, gr_, 1), (.06, wh, .14), (.1, st(np.sin(sw(f)) * u ** 1.3 * (1 + .4 * np.sin(sw(7 + 9 * u)))), .11))), .0006, .5), 'air', 'storm', peak=-4, mono=True, br=64)
    out('mast_hit', fade(np.tanh(1.1 * place(2.2, (0, sub(.9, 100, 42, .03, .15), .9), (0, pk(flt(rate(tub[0], .6), ('lp', 1400, 1)), -4), .7), (0, pk(flt(damp(rate(pipe[0], .7), .35), ('lp', 3600, 1)), -6), .8), (.02, pk(flt(damp(rate(cl[0], .7), .3), ('lp', 3200, 1)), -9), .8), (.03, fade(pk(flt(peb[:int(.9 * SR)], ('lp', 2600, 1)), -13), .01, .5), 1), (.16, pk(flt(damp(rate(cl[2], .9), .12), ('lp', 3000, 1)), -14), 1), (.31, pk(flt(damp(rate(pipe[1 % len(pipe)], .9), .1), ('lp', 3000, 1)), -18), 1))), .0006, .9), 'air', 'storm', peak=-2, mono=True, br=72)

def main():
    import soundfile as sf; P = OUT + '/sfx.json'
    if os.path.exists(P): META.update({k: v for k, v in json.load(open(P)).items()})
    for k in (sys.argv[1:] or X):
        for n in [n for n in META if META[n]['fn'] == k]: del META[n]
        SRC.clear(); CUR[0] = k; print('##', k, flush=True); X[k]()
        for n in META:
            if META[n]['fn'] == k: META[n]['src'] = sorted(SRC)
    json.dump(META, open(P, 'w'), indent=0)
    if os.environ.get('DRY'): return
    M = json.load(open(ROOT + '/src/audio/manifest.json')); V = {}
    for n, m in META.items():
        if sys.argv[1:] and m['fn'] not in sys.argv[1:]: continue
        x, _ = sf.read(f'{OUT}/{n}.wav', always_2d=True, dtype='float32'); M['sfx'][n] = dict(enc(x, f'{A}/sfx/{n}.webm', m['br'], m['loop']), bus=m['bus'], group=m['group'], gain=m['gain'])
    for n in META:
        b, _, q = n.rpartition('_')
        if q.isdigit(): V.setdefault(b, []).append(n)
    M['variants'].update({k: sorted(v) for k, v in V.items()}); M['variants'] = dict(sorted(M['variants'].items())); M['sfx'] = dict(sorted(M['sfx'].items())); json.dump(M, open(ROOT + '/src/audio/manifest.json', 'w'), indent=1)
    IX = {d['file']: d['url'] for d in json.load(open(BASE + '/raw/index.json'))}; p = ROOT + '/credits/audio.md'; s = open(p).read().split('\n## Kampf, Bauen, Spannung')[0].rstrip() + '\n'; G_ = {}
    for n, m in META.items(): G_.setdefault(m['fn'], []).append(n)
    s += "\n## Kampf, Bauen, Spannung (`tools/audio/action.py`)\n\n| Datei | Quell-URL | Urheber | Lizenz | Änderungen |\n|---|---|---|---|---|\n"
    for ns in G_.values(): us = sorted({IX[q] for q in META[ns[0]]['src']}); s += f"| {', '.join(n + '.webm' for n in ns)} | {'<br>'.join(us) or 'keine: vollständig synthetisiert'} | {'USC Cinematic Arts / Sunset Editorial (Archiv-Upload: Craig Smith); Nicholas A. Judy; eigene Synthese' if us else 'eigene Synthese'} | {'CC0 1.0' if us else 'eigenes Werk'} | {'geschnitten, entbrummt, gefiltert, verlangsamt, mit Synthese geschichtet, zu Loops geschlossen' if us else '-'} |\n"
    open(p, 'w').write(s); print('sfx MB', round(sum(os.path.getsize(f'{A}/sfx/{f}') for f in os.listdir(f'{A}/sfx')) / 1e6, 2))
if __name__ == '__main__': main()
