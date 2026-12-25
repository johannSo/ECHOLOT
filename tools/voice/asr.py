"""Whisper (faster-whisper large-v3-turbo int8) round-trip check. usage: asr.py out.json id=file ...  -> normalised WER per clip.
Whisper gets no hint about the expected text. Normalisation: digits->words, units, punctuation, compound joins, spelling variants of proper names."""
import sys, os, json, re
os.environ.setdefault('OMP_WAIT_POLICY', 'passive')
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from num2words import num2words
from ttstext import LINES, LANG
TXT = {l['id']: l['text'] for l in LINES}
def num(m):
    s = m.group(0); return ' ' + num2words(int(s), lang='de', to='year' if len(s) == 4 and s[:2] in ('19',) else 'cardinal') + ' '
ALIAS = [(r'\buhranus\b', 'uranus'), (r'\bdädalus|daidalos|dedalus\b', 'daedalus'), (r'\benzeladus|enceladus|encelados|enzelados\b', 'enceladus'), (r'\b[kc]and(o|e)r (k|c|ch)(asma|assma)\b', 'candor chasma'),
         (r'\bwalles\b', 'valles'), (r'\b(k|c)on+amara\b', 'conamara'), (r'\bligeia mare|ligaia mare|ligeja mare|ligaya mare|lygeia mare\b', 'ligeia mare'), (r'\bsägen|seigen|sehgen|säigen|sagan|seegen\b', 'sagan'),
         (r'\bnereos|nereus|nehreus|nehreuss|nerois|neroys|nerius|nerios|neroius|neréus|näreus|nereuss\b', 'nereus'), (r'\bcormoran\b', 'kormoran'), (r'\bmica|micha|miko|mieka\b', 'mika'), (r'\b(callisto|kalisto|calisto)\b', 'kallisto'), (r'\bponor|falck\b', 'falk'), (r'\barnd\b', 'arndt')]
ALIAS_EN = [(r'\b(dedalus|dadalus|daidalos|daedelus)\b', 'daedalus'), (r'\b(cormoran|cormorant|kormorant)\b', 'kormoran'), (r'\b(mica|micah|meeka|mieka|meika)\b', 'mika'), (r'\bnarius(?=s\b)', 'nereus'), (r'\b(narius|nerius|nerios|nereos|nereuss|nereuses|nerioos)\b', 'nereus'), (r'\b(ligia|lygeia|legia|ligea|lijia|lijiya|ligeia) (mare|maray|mari|marae|mareh)\b', 'ligeia mare'), (r'\b(connamara|connemara|konamara)\b', 'conamara'), (r'\bkandor\b', 'candor'),
            (r'\b(candor|kandor) (chasm|kasma|casma)\b', 'candor chasma'), (r'\bvallis marineris|valles marinaris\b', 'valles marineris'), (r'\b(falck|fulk|falke)\b', 'falk'), (r'\b(arndt|arnt|ahrndt|arnd)\b', 'arndt'), (r'\b(innes|enos|eenes|inez|enis)\b', 'ines'), (r'\b(iho|eo)\b', 'io')]
SPELL = [(r'\bkilometers?\b', 'kilometre'), (r'\bkilometres\b', 'kilometre'), (r'\bmeters?\b', 'metre'), (r'\bmetres\b', 'metre'), (r'sulfur', 'sulphur'), (r'\bvapor\b', 'vapour'), (r'\bhumor\b', 'humour'), (r'\bcolleages\b', 'colleagues'), (r'equalizing', 'equalising'), (r'\bpercent\b', 'per cent'), (r'\banymore\b', 'any more'), (r'\ball right\b', 'alright'), (r'\bok\b', 'okay'), (r'\bgray\b', 'grey'), (r'\btraveled\b', 'travelled'), (r'\boutward\b', 'outwards'), (r'\btoward\b', 'towards'), (r'\bbars\b', 'bar'), (r'\band\b', '')]
def normalise_en(t):
    t = t.lower().replace('’', "'").replace('°c', ' degrees').replace('°', ' degrees').replace('%', ' per cent').replace('€', ' euros ').replace('&', ' and '); t = re.sub(r'(\d),(\d{3})', r'\1\2', t)
    t = re.sub(r'\bkm/h\b', 'kilometres an hour', t); t = re.sub(r'\bkm\b', 'kilometre', t); t = re.sub(r'(\d) ?m\b', r'\1 metre', t); t = re.sub(r'\b1\.5\b', 'one a half', t); t = re.sub(r'(^|\s)[-−](?=\d)', ' minus ', t)
    t = re.sub(r'\b(\d+)(st|nd|rd|th)\b', lambda m: num2words(int(m[1]), lang='en', to='ordinal'), t); t = re.sub(r'\b(19|20)(\d\d)\b', lambda m: num2words(int(m[1])) + ' ' + num2words(int(m[2])) if m[2] != '00' else num2words(int(m[0])), t); t = re.sub(r'\d+', lambda m: ' ' + num2words(int(m[0])) + ' ', t)
    t = re.sub(r'\btwo thousand (and )?(eighty|forty-nine|fifty-four|seventy-eight)\b', r'twenty \2', t); t = re.sub(r"[^a-z' ]+", ' ', t)
    for a, b in SPELL + ALIAS_EN: t = re.sub(a, b, t)
    t = re.sub(r'\ba (?=hundred|thousand|billion|million)', 'one ', t); return t.replace("'", '').split()
