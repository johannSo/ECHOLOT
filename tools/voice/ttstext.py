"""Spoken-form text for the TTS engine. src/story/lines.json stays untouched; only respellings / digits here."""
import json, os, re
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
LINES = json.load(open(os.path.join(ROOT, 'src/story/lines.json'), encoding='utf8'))
LANG = os.environ.get('VLANG', 'de')  # VLANG=en: englische Fassung (Feld "en")
if LANG == 'en': LINES = [{**l, 'text': l['en']} for l in LINES if 'enVoice' not in l]  # enVoice: das Spiel nimmt eine vorhandene Aufnahme
RULES = [('2080', 'zweitausendachtzig'), ('2049', 'zweitausendneunundvierzig'), ('2054', 'zweitausendvierundfünfzig'),
         ('2078', 'zweitausendachtundsiebzig'), ('1976', 'neunzehnhundertsechsundsiebzig'),
         ('Daedalus', 'Dädalus'), ('Enceladus', 'Enzeladus'), ('Candor Chasma', 'Kandor Kasma'), ('Valles Marineris', 'Walles Marineris'),
         ('Conamara Chaos', 'Konamara Chaos'), ('Ligeia Mare', 'Ligaia Mare'), ('Sagan ', 'Sehgen '), ('Io. ', 'Iho. '), ('Nereus', 'Nehreuß'), ('Uranus', 'Uhranus'), ('Schleuse', 'Schläuse'), ('Titan.', 'Titaan.'), ('Titan,', 'Titaan,')]
OVERRIDE = {'m1_02': 'Krater Dehdalus, dreiundneunzig Kilometer breit. Die Station liegt auf dem Kraterboden. Ich markiere sie dir.',
            'm9_02': 'Trieton umkreist ihn falsch herum. Ein Eingefangener, von noch weiter draußen. Minus zweihundertfünfunddreißig Grad, und trotzdem brechen Geysire durch das Eis.',
            'bark_ganymede': 'Ganümeed. Größer als Merkur, mit eigenem Magnetfeld. Wäre er allein unterwegs, hieße er Planet.',
            'm4_01': 'Yupiter. Ich nenne dir gern Zahlen, aber sieh lieber aus dem Fenster.'}  # id -> full replacement text, filled after phoneme/ASR checks
# Lines whose very first consonant got swallowed: speak a carrier word first, cut it off at the following pause (gen.py)
CARRIER = {i: 'Mika. ' for i in 'm9_b1 bark_fast m2_04 m1_01 m1_02 m2_03 m5_03 m5_05 m9_02 m9_03 m8_04 bark_eva bark_hatch bark_arrive bark_ganymede m0_c3 m10_c1 m8_c1 m5_08_c'.split()}
# English: respellings for names the engine tends to read the German way; numbers as words
EN_RULES = [('2080', 'twenty eighty'), ('2049', 'twenty forty-nine'), ('2054', 'twenty fifty-four'), ('2078', 'twenty seventy-eight'), ('1976', 'nineteen seventy-six')]
EN_OVERRIDE = {}
EN_CARRIER = {}
if LANG == 'en': RULES, OVERRIDE, CARRIER = EN_RULES, EN_OVERRIDE, EN_CARRIER
def spoken(l):
    t = OVERRIDE.get(l['id'], l['text'])
    for a, b in RULES: t = t.replace(a, b)
    return t
if __name__ == '__main__':
    for l in LINES:
        if spoken(l) != l['text']: print(l['id'], spoken(l))
    print(sum(len(l['text']) for l in LINES), 'chars', {w: sum(len(l['text']) for l in LINES if l['who'] == w) for w in ('lot', 'falk', 'johanna')})
