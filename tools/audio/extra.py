"""Second pass for the game's sound director: adaptive music layers (danger / awe / life), creature voices for the heartbeat
instrument, womb, receiver bed and a few machine sounds. Renders, encodes and merges itself into manifest.json + credits/audio.md.
Layers use only D, A, E, G, so they fit over every piece of the score. Run after encode.py:  python extra.py [names...]"""
import sys, os, json, re
from concurrent.futures import ThreadPoolExecutor
import build_sfx as B
from build_sfx import *
from engine import conv_circ, limit, lows_mono, lufs, truepeak, write
from encode import enc, ROOT, A
OUT = os.environ.get('MSFX_OUT', BASE + '/extra'); os.makedirs(OUT, exist_ok=True); B.OUT = OUT; B.META = META = {}; LAY = {}; X = {}
BAR = 2.4
def job(f): X[f.__name__] = f; return f
def addc(y, x, t, g=1.):
    """circular add: everything wraps, every loop is seamless by construction"""
    x = x if x.ndim == 2 else st(x); i = (int(round(t * SR)) + np.arange(len(x))) % len(y); np.add.at(y, i, (x * g).astype('f4'))
def layer(name, y, lu, br=64):
    y = lows_mono(fftfilt_circ(y.astype('f4'), eq(('hp', 28, 2))), 110, 1.); y = limit((y * db(lu - lufs(y))).astype('f4'), -3., loop=True); write(f'{OUT}/layer_{name}.wav', y)
    LAY[name] = dict(bars=round(len(y) / SR / BAR), br=br); print(f'layer_{name:16s} {len(y) / SR:6.2f}s lufs {lufs(y):6.1f} tp {truepeak(y):5.1f}', flush=True)
def bowed(src, n, notes, seed, win=.4, mix=.94): x = tuned(stretch(perc(src), n, win, seed), [midi(q) for q in notes.split()], q=110, mix=mix); return evenc(x) / rms(x)

@job
def danger():
    """a racing heart: the lub-dub figure at double speed on skin and wood, over a breathing tam-tam on D/A"""
    n = int(8 * BAR * SR); y = np.zeros((n, 2), 'f4'); r = R(11)
    def timp(f, a): t = T(1.5); return st(sum(g * np.sin(2 * np.pi * f * q * (1 + .012 * np.exp(-t / .03)) * t + q) * np.exp(-t / d) for q, g, d in ((1, 1, .34), (1.504, .5, .26), (1.99, .3, .2), (2.44, .15, .13), (2.98, .08, .1))) * np.minimum(1, t / .003) * a)
    bd = pk(flt(perc('bassdrum_hit_pp1.wav')[:int(1.2 * SR)], ('lp', 420, 1)), -3); wood = pk(flt(perc('bassdrum_hit_mp1.wav')[:int(.3 * SR)], ('hp', 180, 2), ('lp', 1400, 1)), -9)
    for b in range(8):
        for k, (t0, g) in enumerate(((0, 1), (.4, .55), (1.2, .8), (1.6, .45))):
            v = g * r.uniform(.88, 1.06) * (1 if b % 4 != 3 else 1.12); t = b * BAR + t0 + r.normal(0, .005); f = hz(midi('D2' if k % 2 == 0 else 'A1')); addc(y, timp(f, .32), t, v); addc(y, bd, t, .5 * v); addc(y, fade(wood, .0005, .08), t + .004, .35 * v)
    y = y + conv_circ(y, ir('hall')) * db(-13); t = np.arange(n) / n * 2 * np.pi
    low = bowed('40tamtam.bow.aif', n, 'D2 A2 D3 A3', 3) * .05; trem = .55 + .45 * np.sin(t * 8 * 14) ** 2      # sul ponticello feel: 14 strokes a bar
    hi = bowed('20crash.bow.aif', n, 'A4 D5 E5 A5', 5, .3) * .014 * trem[:, None]; sw = (.35 + .65 * (.5 - .5 * np.cos(t * 2)) ** 1.5)[:, None]
    y += (low * (.7 + .3 * np.cos(t * 4))[:, None] + conv_circ((hi * sw).astype('f4'), ir('hall')) * .6 + hi * sw * .5).astype('f4'); layer('danger', y, -23, 72)
