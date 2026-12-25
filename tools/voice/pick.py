"""Choose the best take per line from the QC metrics, confirm with Whisper; fall back to the next best take when a word is wrong.
usage: pick.py rawdir picks.json [maxtries]   (resumable: rawdir/asr.json caches transcriptions)"""
import sys, os, json, re, math
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ttstext import LINES, LANG
from asr import wer
F0 = {'lot': 101, 'falk': 168, 'johanna': 213}
# Whisper silently repairs mispronounced names, so check them on the phoneme transcript: name -> regex of WRONG phones
WRONG = {'Titan': 't[hʰ]?aɪt', 'Jupiter': 'dʒ|ʒuː', 'Triton': 't[rɾʁ]aɪ[tf]', 'Sagan': 'zaɪɡ|saɪɡ', 'Uranus': 'juː?r', 'Miranda': 'mɜr', 'Daedalus': 'daɪd', 'Privates': 'p[rɾ]aɪv'}
RIGHT = {'Nereus': 'n[eɛ]ː?r[oɔø]ː?[ɪiyʏɨeø]', 'Sagan': '[sz][eɛ]ː?ɪ?ɡ', 'Triton': '[rɾ]+iː?t', 'Ganymed': 'm[eɛi]ː?t'}
if LANG == 'en': WRONG, RIGHT = {'Jupiter': 'juːp', 'Europa': 'ɔ[yɪø]', 'Titan': 'tiːt'}, {}  # German reading of names shared by both languages
LO, HI = (12.3, 16.3) if LANG == 'de' else (12.0, 17.5)
def names(r, l):
    p = r['phon'].replace(' ', '')
    return [n for n, x in WRONG.items() if n in l['text'] and re.search(x, p)] + [n for n, x in RIGHT.items() if n in l['text'] and not re.search(x, p)]
def score(r, l):
    p = max(0, LO - r['cps']) * .22 + max(0, r['cps'] - HI) * .22
    if len(l['text']) < 45: p *= .5
    st = abs(12 * math.log2(r['f0'] / F0[l['who']]))
    return r['mos'] + 2.6 * r['sim'] - 9 * r['per'] - p - .16 * max(0, st - 2) - .8 * max(0, r['maxpause'] - 1.3) - (.6 if r['tail'] < .035 else 0) - .5 * max(0, 1.9 - r['f0st']) - max(0, r['floor'] + 52) * .1 - 1.5 * bool(names(r, l))
if __name__ == '__main__':
    RAW, OUT = sys.argv[1], sys.argv[2]; TRY = int(sys.argv[3]) if len(sys.argv) > 3 else 4
    Q = json.load(open(RAW + '/qc.json')); Q = {b: r for b, r in Q.items() if os.path.exists(f'{RAW}/{b}') and r.get('mt') == int(os.path.getmtime(f'{RAW}/{b}'))}; AF = RAW + '/asr.json'; A = json.load(open(AF)) if os.path.exists(AF) else {}
    M = None; P = {}; bad = []; tot = []
    for l in LINES:
        T = sorted([(score(r, l), b) for b, r in Q.items() if re.match(re.escape(l['id']) + r'_s\d+_\d+\.wav$', b)], reverse=True)
        if not T: continue
        best = None
        for s, b in T[:TRY]:
            if A.get(b, {}).get('mt') != Q[b]['mt']:
                if M is None:
                    os.environ.setdefault('OMP_WAIT_POLICY', 'passive'); from faster_whisper import WhisperModel; M = WhisperModel('large-v3-turbo', device='cpu', compute_type='int8', cpu_threads=int(os.environ.get('T', '2')))
                sg, _ = M.transcribe(f'{RAW}/{b}', language=LANG, beam_size=3, condition_on_previous_text=False, without_timestamps=True); A[b] = {'mt': Q[b]['mt'], 'hyp': ' '.join(x.text.strip() for x in sg)}; json.dump(A, open(AF, 'w'), ensure_ascii=False, indent=0)
            w, e = wer(l['text'], A[b]['hyp'])
            c = 14 * w + (3 if names(Q[b], l) else 0) - s  # a mis-heard homophone must not beat a clearly better acted take
            if best is None or c < best[4]: best = (w, b, e, s, c)
            if w == 0 and not names(Q[b], l): break
            print('  ', b, round(w, 3), e, flush=True)
        P[l['id']] = os.path.join(RAW, best[1]); tot.append(best[0]); r = Q[best[1]]
        if best[0] > 0: bad.append(l['id'])
        nb = names(r, l); print(l['id'], best[1], 'NAME:' + ','.join(nb) if nb else '', f"score={best[3]:.2f} wer={best[0]:.3f}", best[2] or '', *(f'{k}={r[k]:.2f}' for k in ('cps', 'maxpause', 'f0', 'per', 'mos', 'sim')), flush=True)
    json.dump(P, open(OUT, 'w'), indent=0); print('lines', len(P), 'mean WER', np.mean(tot), 'nonzero', bad)
