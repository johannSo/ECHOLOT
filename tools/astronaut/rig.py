"""bone list (order = joint index)"""
import numpy as np
from skeleton import J as BODY
from common import WORK
def bones():
    J = {k: (p, np.array(v, float)) for k, (p, v) in BODY.items()}; g = np.load(WORK + '/glove.npz'); jp = dict(zip([str(x) for x in g['jn']], g['jp']))
    for s, m in (('L', -1), ('R', 1)):
        for f in ('thumb', 'index', 'middle', 'ring', 'pinky'):
            for k in (1, 2, 3): J[f'{f}{k}_{s}'] = (f'hand_{s}' if k == 1 else f'{f}{k - 1}_{s}', jp[f'{f}{k}'] * [m, 1, 1])
    h = np.load(WORK + '/head.npz'); J['eye_L'] = ('head', h['eyeL']); J['eye_R'] = ('head', h['eyeR']); J['tether_R'] = ('hips', np.array([.226, 1.041, .035])); return J
