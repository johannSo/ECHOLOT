"""ctypes wrappers for native.c (auto-compiled into the scratch dir)."""
import ctypes, os, subprocess
import numpy as np
from common import WORK
_src = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'native.c'); _so = WORK + '/native.so'
if not os.path.exists(_so) or os.path.getmtime(_so) < os.path.getmtime(_src):
    subprocess.check_call(['gcc', '-Ofast', '-march=native', '-shared', '-fPIC', '-fopenmp', _src, '-o', _so, '-lm'])
os.environ.setdefault('OMP_NUM_THREADS', '3'); os.environ.setdefault('OMP_WAIT_POLICY', 'passive'); os.environ.setdefault('GOMP_SPINCOUNT', '0')
L = ctypes.CDLL(_so)
d = np.ctypeslib.ndpointer(np.float64, flags='C'); f = np.ctypeslib.ndpointer(np.float32, flags='C'); i32 = np.ctypeslib.ndpointer(np.int32, flags='C')
I, Z, D, U = ctypes.c_int, ctypes.c_size_t, ctypes.c_double, ctypes.c_uint
L.cloth.argtypes = [I, I, d, d, d, d, d, d, d, d, I, I, D, D, D, D, D, I, D, d]
L.raster.argtypes = [I, I, I, d, i32, f]; L.bilin.argtypes = [I, I, I, d, Z, d, d, I, d]
L.fbm.argtypes = [Z, d, D, I, D, U, f]; L.worley.argtypes = [Z, d, D, U, f, f, f]
c = lambda a: np.ascontiguousarray(a, dtype=np.float64)

def cloth(P, B, NB, ru, rv, w, lo, hi, steps=200, iters=8, pressure=2e-5, gravity=1e-5, kst=.9, ksh=.25, kb=.3, bspan=3, damp=.9, shear=None):
    nv, nu = P.shape[:2]; P = c(P).copy()
    L.cloth(nu, nv, P, c(B), c(NB), c(ru), c(rv), c(w), c(lo), c(hi), steps, iters, pressure, gravity, kst, ksh, kb, bspan, damp, c(np.zeros((nv, nu)) if shear is None else shear))
    return P

def raster(W, H, uvpx):
    t = np.empty(W * H, np.int32); b = np.empty((W * H, 3), np.float32)
    L.raster(W, H, len(uvpx), c(uvpx), t, b); return t.reshape(H, W), b.reshape(H, W, 3)

def bilin(G, pu, pv, periodic=True):
    G = c(G); nv, nu = G.shape[:2]; ch = 1 if G.ndim == 2 else G.shape[2]; o = np.empty((len(pu), ch))
    L.bilin(nu, nv, ch, G, len(pu), c(pu), c(pv), int(periodic), o); return o[:, 0] if G.ndim == 2 else o

def fbm(p, freq, oct=4, gain=.5, seed=1):
    p = c(p).reshape(-1, 3); o = np.empty(len(p), np.float32); L.fbm(len(p), p, freq, oct, gain, seed, o); return o

def worley(p, freq, seed=1):
    p = c(p).reshape(-1, 3); a = np.empty(len(p), np.float32); b = a.copy(); e = a.copy(); L.worley(len(p), p, freq, seed, a, b, e); return a, b, e