@job
def awe():
    """open fifths of the field voices, bowed metal far above; no third, so it stays neutral over major and minor"""
    n = int(8 * BAR * SR); y = np.zeros((n, 2), 'f4'); t = np.arange(n) / n * 2 * np.pi
    for i, (b, q, d, g) in enumerate(((0, 'D3', 5, .8), (0, 'A3', 4.5, .7), (1, 'D4', 4, .7), (2, 'A4', 3.5, .5), (4, 'D3', 5, .8), (4, 'A3', 4.5, .75), (5, 'E4', 3, .5), (6, 'A4', 3, .45), (6.5, 'D5', 2.5, .25))): addc(y, field_note(midi(q), d * BAR, 300 + i, bright=.35, beatrate=.5, att=2.6, rel=3.4), b * BAR, g)
    hi = bowed('21ride.bow.aif', n, 'D5 A5 E6 A6', 9, .5) * .02 * (.5 - .5 * np.cos(t * 2 + .6))[:, None]; lo = bowed('40tamtam.bow.aif', n, 'D2 A2', 8, .6) * .03 * (.6 - .4 * np.cos(t))[:, None]
    y = y * .5 + conv_circ(y, ir('vast')) * .75 + conv_circ(hi.astype('f4'), ir('vast')) + hi * .3 + lo; layer('awe', y, -25)
@job
def life():
    """closeness: fragments of the plumb line, sung by something that has all the time in the world"""
    n = int(12 * BAR * SR); y = np.zeros((n, 2), 'f4')
    for i, (b, t0, q, d, g, gl) in enumerate(((0, 0, 'A4', 1.5, .8, 'G4'), (0, 1.6, 'G4', 2.4, .55, None), (2, 0, 'E4', 1.4, .7, 'G4'), (2, 1.6, 'A3', 4.2, .8, 'E4'), (5, .4, 'D5', 2.8, .4, None), (6, 0, 'A4', 3.4, .5, 'D5'), (7, 1.6, 'E5', 2., .28, None), (8, 0, 'G4', 1.4, .6, 'A4'), (8, 1.6, 'D4', 3.8, .7, 'G4'), (10, 0, 'A3', 3.6, .7, None), (10, 1.6, 'E5', 2.4, .22, 'D5'))): addc(y, field_note(midi(q), d, 700 + i, bright=.6, beatrate=.8 + .1 * (i % 3), att=.55, rel=2.6, glide=midi(gl) if gl else None, pulses=.18), b * BAR + t0, g)
    y = y * .45 + conv_circ(y, ir('ice')) * .55; layer('life', y, -27)

@job
def voices():
    """what each world adds to the beat"""
    e5 = lambda s, g: field_note(midi('E5'), .05, s, bright=.3, beatrate=.5, att=.02, rel=.28) * g + st(modal(.33, ((hz(midi('E5')) * 2, .05, .06), (hz(midi('E5')) * 5.4, .02, .02)), s, .0004) * g)
    out('pulse_fourth', fade(verb(place(.7, (0, e5(1, 1), .8), (.14, e5(2, 1), .5)), 'ice', -9, 1.4), .002, .9), 'signal', 'signal', peak=-13, mono=True)
    ch = sum(field_note(midi(q), 1.0, 820 + i, bright=.4, beatrate=.7, att=.7, rel=1.2) * g for i, (q, g) in enumerate((('D4', 1), ('A4', .8), ('E5', .25)))); out('pulse_choir', fade(verb(ch, 'ice', -7, 1.6), .05, 1.4), 'signal', 'signal', peak=-12)
    d = 1.7; n = int(d * SR); u = np.linspace(0, 1, n); s = rate(raw('R28-07', 3, 4), .32)[:n]; s = nz(flt(even(s, .3, .9), ('lp', 520, 1), ('hp', 45, 2), ('pk', 100, 6, 1.6), ('pk', 215, 5, 1.8)), -20); m = np.sin(2 * np.pi * np.cumsum(55 * (1 + .1 * (1 - u))) / SR); br = (s + st(np.tanh(2 * m) * .07)) * (np.sin(np.pi * u ** .42) ** 1.6)[:, None].astype('f4')
    out('pulse_breath', fade(verb(br, 'dark', -12, .8), .03, .7), 'signal', 'signal', peak=-9, mono=True)
    sg = place(1.3, (0, field_note(midi('A3'), .16, 840, bright=.7, beatrate=2, att=.05, rel=.4, glide=midi('G3'), pulses=.5), 1), (.4, field_note(midi('E3'), .14, 841, bright=.6, beatrate=1.6, att=.05, rel=.5, glide=midi('A3'), pulses=.5), .75)); out('pulse_sing', fade(verb(flt(sg, ('lp', 2200, 1)), 'dark', -10, 1.4), .01, 1.), 'signal', 'signal', peak=-11, mono=True)
    # womb: heard through tissue - two soft beats, blood rushing after each, no treble; harmonics keep it audible on small speakers
    n = int(4 * BAR * SR); y = np.zeros((n, 2), 'f4'); t = np.arange(n) / SR; ph = t % BAR; rush = np.exp(-((ph - .2) / .13) ** 2) + .55 * np.exp(-((ph - .62) / .16) ** 2) + .07; w = fftfilt_circ(noise(n / SR, 850, .8, 2).astype('f4')[:n], eq(('hp', 70, 2), ('lp', 340, 2), ('pk', 210, 5, 1.2)))
    for b in range(4): addc(y, beat('lub', b), b * BAR, 1.); addc(y, beat('dub', b), b * BAR + .4, .8)
    y = fftfilt_circ(y, eq(('lp', 300, 2), ('pk', 150, 4, 1))); y = y / rms(y) * .1 + w / rms(w) * .045 * rush[:, None]; y = y + conv_circ(y.astype('f4'), ir('dark')) * db(-20); out('womb_loop', y.astype('f4'), 'signal', 'signal', True, lu=-22, mono=True, br=48)
    # receiver bed: synchrotron hiss, drifting, with the crackle of short bursts
    n = int(12 * SR); r = R(860); b = fftfilt_circ(noise(12, 861, .5, 2).astype('f4'), eq(('hp', 240, 3), ('lp', 3100, 2), ('pk', 900, 3, .7))) * (1 + .4 * lfo(n, .5, 862) + .25 * lfo(n, 2.5, 863))[:, None]; b /= rms(b)
    for i in range(70): t0 = r.uniform(0, 12); L = int(r.uniform(.004, .05) * SR); f = r.uniform(700, 2400); tt = np.arange(L) / SR; addc(b, st(np.sin(2 * np.pi * (f * tt - f * 1.8 * tt ** 2)) * np.hanning(L)), t0, r.uniform(.6, 3))
    out('rx_loop', b.astype('f4'), 'signal', 'signal', True, lu=-32, mono=True, br=48)
