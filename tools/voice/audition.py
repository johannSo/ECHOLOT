"""Voice design audition: VoxCPM2 invents reference voices from textual descriptions (no real person involved)."""
import sys, os, time
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import soundfile as sf
from vox import Vox
OUT = sys.argv[1]; N = int(sys.argv[2]); os.makedirs(OUT, exist_ok=True)
D = {
 'falk': ["A 50-year-old German woman, low warm alto voice, slightly husky, dry humour, tired after a long shift, calm, conversational",
          "Eine 48-jährige Frau mit tiefer, warmer, leicht rauer Stimme, ruhig, müde, trockener Humor, spricht natürlich wie im Gespräch"],
 'lot': ["A calm man in his thirties, soft clear baritone, very close to the microphone, intimate, precise, understated wit",
         "Ein ruhiger Mann mit weicher, klarer Baritonstimme, nah am Mikrofon, präzise und gelassen, leise Ironie"],
 'johanna': ["A 35-year-old woman, bright gentle warm voice, speaking quietly and privately into a voice recorder, thoughtful, smiling",
             "Eine 35-jährige Frau mit heller, sanfter, warmer Stimme, spricht leise und privat in ein Aufnahmegerät, nachdenklich, lächelnd"]}
T = {'falk': "Kormoran, hier Darmstadt. Ines Falk am Pult. Schön, deine Werte zu sehen. Dein Puls ist ruhiger als meiner.",
     'lot': "Sauber. Jetzt Schub. Ein wenig genügt, hier oben bremst dich niemand. Den Reiseflug übernehme ich.",
     'johanna': "Ich war heute Morgen beim Ultraschall. Ich habe die Aufnahme noch auf dem Telefon. Zwei Schläge, eine Pause. Es merkt ja keiner."}
v = Vox(); print('loaded', flush=True)
for i in map(int, sys.argv[3].split(',')):
    for who in sys.argv[4].split(','):
        if os.path.exists(f'{OUT}/{who}_{i}_{N-1}.wav'): continue
        a = time.time(); o = v.gen(f'({D[who][i]}){T[who]}', n=N, seed=11 + i)
        for j, (w, ok) in enumerate(o): sf.write(f'{OUT}/{who}_{i}_{j}.wav', w, v.sr)
        print(who, i, round(time.time() - a), [round(len(w) / v.sr, 1) for w, _ in o], [k for _, k in o], flush=True)
