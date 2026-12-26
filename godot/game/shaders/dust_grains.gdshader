shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, fog_disabled, shadows_disabled;
// GV and GF of src/render/ring.ts: every grain flies a parabola that begins when the front passes below it. All of it follows
// from the time. CUSTOM0: four random numbers of the grain; UV.x: what throws it, 0 the rolling ring, 1 to 4 a blow.
#include "dust_ring.gdshaderinc"
uniform float uSince = -1.;        // seconds since the ring began
uniform vec4 uBlows = vec4(-1.);   // and since the four blows (DustRing.Time - Blows, which stays exact)
uniform float uGrav = 1.6;
uniform float uAir;       // 1: air carries fine dust
uniform float uV = 9.;    // speed of the front
varying vec4 vC;
varying float vS;

void vertex() {
	vec4 q = CUSTOM0;
	vec3 z = fract(vec3(q.x * 91.7 + q.y * 13.1, q.z * 57.3 + q.w * 7.7, q.y * 43.9 + q.w * 29.3));
	float r0, t, vr, ap, sz = .004 + .016 * z.x * z.x, al = .85;
	vC = vec4(0.);
	vS = 0.;
	POSITION = vec4(2., 2., -1., 1.);
	POINT_SIZE = 0.;
	if (UV.x < .5) {
		r0 = .25 + 9.75 * sqrt(q.y);
		t = uSince - r0 / uV;
		vr = .6 + 3.6 * q.z * q.z;
		ap = .03 + .17 * q.w;
	} else {
		bool hull = UV.x > 3.5;
		r0 = hull ? .5 + .7 * q.y : .10 + .16 * q.y;
		t = uBlows[int(UV.x + .5) - 1];
		vr = hull ? .3 + .9 * q.z : .35 + 1.9 * q.z;
		ap = (.04 + .30 * q.w * q.w) * (hull ? .5 : UV.x > 2.5 ? 1.25 : .8);
	}
	float vz = sqrt(2. * uGrav * ap), life = 2. * vz / uGrav;
	bool haze = uAir > 0. && z.z < .22;
	if (haze) {
		life = 1.1 + 1.3 * z.y;
		sz = .05 + .07 * z.x;
		al = .10;
	}
	if (t >= 0. && t <= life) {
		float k = t / life, r, h;
		if (haze) {
			float e = (1. - exp(-3.5 * t)) / 3.5;
			r = r0 + vr * e;
			h = .03 + min(ap, .14) * (1. - exp(-5. * t)) * (1. - .6 * k);
			sz *= 1. + 2.2 * t;
			al *= smoothstep(0., .12, k) * (1. - k) * (1. - k);
		} else {
			r = r0 + vr * t * (uAir > 0. ? 1. - .25 * k : 1.);
			h = vz * t - .5 * uGrav * t * t;
			al *= 1. - smoothstep(.88, 1., k);
		}
		float a = q.x + (z.y - .5) * .02;
		vec3 w = (MODEL_MATRIX * vec4(cos(a * 6.28318531) * r, ground(a, r) + h, -sin(a * 6.28318531) * r, 1.)).xyz - uScene;
		float d = max(.15, length(w)), px = sz * VIEWPORT_SIZE.y * .5 * abs(PROJECTION_MATRIX[1][1]) / d;
		if (px < 1.5) {   // smaller than a pixel: paler instead
			al *= px * px / 2.25;
			px = 1.5;
		}
		POINT_SIZE = min(px, 160.);
		vS = haze ? 1. : 0.;
		vC = vec4(dustLight(w), al * (haze ? smoothstep(.6, 2.2, d) : smoothstep(.12, .5, d)));
		POSITION = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * w, 1.);
	}
}

void fragment() {
	vec2 p = POINT_COORD * 2. - 1.;
	float r = dot(p, p), a = vC.a * mix(1., (1. - r) * (1. - r), vS);
	if (r > 1. || a < .002) discard;
	ALBEDO = vC.rgb;
	ALPHA = a;
}
