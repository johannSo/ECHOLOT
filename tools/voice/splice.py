"""Long line in segments. Step 1 (venv2): splice.py gen workdir refs.json n   Step 2 (venv): splice.py join workdir refs.json rawdir
Each segment gets n takes; the best one per segment (QC + Whisper) is joined with natural pauses -> rawdir/<id>_s9_0.wav"""
import sys, os, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import soundfile as sf, numpy as np
from ttstext import LINES, RULES
from style import DE
SEG = {'m8_04': (['Privates Protokoll, November 2078.', 'Mika, wenn dir das jemand vorspielt, bin ich wohl nicht mehr da, um rot zu werden.', 'Du hast mich einmal gefragt, ob sich Nereus gelohnt hat.', 'Eine Milliarde Euro, und dann Stille.'], [.62, .7, .45])}
B = {l['id']: l for l in LINES}
def sp(t):
    for a, b in RULES: t = t.replace(a, b)
    return t
mode, W, R = sys.argv[1], sys.argv[2], json.load(open(sys.argv[3])); os.makedirs(W, exist_ok=True)
for i, (S, gaps) in SEG.items():
    assert ' '.join(S) == B[i]['text']; w = B[i]['who']
    if mode == 'gen':
        from vox import VoxMulti; from gen_cut import cut
        n = int(sys.argv[4]); v = VoxMulti()
        for k, t in enumerate(v.gen_many([(f"({DE[w]})" + ('Mika. ' if k in (0, 3) else '') + sp(s), R[w]['ref']) for k, s in enumerate(S)], n=n, seed=77)):
            for j, (x, ok) in enumerate(t):
                x = cut(x, v.sr) if k in (0, 3) else x
                if ok and len(x) > v.sr * .6: sf.write(f'{W}/{i}_{k}_{j}.wav', x, v.sr)
    else:
        import glob; from qc import QC; from pick import names, F0; from asr import wer; from faster_whisper import WhisperModel; import librosa, math
        q = QC(); y, sr = sf.read(R[w]['ref'], dtype='float32'); e = q.emb(librosa.resample(y, orig_sr=sr, target_sr=16000)); M = WhisperModel('large-v3-turbo', device='cpu', compute_type='int8', cpu_threads=3); out = []
        for k, s in enumerate(S):
            C = []
            for p in sorted(glob.glob(f'{W}/{i}_{k}_*.wav')):
                r = q.run(p, sp(s), e); h = ' '.join(x.text.strip() for x in M.transcribe(p, language='de', beam_size=3, condition_on_previous_text=False, without_timestamps=True)[0]); we, er = wer(s, h); nb = names(r, {'text': s})
                c = r['mos'] + 2.6 * r['sim'] - 9 * r['per'] - 14 * we - 3 * len(nb) - .25 * max(0, r['cps'] - 15.5) - .16 * max(0, abs(12 * math.log2(r['f0'] / F0[w])) - 1.5)
                C.append((c, p)); print(os.path.basename(p), round(c, 2), 'wer', round(we, 2), er, nb, *(f'{a}={r[a]:.2f}' for a in ('cps', 'f0', 'per', 'mos', 'sim')), r['phon'].replace(' ', '')[:40], flush=True)
            x, sr = sf.read(max(C)[1]); n = sr // 100; d = 20 * np.log10(np.sqrt(np.mean(x[:len(x) // n * n].reshape(-1, n) ** 2, 1)) + 1e-9); on = np.where(d > d.max() - 38)[0]; x = x[max(0, on[0] - 4) * n:(on[-1] + 9) * n]
            x = x * (.08 / np.sqrt(np.mean(x[np.abs(x) > .01] ** 2))); f = sr // 100; x[:f] *= np.linspace(0, 1, f); x[-4 * f:] *= np.linspace(1, 0, 4 * f); out += [x] + ([np.zeros(int(gaps[k] * sr))] if k < len(gaps) else [])
        sf.write(f'{sys.argv[4]}/{i}_s9_0.wav', np.concatenate(out), sr); print('joined', round(len(np.concatenate(out)) / sr, 1))