def normalise(t):
    if LANG == 'en': return normalise_en(t)
    t = t.lower().replace('ß', 'ss').replace('°c', ' grad').replace('°', ' grad').replace('%', ' prozent').replace('€', ' euro')
    t = re.sub(r'(\d)[.](\d{3})', r'\1\2', t); t = re.sub(r'\bkm/h\b', 'kilometer pro stunde', t); t = re.sub(r'\bm/s\b', 'meter pro sekunde', t); t = re.sub(r'\bkm\b', 'kilometer', t); t = re.sub(r'(\d) ?m\b', r'\1 meter', t); t = re.sub(r'(\d) ?g\b', r'\1 gramm', t)
    t = re.sub(r'(\d+)[:.](\d\d) uhr', r'\1 uhr \2', t); t = re.sub(r'(\d+):(\d\d)\b', r'\1 uhr \2', t); t = re.sub(r'-(?=\d)', ' minus ', t); t = re.sub(r'\b(\d+)\. (?=mai|märz|woche)', lambda m: num2words(int(m[1]), lang='de', to='ordinal') + ('r ' if False else ' '), t)
    t = re.sub(r'\b1,5\b', 'eineinhalb', t); t = re.sub(r'\d+', num, t).replace('ß', 'ss'); t = re.sub(r'[^a-zäöü ]+', ' ', t)
    for a, b in ALIAS: t = re.sub(a, b, t)
    t = re.sub(r'\bein(?=hundert|tausend)', '', t); t = re.sub(r'(zwölft|erst|vierundzwanzigst)e[rn]?\b', r'\1e', t)
    t = re.sub(r'\beins\b', 'ein', t)
    return t.split()
def wer(ref, hyp):
    """word errors with free compound joins: align words, allowing k ref words == m hyp words when their concatenation matches"""
    R, H = normalise(ref), normalise(hyp); n, m = len(R), len(H); INF = 1e9
    D = [[INF] * (m + 1) for _ in range(n + 1)]; D[0][0] = 0; B = {}
    for i in range(n + 1):
        for j in range(m + 1):
            if D[i][j] >= INF: continue
            def rel(a, b, c, t):
                if D[i][j] + c < D[a][b]: D[a][b] = D[i][j] + c; B[a, b] = (i, j, t)
            if i < n: rel(i + 1, j, 1, ('-', R[i], ''))
            if j < m: rel(i, j + 1, 1, ('+', '', H[j]))
            if i < n and j < m: rel(i + 1, j + 1, R[i] != H[j], ('s', R[i], H[j]) if R[i] != H[j] else None)
            for a in range(1, 5):
                for b in range(1, 5):
                    if a + b > 2 and i + a <= n and j + b <= m and ''.join(R[i:i + a]) == ''.join(H[j:j + b]): rel(i + a, j + b, 0, None)
    p, e = (n, m), []
    while p in B: i, j, t = B[p]; p = (i, j); e += [t] if t else []
    return D[n][m] / max(1, n), e[::-1]
if __name__ == '__main__':
    from faster_whisper import WhisperModel
    f = sys.argv[1]; C = json.load(open(f)) if os.path.exists(f) else {}
    todo = [a.split('=', 1) for a in sys.argv[2:]] if len(sys.argv) > 2 and '=' in sys.argv[2] else [(i, f'{sys.argv[2]}/{i}.webm') for i in TXT if os.path.exists(f'{sys.argv[2]}/{i}.webm')]
    M = WhisperModel('large-v3-turbo', device='cpu', compute_type='int8', cpu_threads=int(os.environ.get('T', '2')), download_root=None)
    for i, p in todo:
        key = f'{p}:{int(os.path.getmtime(p))}'
        if key in C: continue
        s, inf = M.transcribe(p, language=LANG, beam_size=3, condition_on_previous_text=False, without_timestamps=True); h = ' '.join(x.text.strip() for x in s)
        w, e = wer(TXT[i.split('@')[0]], h); C[key] = {'id': i, 'hyp': h, 'wer': w, 'err': e}; json.dump(C, open(f, 'w'), ensure_ascii=False, indent=0); print(i, round(w, 3), e if e else '', '|', h if e else '', flush=True)