@job
def machines():
    def tv(x, fc):   # time varying lowpass, 24 cross-faded bands
        n = len(x); fs = np.geomspace(max(60, fc.min()), fc.max(), 24); p = np.interp(np.log(fc), np.log(fs), np.arange(24)); y = np.zeros_like(x)
        for i, f in enumerate(fs):
            w = np.clip(1 - np.abs(p - i), 0, 1)
            if w.max() > 0: y += flt(x, ('lp', f, 2)) * w[:, None].astype('f4')
        return y
    ck = onsets(raw('MECHClik'), 10, .25, length=.25, n=5); v = nz(decor(stretch(raw('ventilation'), int(9 * SR), 1.2, 5), 7), -22); t = np.arange(len(v)) / SR
    up = 1 / (1 + np.exp(-(t - 3.2) / .75)); f = 60 + 340 * up; hum = st(np.sin(2 * np.pi * np.cumsum(f) / SR) + .3 * np.sin(4 * np.pi * np.cumsum(f) / SR)); y = tv(v, 160 + 4200 * up) * (.1 + .9 * up)[:, None] + nz(hum, -40) * (up * (1 - .6 * up))[:, None]
    ev = [(0, y.astype('f4'), 1)] + [(q, pk(flt(ck[i % len(ck)], ('lp', 3500, 1)), -12), g) for i, (q, g) in enumerate(((.12, 1), (.7, .7), (.86, .5), (1.9, .8), (2.35, .45), (3.6, .6)))] + [(.12, st(modal(.5, ((74, .6, .07), (131, .3, .05), (212, .2, .03)), 3, .002)), .35)]
    out('spool_up', fade(place(9, *ev), .002, 3.), 'cabin', 'ship', peak=-9, br=64)
    dn = np.exp(-t / 1.1); f = 60 + 340 * dn; hum = st(np.sin(2 * np.pi * np.cumsum(f) / SR)); y = tv(v, 160 + 3600 * dn) * (dn ** .8)[:, None] + nz(hum, -42) * dn[:, None]; out('spool_down', fade(place(5.5, (0, y.astype('f4'), 1), (0, pk(flt(ck[1], ('lp', 2600, 1)), -12), .9), (.31, pk(flt(ck[2], ('lp', 2600, 1)), -14), .6)), .002, 2.), 'cabin', 'ship', peak=-10, br=64)
    p = raw('Maintenance_Free', 2, 12); out('pump_loop', loopify(nz(flt(even(decor(rate(p, .72), 6), .6, .8), ('lp', 480, 1), ('hp', 55, 2)), -26), 10, 1.5), 'cabin', 'ship', True, lu=-36, mono=True, br=48)
    tub = onsets(raw('Giant_Tub'), 10, .4, length=1., n=3); th = onsets(raw('Metal_Thump'), 10, .3, length=.8, n=2); bd = perc('bassdrum_hit_f.wav'); tt = T(1.6); lo = st(np.sin(2 * np.pi * np.cumsum(32 + 70 * np.exp(-tt / .05)) / SR) * np.exp(-tt / .3)); deb = flt(raw('Falling_rock', 1, 3), ('lp', 1400, 1)); cr = flt(rate(raw('R16-30', 1.5, 3), .5), ('lp', 900, 1), ('hp', 70, 2))
    out('impact_hull', fade(verb(place(4., (0, pk(flt(bd, ('lp', 700, 1)), -2), 1), (0, lo, .8), (.006, pk(flt(rate(tub[0], .5), ('lp', 1600, 1)), -3), .8), (.09, pk(flt(rate(tub[1 % len(tub)], .42), ('lp', 900, 1)), -5), .6), (.17, pk(flt(damp(rate(th[0], .5), .2), ('lp', 1200, 1)), -6), .6), (.2, fade(pk(cr[:int(3 * SR)], -11), .05, 1.6), 1), (.12, fade(pk(deb, -13), .02, 1.8), 1)), 'room', -11, .5), .0008, 1.6), 'structure', 'ship', peak=-1.5, br=80)
    tt = T(.5); f = hz(midi('D6')); pg = st((np.sin(2 * np.pi * f * tt) + .12 * np.sin(4 * np.pi * f * tt)) * np.minimum(1, tt / .004) * np.exp(-tt / .055)); eco = flt(pg, ('lp', 1100, 1)); out('sonar_ping', fade(verb(place(2.6, (0, pg, .7), (1.05, eco, .12), (1.38, eco, .06)), 'dark', -8, 3.), .001, 2.4), 'water', 'dive', peak=-15)

