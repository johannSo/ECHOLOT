"""refine centre / radius / rotation of the polar stereographic USGS I-1920 sheets by maximising the darkness along the predicted graticule lines"""
from common import *
from scipy.optimize import minimize
NOM = WORK+'/nom'; C = json.load(open(WORK+'/circles.json')); json.dump(C, open(WORK+'/circles0.json', 'w')) if not os.path.exists(WORK+'/circles0.json') else None; C = json.load(open(WORK+'/circles0.json')); out = {}
for k, v in C.items():
    f, cx, cy, r = v[:4]; g = cv2.imread(f'{NOM}/{f}-000.jpg', 0); bh = cv2.morphologyEx(g, cv2.MORPH_BLACKHAT, np.ones((9, 9), np.uint8)).astype(F); bh = np.minimum(bh, 70); paper = cv2.blur((g > 225).astype(F), (31, 31)); bh[paper > .7] = 0
    P = [(lt, lo) for lo in range(0, 360, 30) for lt in np.arange(-80, -8, .15)]+[(lt, lo) for lt in (-30, -60) for lo in np.arange(0, 360, .25)]; la, lo = np.array(P).T*D2R; q = np.tan((np.pi/2+la)/2)
    def score(p, B): x = p[0]+p[2]*q*np.sin(lo+p[3]*D2R); y = p[1]-p[2]*q*np.cos(lo+p[3]*D2R); return -nd.map_coordinates(B, [y, x], order=1).mean()
    p = np.array([cx, cy, r, 0.])
    for s in (7, 3.5, 1.5, .8):
        B = cv2.GaussianBlur(bh, (0, 0), s)
        if s == 7: p = min(([p[0]+dx, p[1]+dy, p[2]+dr, 0.] for dx in range(-20, 21, 4) for dy in range(-20, 21, 4) for dr in range(-16, 17, 4)), key=lambda t: score(t, B))
        S = np.array([p]*5, float); S[1, 0] += s*1.5; S[2, 1] += s*1.5; S[3, 2] += s*1.5; S[4, 3] += s*.08; R_ = minimize(score, p, args=(B,), method='Nelder-Mead', options=dict(initial_simplex=S, maxiter=600)); p = R_.x
    print(k, v[1:4], '->', np.round(p, 2), 'score', round(-R_.fun, 2), 'before', round(-score([cx, cy, r, 0], B), 2)); out[k] = [f, *map(float, p)]
json.dump(out, open(WORK+'/circles.json', 'w'))
