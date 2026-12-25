"""visual + numeric review sheets: log-frequency spectrogram, short-term loudness, seam click test, mono fold-down.
usage: review.py <out.png> <wav> [wav...]      (6-8 per sheet)"""
import sys, os, json, numpy as np, soundfile as sf, matplotlib; matplotlib.use('Agg'); import matplotlib.pyplot as plt
from scipy import signal as S
def logspec(m, sr, fmax=16000, bins=160, cols=900):
    n = 8192 if len(m) > sr * 3 else 2048; hop = max(64, len(m) // cols); f, t, Z = S.stft(m, sr, nperseg=n, noverlap=n - hop if hop < n else 0, boundary=None, padded=False); P = np.abs(Z) ** 2; e = np.geomspace(30, fmax, bins + 1); out = np.zeros((bins, P.shape[1]))
    for i in range(bins): a, b = np.searchsorted(f, e[i]), np.searchsorted(f, e[i + 1]); out[i] = P[a:max(b, a + 1)].max(0)
    return 10 * np.log10(out + 1e-12), t, e
def seam(x):
    """loop seam: sample step and spectral flux at the wrap versus the distribution inside the file (1 = median, >4 = suspicious)"""
    d = np.abs(np.diff(x, axis=0)).max(1); j = np.abs(x[0] - x[-1]).max(); w = 2048; m = x.mean(1); y = np.concatenate([m[-w * 8:], m[:w * 8]])
    def flux(a, i): A, B = (np.abs(np.fft.rfft(a[k:k + w] * np.hanning(w))) for k in (i - w, i)); return np.abs(B - A).sum() / (A.sum() + B.sum() + 1e-9)
    r = np.random.default_rng(0); ref = [flux(m, i) for i in r.integers(w, len(m) - w, 200)]; hf = S.sosfiltfilt(S.butter(4, 9000, 'hp', fs=48000, output='sos'), y); c = len(hf) // 2; h = np.abs(hf[c - 48:c + 48]).max() / (np.percentile(np.abs(hf), 99) + 1e-9)
    return j / (np.percentile(d, 99) + 1e-9), flux(y, len(y) // 2) / np.percentile(ref, 95), h
if __name__ == '__main__':
    P = sys.argv[2:]; fig, ax = plt.subplots(len(P), 1, figsize=(15, 2.5 * len(P)), squeeze=False)
    for a, p in zip(ax[:, 0], P):
        x, sr = sf.read(p, always_2d=True, dtype='float32'); m = x.mean(1); Z, t, e = logspec(m, sr); mx = Z.max(); a.imshow(Z, origin='lower', aspect='auto', extent=[0, len(m) / sr, 0, len(e) - 1], vmin=mx - 75, vmax=mx, cmap='magma'); k = [50, 100, 200, 400, 800, 1600, 3200, 6400, 12800]; a.set_yticks(np.searchsorted(e, k), k, fontsize=6)
        w = max(1, int((1.2 if len(m) > sr * 20 else .05) * sr)); q = len(m) // w; r = 10 * np.log10((m[:q * w].reshape(q, w) ** 2).mean(1) + 1e-9); b = a.twinx(); b.plot((np.arange(q) + .5) * w / sr, r, 'c', lw=1); b.set_ylim(-70, 0); b.tick_params(labelsize=6)
        s = seam(x) if len(m) > sr * 5 else (0, 0, 0); f = 10 * np.log10(((x[:, 0] + x[:, -1]) ** 2).mean() / 2 / ((x ** 2).sum(1).mean() * (2 if x.shape[1] == 1 else 1)) + 1e-9); a.set_title(f'{os.path.basename(p)}  {len(m) / sr:.2f}s   seam step {s[0]:.2f} flux {s[1]:.2f} hf {s[2]:.2f}   mono fold {f:.1f} dB   dyn {np.percentile(r, 95) - np.percentile(r, 10):.1f} dB', fontsize=8); print(a.get_title())
    plt.tight_layout(); plt.savefig(sys.argv[1], dpi=75)
