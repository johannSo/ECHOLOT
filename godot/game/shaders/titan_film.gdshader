shader_type spatial;
render_mode skip_vertex_transform, blend_premul_alpha, depth_draw_always, cull_disabled, shadows_disabled, fog_disabled;
// Film drifters of Titan (src/entities/creatures/tit_film.ts): rafts of stacked membranes on liquid methane.
// A row per raft: x, z, size, heading · random number, strength of the sail, curl.
#define CR_F0 .03
#define CR_ROUGHNESS .12
#define CR_DOUBLE
#include "flesh.gdshaderinc"
#include "ring.gdshaderinc"

uniform sampler2D tNormal : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D tDetail : filter_linear_mipmap_anisotropic, repeat_enable;
uniform float uFilmTime = 0.;
uniform vec4 uSwell[3];   // direction, length, height
uniform vec3 uAmps;       // height of the three now
uniform vec3 uSpeed;
uniform vec3 uZenith = vec3(.30, .17, .065);   // sky that is mirrored in the film
uniform vec3 uHorizon = vec3(.52, .31, .12);

varying vec4 vQ;   // way from the middle 0…1, angle, curl, random number
varying vec2 vL;   // m on the unrolled sheet
varying flat mat3 vToView;

float crSea(vec2 p) {
	float h = 0.;
	for (int i = 0; i < 3; i++) {
		float k = 6.28318 / uSwell[i].z;
		h += uAmps[i] * sin(dot(uSwell[i].xy, p) * k - uFilmTime * uSpeed[i] * k);
	}
	return h;
}

float crRim(float t, float s) {
	return 1. + .17 * sin(2. * t + s) + .10 * sin(3. * t + s * 2.3) + .055 * sin(5. * t + s * 4.1) + .030 * sin(9. * t + s * 7.7) + .016 * sin(17. * t + s * 3.3);
}

float crSail(float t, float s) {
	t -= s * 1.7;
	float a = pow(.5 + .5 * cos(t), 5.), b = pow(.5 + .5 * cos(t - 2.3), 8.), c = pow(.5 + .5 * cos(t + 2.), 11.);
	return .36 * max(a, max(b * .8, c * .65));
}

vec3 crFilm(vec2 q, vec4 A, vec4 B, out float curl) {
	float s = B.x, t = q.y, S = crSail(t, s) * B.y, R = .5 * A.z * crRim(t, s);
	float breathe = .86 + .14 * sin(uFilmTime * .09 + t * 2. + s * 5.);
	float roll = .55 * (.05 + .05 * (.5 + .5 * sin(3. * t + s * 9.)) + .03 * sin(7. * t + s)) * B.z;
	float len = mix(roll * 4.4 * breathe, .62 * A.z * .5, S), rad = mix(roll, .20 * A.z, S);
	float a = q.x * R, a0 = R - len, x = min(a, a0), y = 0., w = max(a - a0, 0.) / rad;
	curl = w;
	if (w > 0.) {
		w = min(w, mix(4.6, 1.62 + .2 * sin(uFilmTime * .21 + s * 8.), S));
		float sh = 1. - .10 * w * (1. - S);
		x += rad * sh * sin(w);
		y += rad * (1. - cos(w) * sh);
	}
	// Slack wrinkles near the rim; sails flutter very slowly
	float ed = smoothstep(.45, 1., q.x), th = t + A.w;
	y += ed * .0038 * A.z * (1. + sin(t * 23. + s * 6. + sin(t * 7.) * 2.)) + S * w * .03 * sin(uFilmTime * .6 + t * 9. + s);
	vec2 p = A.xy + vec2(cos(th), sin(th)) * x;
	return vec3(p.x, crSea(p) + y + .012, p.y);
}

