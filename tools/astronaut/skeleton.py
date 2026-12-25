"""Rest skeleton of Mika's suit. Space: metres, Y up, facing -Z, character's right = +X. All bones have identity rest rotation."""
import numpy as np
_A = np.array
def _n(v): v = _A(v, float); return v / np.linalg.norm(v)
ARM_DIR = _n([.52, -.845, -.10]); FORE_DIR = _n([.40, -.86, -.30])
SH = _A([.198, 1.440, .012]); UL, FL = .285, .262
EL = SH + ARM_DIR * UL; WR = EL + FORE_DIR * FL
HIP = _A([.098, .945, .0]); KNEE = _A([.112, .530, -.022]); ANK = _A([.120, .130, .022]); TOE = _A([.124, .040, -.118])
J = {  # name: (parent, position) ; right side is +X
 'root': (None, _A([0, 0, 0.])), 'hips': ('root', _A([0, .985, 0.])), 'spine': ('hips', _A([0, 1.085, .0])),
 'chest': ('spine', _A([0, 1.24, .0])), 'neck': ('chest', _A([0, 1.535, .012])), 'head': ('neck', _A([0, 1.612, .0])),
}
for s, m in (('L', -1), ('R', 1)):
    f = lambda p: _A([p[0] * m, p[1], p[2]])
    J['clavicle_' + s] = ('chest', f([.06, 1.455, .01]))
    J['upperarm_' + s] = ('clavicle_' + s, f(SH)); J['forearm_' + s] = ('upperarm_' + s, f(EL)); J['hand_' + s] = ('forearm_' + s, f(WR))
    J['thigh_' + s] = ('hips', f(HIP)); J['shin_' + s] = ('thigh_' + s, f(KNEE)); J['foot_' + s] = ('shin_' + s, f(ANK)); J['toe_' + s] = ('foot_' + s, f(TOE))
