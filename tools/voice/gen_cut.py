import numpy as np
def cut(w, sr):
    """remove the carrier word: everything up to the first pause >= 0.16 s"""
    h = sr // 100; n = len(w) // h; db = 20 * np.log10(np.sqrt(np.mean(w[:n * h].reshape(n, h) ** 2, 1)) + 1e-6); on = db > db.max() - 38; i = int(np.argmax(on)) + 12; run = 0
    while i < n:
        run = 0 if on[i] else run + 1
        if run >= 16:
            while i < n and not on[i]: i += 1
            return w[max(0, i - 8) * h:]
        i += 1
    return w[:0]
