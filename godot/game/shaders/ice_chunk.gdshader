shader_type spatial;
render_mode unshaded, cull_front, fog_disabled, shadows_disabled;
// Pieces of ice in space and their splinters (VERT and FRAG of src/render/icechunks.ts). Every piece is a polyhedron of
// twelve planes that both shaders roll from the same number. VERTEX = ball of radius 1, front faces anticlockwise as in
// three.js (hence cull_front). Rows of the ring: middle and size, orientation, number, cracks, glow (core/Game/IceMeshes).
#include "globals.gdshaderinc"
#include "noise.gdshaderinc"
#include "sstep.gdshaderinc"
#include "ring.gdshaderinc"

const int NP = 12;

varying vec3 vL;
varying vec3 vC;
varying flat vec3 vS;
varying flat vec3 vU;
varying flat vec4 vA;

float h1(float x) { return fract(sin(x * 12.9898) * 43758.5453); }

void planes(float s, out vec4 P[12]) {
	vec3 st = vec3(1.12, .74 + .2 * h1(s + 7.1), .86 + .2 * h1(s + 3.7));
	for (int i = 0; i < NP; i++) {
		float f = float(i), z = clamp(1. - 2. * (f + .5) / float(NP) + (h1(s + f * 3.1) - .5) * .34, -1., 1.);
		float a = f * 2.39996 + h1(s * 1.3 + f * 1.7) * 1.3, r = sqrt(1. - z * z);
		vec3 n = vec3(r * cos(a), z, r * sin(a));
		P[i] = vec4(n, (.66 + .3 * h1(s * 2.1 + f * 5.3)) * length(n * st));
	}
}

vec3 rot(vec4 q, vec3 v) { return v + 2. * cross(q.xyz, cross(q.xyz, v) + q.w * v); }

void vertex() {
	vec4 place = ringRow(INSTANCE_ID, 0), turn = ringRow(INSTANCE_ID, 1), look = ringRow(INSTANCE_ID, 2);
	vec4 P[12];
	planes(look.x, P);
	vec3 u = normalize(VERTEX);
	float t = 1.3;
	for (int i = 0; i < NP; i++) {
		float c = dot(u, P[i].xyz);
		if (c > .05) t = min(t, P[i].w / c);
	}
	vL = u * t;
	vec3 w = (MODEL_MATRIX * vec4(place.xyz + rot(turn, vL) * place.w, 1.)).xyz - uScene;
	vec4 back = vec4(-turn.xyz, turn.w);
	vC = rot(back, -((MODEL_MATRIX * vec4(place.xyz, 1.)).xyz - uScene)) / place.w;
	vS = rot(back, uSunDir);
	vU = rot(back, uUp);
	vA = look;
	POSITION = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * w, 1.);
}

// Way in the ice from p in direction d to the next plane
float way(vec4 P[12], vec3 p, vec3 d) {
	float t = 3.;
	for (int i = 0; i < NP; i++) {
		float c = dot(d, P[i].xyz);
		if (c > 1e-3) t = min(t, max(0., P[i].w - dot(p, P[i].xyz)) / c);
	}
	return t;
}

// Cells of fracture: distance to the next edge, random direction of the cell
float cells(vec3 p, out vec3 id) {
	vec3 i = floor(p), f = p - i, bg = vec3(0.), br = vec3(0.);
	float d = 9.;
	for (int z = -1; z <= 1; z++) for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) {
		vec3 o = vec3(float(x), float(y), float(z)), c = i + o, r = o + .12 + .76 * vec3(h13(c), h13(c + 17.3), h13(c + 41.7)) - f;
		float q = dot(r, r);
		if (q < d) {
			d = q;
			br = r;
			bg = c;
		}
	}
	float e = 9.;
	for (int z = -1; z <= 1; z++) for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) {
		vec3 o = vec3(float(x), float(y), float(z)), c = i + o, r = o + .12 + .76 * vec3(h13(c), h13(c + 17.3), h13(c + 41.7)) - f, k = r - br;
		float q = dot(k, k);
		if (q > 1e-4) e = min(e, dot(.5 * (r + br), k / sqrt(q)));
	}
	id = vec3(h13(bg + 3.), h13(bg + 61.), h13(bg + 97.)) - .5;
	return e;
}