def main():
    for k in (sys.argv[1:] or X): SRC.clear(); CUR[0] = 'extra'; print('##', k, flush=True); X[k](); n0 = len(META); [m.setdefault('src', sorted(SRC)) for m in META.values() if 'src' not in m]
    M = json.load(open(ROOT + '/src/audio/manifest.json')); M.setdefault('layers', {}); st_ = {}
    jobs = [(f'{OUT}/layer_{n}.wav', f'{A}/music/layer_{n}.webm', d['br'], True, 'L', n) for n, d in LAY.items()] + [(f'{OUT}/{n}.wav', f'{A}/sfx/{n}.webm', m['br'], m['loop'], 'S', n) for n, m in META.items()]
    def run(j): x, _ = sf.read(j[0], always_2d=True, dtype='float32'); return j[4], j[5], enc(x, j[1], j[2], j[3])
    import soundfile as sf
    with ThreadPoolExecutor(2) as ex:
        for kind, n, c in ex.map(run, jobs):
            if kind == 'L': M['layers'][n] = dict(c, bars=LAY[n]['bars'])
            else: M['sfx'][n] = dict(c, bus=META[n]['bus'], group=META[n]['group'], gain=META[n]['gain'])
    M['sfx'] = dict(sorted(M['sfx'].items())); json.dump(M, open(ROOT + '/src/audio/manifest.json', 'w'), indent=1)
    if META:   # credits
        IX = {d['file']: d['url'] for d in json.load(open(BASE + '/raw/index.json'))}; p = ROOT + '/credits/audio.md'; s = open(p).read().split('\n## Ergänzungen')[0].rstrip() + '\n'; us = sorted({IX[q] for m in META.values() for q in m['src']})
        s += "\n## Ergänzungen (`tools/audio/extra.py`)\n\n| Datei | Quell-URL | Urheber | Lizenz | Änderungen |\n|---|---|---|---|---|\n| layer_danger.webm, layer_awe.webm, layer_life.webm | https://theremin.music.uiowa.edu/MIS.html, https://github.com/sgossner/VCSL, https://github.com/sgossner/VSCO-2-CE | eigene Komposition und Synthese; gestrichene Becken/Tamtam, Bassdrum aus diesen Sammlungen | CC0 1.0; Iowa: frei verwendbar | gedehnt, gestimmt, gemischt |\n"
        s += f"| {', '.join(n + '.webm' for n in sorted(META))} | {'<br>'.join(us)} | USC Cinematic Arts / Sunset Editorial (Archiv-Upload: Craig Smith); Nicholas A. Judy; eigene Synthese | CC0 1.0 | geschnitten, gefiltert, verlangsamt, mit Synthese geschichtet; pulse_*, womb_loop, rx_loop, sonar_ping überwiegend oder ganz synthetisch |\n"; open(p, 'w').write(s)
    print('total MB', round(sum(os.path.getsize(f'{A}/{d}/{f}') for d in ('music', 'sfx') for f in os.listdir(f'{A}/{d}')) / 1e6, 2))
if __name__ == '__main__': main()
