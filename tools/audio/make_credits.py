"""writes credits/audio.md from the actual build metadata"""
import os, re, json, inspect; from encode import BASE, ROOT, A, RN; import music, samplelib, synth
IX = {d['file']: d['url'] for d in json.load(open(BASE + '/raw/index.json'))}; SF = json.load(open(BASE + '/sfx/sfx.json'))
LIB = dict(vsco=('VSCO 2 Community Edition', 'https://github.com/sgossner/VSCO-2-CE', 'Versilian Studios / Sam Gossner u. a.', 'CC0 1.0'), vcsl=('Versilian Community Sample Library', 'https://github.com/sgossner/VCSL', 'Versilian Studios und Beitragende', 'CC0 1.0'), iowa=('University of Iowa Electronic Music Studios, Musical Instrument Samples', 'https://theremin.music.uiowa.edu/MIS.html', 'Lawrence Fritts, University of Iowa', 'frei verwendbar "for any projects, without restrictions" (Angabe der Projektseite)'))
def au(u): return ('Nicholas A. Judy (Designer\'s Choice UCS Collection)' if 'Designers-Choice' in u else 'USC Cinematic Arts / Sunset Editorial, Archiv-Upload: Craig Smith')
NAMES = {k: v[0].split('/')[0] for k, v in samplelib.SETS.items()}; NAMES['cello'] = 'iowa'
def deps(f, seen=None):
    seen = set() if seen is None else seen; src = inspect.getsource(f); libs = {NAMES[q] for q in re.findall(r"'(\w+)'", src) if q in NAMES}
    if re.search(r'tamtam|crash\.bow|gong\.bow|ride\.bow|chinese', src): libs.add('iowa')
    if re.search(r"perc\(|susCymb|Timp|BDrum|bassdrum|beat\(", src): libs.add('vsco'); libs.add('vcsl')
    for m, mod in ((q, md) for md in (music, synth) for q in set(re.findall(r'\b(\w+)\(', src))):
        g = getattr(mod, m, None)
        if inspect.isfunction(g) and g.__module__ in ('music', 'synth') and g not in seen: seen.add(g); libs |= deps(g, seen)
    if re.search(r'\bSTR\b|strings\(', src): libs.add('vsco')
    return libs
L = ['# Audio: Quellen und Lizenzen', '', 'Komposition, Arrangement, Klangsynthese und Mischung: eigens für ECHOLOT erstellt (`tools/audio/`). Keine Datei enthält fremde Musik.', '', '## Verwendete Klangbibliotheken', '', '| Bibliothek | Quelle | Urheber | Lizenz |', '|---|---|---|---|']
L += [f'| {a} | {b} | {c} | {d} |' for a, b, c, d in LIB.values()]
L += ['| USC "Red Library", "Gold Tape", Sunset Editorial | https://archive.org/details/Red_Library_Footsteps_1 (und Einzeldateien unten) | USC Cinematic Arts / Sunset Editorial, Archiv-Upload: Craig Smith | CC0 1.0 |', "| Designer's Choice UCS Collection | https://archive.org/details/Designers-Choice-Collection-Ice (und Einzeldateien unten) | Nicholas A. Judy | CC0 1.0 |", '', '## Musik (`public/assets/audio/music/`)', '', '| Datei | Quell-URL | Urheber | Lizenz | Änderungen |', '|---|---|---|---|---|']
for n, d in music.TR.items():
    ls = sorted(deps(d['f'])); fs = ', '.join(f"{RN(n if s == 'base' else n + '_' + s)}.webm" for s in d['stems'])
    L.append(f"| {fs} | {', '.join(LIB[q][1] for q in ls) or '-'} | eigene Komposition; Einzeltöne: {', '.join(LIB[q][0] for q in ls)} | Einzeltöne: {', '.join(sorted({LIB[q][3].split(' (')[0] for q in ls}))} | Einzeltöne gestimmt, neu gespielt, gemischt, mit Synthese ergänzt |")
L += ['', '## Geräusche (`public/assets/audio/sfx/`)', '', 'Dateien einer Zeile entstehen gemeinsam aus den genannten Aufnahmen; einzelne Varianten nutzen nur einen Teil davon.', '', '| Datei | Quell-URL | Urheber | Lizenz | Änderungen |', '|---|---|---|---|---|']; G = {}
for n, m in SF.items(): G.setdefault(m['fn'], []).append(n)
for g, ns in G.items():
    src = SF[ns[0]].get('src', []); us = [IX[s] for s in src]
    L.append(f"| {', '.join(x + '.webm' for x in ns)} | {'<br>'.join(us) or 'keine: vollständig synthetisiert'} | {'; '.join(sorted({au(u) for u in us})) or 'eigene Synthese'} | {'CC0 1.0' if us else 'eigenes Werk'} | {'geschnitten, entbrummt, gefiltert (Übertragung durch Rumpf, Anzug, Luft oder Wasser), tiefer gestimmt, mit Synthese geschichtet, zu Loops geschlossen' if us else '-'} |")
L += ['', 'Zusätzlich verwenden Kreaturen und Aufsetzgeräusche einzelne Schlagwerktöne aus VSCO 2 CE, VCSL und der Iowa-Sammlung (Bassdrum, Becken, Tamtam).', '']
open(ROOT + '/credits/audio.md', 'w').write('\n'.join(L)); print(len(L), 'lines')