void vertex() {
	vec4 A = ringRow(INSTANCE_ID, 0), B = ringRow(INSTANCE_ID, 1);
	float curl, unused, e = .012;
	vec2 q = VERTEX.xy;
	vec3 p = crFilm(q, A, B, curl);
	float er = q.x > .985 ? -e : e;
	vec3 dr = (crFilm(q + vec2(er, 0.), A, B, unused) - p) * sign(er), dt = crFilm(q + vec2(0., e), A, B, unused) - p;
	vec3 n = q.x < .02 ? vec3(0., 1., 0.) : normalize(cross(dt, dr));
	vQ = vec4(q, curl, B.x);
	vL = vec2(cos(q.y), sin(q.y)) * q.x * .5 * A.z * crRim(q.y, B.x);
	vToView = mat3(VIEW_MATRIX);
	NORMAL = vToView * normalize(mat3(MODEL_MATRIX) * n);
	// A hair closer to the eye: a film never dips below the liquid
	VERTEX = vToView * (((MODEL_MATRIX * vec4(p, 1.)).xyz - uScene) * .985);
}

// Reflection of a thin film for three wavelengths
vec3 crInterference(float nm, float cosI, float nFilm, float nBelow) {
	float s2 = (1. - cosI * cosI) / (nFilm * nFilm), ct = sqrt(1. - s2);
	float r1 = (1. - nFilm) / (1. + nFilm), r2 = (nFilm - nBelow) / (nFilm + nBelow);
	vec3 ph = 4. * 3.14159 * nFilm * nm * ct / vec3(612., 540., 462.);
	return vec3(r1 * r1 + r2 * r2) + 2. * r1 * r2 * cos(ph);
}

void crPaint(inout CrSurface s, vec3 view) {
	vec2 w = vL * .04 + vQ.w, d = vL * .6 + .2;
	vec3 a = texture(tNormal, w + .0011 * uFilmTime).rgb, b = texture(tNormal, w * 1.8 - .0017 * uFilmTime + a.b * .10).rgb, f = texture(tNormal, vL * 1.4).rgb;
	float fib = texture(tDetail, d).b, curl = smoothstep(0., 1., vQ.z);
	vec3 wn = vec3(b.x - .5, 0., b.y - .5) * .10 + vec3(f.x - .5, 0., f.y - .5) * .12;
	s.normal = normalize(s.normal + vToView * wn);
	s.nv = max(abs(dot(s.normal, view)), .03);
	// Stacked membranes: thick in the middle, thinning to the rim, flowing in slow sheets
	float nm = 115. + 60. * a.b + 35. * b.b + 25. * (1. - vQ.x) + 15. * curl;
	vec3 R = crInterference(nm, s.nv, 1.43, mix(1.28, 1., step(.05, vQ.z)));
	// Steps of thickness smaller than a pixel wash the colours out
	R = mix(vec3(dot(R, vec3(.333))), R, mix(.60, .95, 1. - smoothstep(.02, .30, length(fwidth(vL)))));
	// Three to five stacks of membranes reflect together; the steps between them show as faint contour lines
	R = 1. - pow(1. - clamp(R, 0., .9), vec3(2.8 + 2.6 * a.b + 1.2 * curl));
	R = mix(R, vec3(1.), pow(1. - s.nv, 5.) * .6);
	vec3 rd = reflect(-view, s.normal) * vToView;
	s.emissive += mix(uHorizon, uZenith, 1. - exp(-3.2 * abs(rd.y))) * R;
	float tau = (.055 + .16 * fib * fib + .07 * a.b) / (.35 + s.nv) * (1. + .9 * curl) + .28 * smoothstep(.985, 1., vQ.x);
	float body = 1. - exp(-tau);
	s.cover = 1. - (1. - body) * (1. - dot(R, vec3(.3, .5, .2)));
	s.colour = mix(vec3(.20, .135, .075), vec3(.34, .24, .14), fib) * (body / max(s.cover, 1e-3));
	s.thin = .4;
	s.volume = .5;
	s.through = vec3(1., .86, .62);
	s.roughness = .14;
	s.ambSpec = 0.;
	s.spec = .8;
}
#include "flesh_body.gdshaderinc"