void fragment() {
	vec4 P[12];
	planes(vA.x, P);
	vec3 u = normalize(vL), n = u, m = u;
	float a = 9., b = 9.;
	for (int i = 0; i < NP; i++) {
		float c = dot(u, P[i].xyz);
		if (c > .05) {
			float r = P[i].w / c;
			if (r < a) {
				b = a;
				m = n;
				a = r;
				n = P[i].xyz;
			} else if (r < b) {
				b = r;
				m = P[i].xyz;
			}
		}
	}
	float px = length(fwidth(vL)), fine = 1. - sstep(.03, .22, px), e = (b - a) / a, bev = 1. - sstep(.0, .05 + px * .5, e);
	vec3 q = vL * 3.1 + vA.x * 17.;
	n = normalize(mix(n, normalize(n + m), bev * .9));
	// Frost and clear ice
	float f1 = vn3(q), f2 = vn3(q * 3.7 + 4.), g0 = vn3(q * 2.9 + 31.) - .5;
	float frost = sstep(.22, .62, f1 * .55 + f2 * .45 + bev * .25 + (h1(vA.x * 3.3) - .5) * .3);
	vec3 id = vec3(0.);
	float ce = 1.;
	if (px < .3) ce = cells(vL * vec3(2.5, 1.7, 2.1) + vA.x * 5. + (f1 - .5) * .7 + g0 * .16, id);
	float seam = (1. - sstep(.0, .03 + px, ce)) * fine * sstep(.42, .66, f1);
	vec3 g = vec3(vn3(q * 2.3 + vec3(.2, 0., 0.)), vn3(q * 2.3 + vec3(9., .2, 0.)), vn3(q * 2.3 + vec3(0., 19., .2))) - .5;
	n = normalize(n + g * (.10 + .30 * frost) * fine + id * .42 * (1. - sstep(.1, .3, px)));
	vec3 V = normalize(vC - vL), Rd = refract(-V, n, .763), S = vS;
	float th = way(P, vL, Rd), nl = max(dot(n, S), 0.), nv = max(dot(n, V), 0.);
	// Light through the ice: one scattering half way, and the way of the sun up to there; red is swallowed first.
	vec3 mid = vL + Rd * th * .45;
	float sp = way(P, mid, S);
	vec3 sig = vec3(1.68, 1.24, 1.08), T = exp(-sig * (sp + th * .45) * .95);
	float fw = pow(max(dot(-V, S), 0.), 3.);
	vec3 inner = T * (.10 + .52 * fw) * (1. - exp(-th * 1.7));
	float open = vA.y, wd = (.008 + .030 * open) * (.35 + 1.5 * f2) + px * .6, on = sstep(f1 * .8, f1 * .8 + .12, open);
	float line = (1. - sstep(wd * .3, wd, ce)) * on, halo = exp(-ce * 13.) * on;
	float gr = vn3(q * 13.) - .5;
	vec3 alb = mix(vec3(.24, .40, .53), vec3(.70, .82, .91), frost) * (1. + gr * .22 * fine) + seam * .10 + line * .1;
	// The shaded side stays dark: in front of the white moon it alone makes the outline.
	vec3 amb = mix(uAmbGround, uAmbSky, .5 + .5 * dot(n, vU)) * .4;
	vec3 col = alb / ECHO_PI * (uSunColor * nl * (1. - .35 * (1. - frost)) + amb) + uSunColor * inner * (1. - .5 * frost) * (1. + seam * .6) + amb * .05 * exp(-sig * th * .5);
	vec3 H = normalize(V + S);
	float F = .02 + .98 * pow(1. - nv, 5.), ro = mix(900., 46., frost);
	col += uSunColor * nl * (ro + 8.) / 25.13 * pow(max(dot(n, H), 0.), ro) * (.02 + .98 * pow(1. - max(dot(V, H), 0.), 5.)) * mix(1.2, .8, frost) + F * amb * .32;
	// Cold rim: grazing light in the thin ice of the edge
	col += uSunColor * vec3(.42, .78, 1.) * pow(1. - nv, 3.) * (.05 + .13 * sstep(-.35, .6, dot(n, S)));
	// The beam heats the cracks: light comes out of them, and shines through thin ice.
	float gl = vA.z * (.25 + .75 * open);
	col += uRefLum * gl * (vec3(.62, .92, 1.) * line * 8. + vec3(.16, .46, .62) * (halo * 2.6 + exp(-th * 1.6) * (.4 + f1)));
	ALBEDO = col;
}
