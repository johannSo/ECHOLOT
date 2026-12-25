"""Objective QC of clips: phoneme CTC (wav2vec2 espeak) vs. espeak-ng phonemes, UTMOS, ECAPA speaker embedding, pitch, pauses, tail noise.
usage: qc.py cache.json file.wav=text ...   (or import QC)"""
import os, sys, json, glob, re
os.environ.setdefault('OMP_WAIT_POLICY', 'passive'); os.environ.setdefault('GOMP_SPINCOUNT', '0')
import numpy as np, torch, soundfile as sf, librosa
torch.set_num_threads(int(os.environ.get('T', '2')))
import espeakng_loader
from phonemizer.backend.espeak.wrapper import EspeakWrapper
EspeakWrapper.set_library(espeakng_loader.get_library_path())
os.environ['ESPEAK_DATA_PATH'] = str(espeakng_loader.get_data_path())
from phonemizer.backend import EspeakBackend
H = '/opt/voice/hf/hub/'
def lev(a, b):
    p = list(range(len(b) + 1))
    for i, x in enumerate(a, 1):
        q = [i]
        for j, y in enumerate(b, 1): q.append(min(p[j] + 1, q[-1] + 1, p[j - 1] + (x != y)))
        p = q
    return p[-1]
MAP = str.maketrans({'ɾ': 'ʁ', 'r': 'ʁ', 'ɹ': 'ʁ', 'ɐ': 'ə', 'ɑ': 'a', 'ː': None, 'ˈ': None, 'ˌ': None, 'ʀ': 'ʁ', 'ɡ': 'g', 'ø': 'ʏ', 'œ': 'ʏ', 'ɜ': 'ə', '̃': None, '̩': None, 'ʔ': None, ' ': None, 'ɫ': 'l', 'ɪ': 'i', 'ʊ': 'u', 'ɛ': 'e', 'ɔ': 'o', 'ʌ': 'a', 'æ': 'e', '͡': None, 'y': 'ʏ'})
def simp(p): return re.sub(r'\([a-z]+\)', '', p).translate(MAP)
class QC:
    def __init__(self, utmos=True):
        from transformers import Wav2Vec2ForCTC, Wav2Vec2Config
        d = glob.glob(H + 'models--facebook--wav2vec2-lv-60-espeak-cv-ft/snapshots/*/')[0]
        self.vocab = {v: k for k, v in json.load(open(d + 'vocab.json')).items()}
        with torch.device('meta'): m = Wav2Vec2ForCTC(Wav2Vec2Config.from_pretrained(d))
        sd = torch.load(d + 'pytorch_model.bin', map_location='cpu', mmap=True, weights_only=True)
        sd = {k.replace('weight_g', 'parametrizations.weight.original0').replace('weight_v', 'parametrizations.weight.original1') if 'pos_conv' in k else k: v for k, v in sd.items()}
        m.load_state_dict(sd, strict=False, assign=True)
        self.w2v = m.eval()
        self.esp = EspeakBackend({'de': 'de', 'en': 'en-gb'}[os.environ.get('VLANG', 'de')], with_stress=False)
        from speechbrain.inference.speaker import EncoderClassifier
        self.spk = EncoderClassifier.from_hparams(glob.glob(H + 'models--speechbrain--spkrec-ecapa-voxceleb/snapshots/*/')[0], savedir='/opt/voice/ecapa', run_opts={'device': 'cpu'})
        self.mos = None
        if utmos:
            import onnxruntime as ort
            o = ort.SessionOptions(); o.intra_op_num_threads = 2; o.enable_cpu_mem_arena = False; o.add_session_config_entry('session.intra_op.allow_spinning', '0')
            self.mos = ort.InferenceSession(glob.glob(H + 'models--OpenVoiceOS*/snapshots/*/*.onnx')[0], o, providers=['CPUExecutionProvider'])
    def ref(self, text): return self.esp.phonemize([text], strip=True)[0]
    @torch.inference_mode()
    def phon(self, y):
        x = torch.tensor((y - y.mean()) / (y.std() + 1e-7))[None].float()
        ids = self.w2v(x).logits[0].argmax(-1).tolist(); out = []; last = None
        for i in ids:
            if i != last and self.vocab[i] not in ('<pad>', '<s>', '</s>', '<unk>', '|'): out.append(self.vocab[i])
            last = i
        return ' '.join(out)
    @torch.inference_mode()
    def emb(self, y): e = self.spk.encode_batch(torch.tensor(y)[None].float())[0, 0].numpy(); return e / np.linalg.norm(e)
    def run(self, path, text, ref_emb=None):
        w, sr = sf.read(path, dtype='float32'); w = w if w.ndim == 1 else w[:, 0]
        y = librosa.resample(w, orig_sr=sr, target_sr=16000)
        db = librosa.amplitude_to_db(librosa.feature.rms(y=y, frame_length=512, hop_length=160)[0], ref=np.max); sp = np.where(db > -36)[0]
        a, b = sp[0], sp[-1]; core = db[a:b + 1] > -36; runs = []; n = 0
        for c in core:
            if c: runs.append(n); n = 0
            else: n += 1
        f0, vo, _ = librosa.pyin(y, fmin=65, fmax=420, sr=16000, frame_length=1024, hop_length=320) if False else self.f0(y)
        p = self.phon(y[max(0, a * 160 - 1600):(b + 1) * 160 + 1600]); g = self.ref(text); s1, s2 = simp(g), simp(p)
        r = dict(dur=len(w) / sr, speech=(b - a) / 100, lead=a / 100, tail=(len(db) - b) / 100, maxpause=max(runs) / 100, cps=len(text) / ((b - a) / 100),
                 f0=float(np.median(f0)), f0lo=float(np.percentile(f0, 5)), f0hi=float(np.percentile(f0, 95)), f0st=float(np.std(12 * np.log2(f0 / np.median(f0)))),
                 floor=float(np.percentile(db, 3)), per=lev(s1, s2) / max(1, len(s1)), phon=p, ref=g)
        if self.mos: r['mos'] = float(self.mos.run(None, {'wave': y[None].astype(np.float32)})[0][0])
        e = self.emb(y); r['emb'] = [round(float(v), 4) for v in e]
        if ref_emb is not None: r['sim'] = float(e @ ref_emb)
        return r
    def f0(self, y):
        import parselmouth
        f = parselmouth.Sound(y.astype(np.float64), 16000).to_pitch_ac(time_step=0.01, pitch_floor=65, pitch_ceiling=420).selected_array['frequency']; f = f[f > 0]
        return (f if len(f) else np.array([1.0])), None, None
if __name__ == '__main__':
    C = json.load(open(sys.argv[1])) if os.path.exists(sys.argv[1]) else {}
    q = QC()
    for it in sys.argv[2:]:
        p, t = it.split('=', 1)
        if p in C: continue
        C[p] = q.run(p, t); json.dump(C, open(sys.argv[1], 'w'))
        r = C[p]; print(os.path.basename(p), *(f'{k}={r[k]:.2f}' for k in ('dur', 'cps', 'maxpause', 'tail', 'f0', 'f0st', 'floor', 'per', 'mos')), flush=True)
