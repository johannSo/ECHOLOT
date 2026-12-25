"""Satz aus einer fertigen Aufnahme in eine andere setzen (gleiche Stimme, gleiche Sitzung): patch.py rohordner de|en ausgabeordner
Danach wie gewohnt mastern: post.py picks.json public/assets/voice[-en] <id>. Zeiten in Sekunden der Rohaufnahme, Zahl allein = Pause."""
import os, sys
import numpy as np, soundfile as sf
#            Stück: (Aufnahme, von, bis)
JUMP_DE = [('bark_struck_s0_0', 1.97, 2.56), .3, ('bark_struck_s0_0', 3.07, 4.8)]; JUMP_EN = [('bark_struck_s0_1', 1.34, 3.52)]
CUT = {'de': {'m3_f2': [('m3_f2_s1_0', 0, 4.06), .62, *JUMP_DE, .5, ('m3_f2_s1_0', 6.8, 9.6)], 'm1_f1': [('m1_f1_s0_2', 0, 9.6), .55, *JUMP_DE]},
       'en': {'m3_f2': [('m3_f2_s1_0', 0, 5.1), .5, *JUMP_EN, .5, ('m3_f2_s1_0', 7.43, 10.88)], 'm1_f1': [('m1_f1_s1_3', 0, 11.66), .55, *JUMP_EN]}}
raw, lang, out = sys.argv[1:4]; os.makedirs(out, exist_ok=True)
def load(n): x, sr = sf.read(f'{raw}/{n}.wav'); return (x if x.ndim == 1 else x[:, 0]), sr
def level(x): e = x[:len(x) // 480 * 480].reshape(-1, 480); p = np.mean(e ** 2, 1); return np.sqrt(np.mean(p[p > p.max() * 1e-3]))  # nur Sprache, Pausen zählen nicht
for i, parts in CUT[lang].items():
    base = level(load(parts[0][0])[0]); y = []
    for p in parts:
        if isinstance(p, float): y.append(np.zeros(int(p * sr))); continue
        x, sr = load(p[0]); k = 1 if p[0] == parts[0][0] else base / level(x); x = x[int(p[1] * sr):int(p[2] * sr)] * k; f = int(.012 * sr); x[:f] *= np.linspace(0, 1, f); x[-4 * f:] *= np.linspace(1, 0, 4 * f); y.append(x)
    y = np.concatenate(y); sf.write(f'{out}/{i}.wav', y / max(1, np.abs(y).max() / .98), sr); print(i, round(len(y) / sr, 2), 's')
