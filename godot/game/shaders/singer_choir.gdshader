shader_type spatial;
render_mode unshaded, blend_premul_alpha, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled;
// The choir in the deep (Choir in src/entities/dive/singers.ts): far singers that the pulse of the wreck brings out of the
// dark. VERTEX: around or across, part (0 body, ±1 fins), along. Rows: place and turn, then radius of the circle, size, random
// number, direction (core/Creatures/EuropaChoir).
#define STD_LIGHT_ONLY
#include "standard.gdshaderinc"
#include "noise.gdshaderinc"
#include "water.gdshaderinc"
#include "ring.gdshaderinc"
uniform float uT;
uniform float uLit;
const vec3 FILL = vec3(.010, .035, .05);

varying vec3 vP;
varying float vS;
varying float vK;
varying float vD;
varying float vSeed;
varying vec2 vQ;
varying vec3 vN;

vec3 path(vec4 a, vec4 b, float s) {
	float turn = a.w + (uT * .75 * b.w - b.w * s * 14. * b.y) / b.x;
	return vec3(cos(turn) * b.x, 1.3 * sin(turn * 2. + b.z * 9.) + .25 * sin(s * 7. - uT * .55), sin(turn) * b.x);
}
float thick(float s) { return .62 * pow(max(0., sin(3.14159 * pow(clamp(s, 0., 1.), .62))), .7) * (1. - .35 * s) + .02; }

void vertex() {
	vec4 a = ringRow(INSTANCE_ID, 0), b = ringRow(INSTANCE_ID, 1);
	vec3 at = VERTEX;
	float s = at.z, q = thick(s) * b.y;
	vec3 c = path(a, b, s), f = normalize(path(a, b, s - .02) - path(a, b, s + .02)), r = normalize(cross(f, vec3(0., 1., 0.))), u = cross(r, f), p;
	vK = abs(at.y);
	if (vK < .5) {
		vec3 n = r * sin(at.x) * .82 + u * cos(at.x);
		p = c + n * q;
		vN = normalize(n);
		vQ = vec2(at.x, 0.);
	} else {
		float w = 1.05 * b.y * smoothstep(.05, .3, s) * (1. - smoothstep(.55, 1., s)) * at.x, an = .75 * sin(s * 15.5 - uT * .9 - at.x) - .2;
		p = c + r * at.y * (q * .7 + w * cos(an)) + u * w * sin(an);
		vN = normalize(u * cos(an) - r * at.y * sin(an));
		vQ = vec2(at.x, 1.);
	}
	vP = a.xyz + p - wCamera();
	vS = s;
	vD = distance(a.xyz + c, wNereus().xyz);
	vSeed = b.z;
	POSITION = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * vP, 1.);
}

void fragment() {
	float d = length(vP), awake = wNereus().w, aw = sstep(awake, awake - 7., vD) * uLit;
	if (aw <= .001) discard;
	float nv = abs(dot(normalize(vN), -vP / d)), be = crPulse(wBeat() - vD / 58. - vS * .3), lam = .55 + .45 * sin(vS * 210. + vSeed * 40.), a;
	vec3 e;
	if (vK < .5) {
		float core = pow(nv, 2.4) * smoothstep(.02, .1, vS) * (1. - smoothstep(.86, 1., vS));
		e = vec3(.16, .56, .86) * be * (core * lam * 1.7 + .05) + vec3(.55, .10, .05) * core * (.018 + .10 * be) + FILL * (.25 + 1.2 * pow(1. - nv, 2.5));
		a = .10 + .4 * (1. - nv) * (1. - nv);
	} else {
		float ed = smoothstep(.75, 1., vQ.x);
		e = vec3(.12, .46, .70) * be * (.12 * (1. - vQ.x) + .10 * ed) + FILL * (.25 + .9 * ed) * (.6 + .4 * sin(vS * 330.));
		a = .05 + .12 * ed;
	}
	ALBEDO = e * exp(-W_EXT * vec3(1., .5, .42) * d) * aw;
	ALPHA = a * aw * exp(-d * .03);
}
