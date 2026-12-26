shader_type spatial;
render_mode unshaded, blend_premul_alpha, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled;
// Mist, sparkle and flashes of the sun around bursting ice (MV and MF of src/render/icechunks.ts). In a vacuum particles fly
// straight on, so their places follow from the time. Rows of the ring: start and birth, velocity and life, size at birth
// and at the end, strength, kind (0 mist, 1 sparkle, 2 flash).
#include "globals.gdshaderinc"
#include "noise.gdshaderinc"
#include "sstep.gdshaderinc"
#include "ring.gdshaderinc"
uniform float uT;

varying vec2 vQ;
varying float vK;
varying flat float vD;
varying flat float vR;
varying vec3 vW;

void vertex() {
	vec4 start = ringRow(INSTANCE_ID, 0), motion = ringRow(INSTANCE_ID, 1), look = ringRow(INSTANCE_ID, 2);
	float a = uT - start.w, k = a / motion.w;
	vQ = VERTEX.xy * 2.;
	vD = look.w;
	vR = fract(start.w * 7.13 + look.x * 91.7 + start.x * .37);
	vK = 0.;
	vW = vec3(0.);
	POSITION = vec4(2., 2., -1., 1.);
	if (k >= 0. && k < 1.) {
		vec3 w = (MODEL_MATRIX * vec4(start.xyz + motion.xyz * a, 1.)).xyz - uScene;
		float d = length(w), s = mix(look.x, look.y, vD > .5 ? k : 1. - (1. - k) * (1. - k));
		if (vD > .5) s = max(s, d * .0016);
		if (vD > 1.5) vK = sin(ECHO_PI * k);
		else if (vD > .5) vK = pow(abs(sin(a * (5. + 9. * vR) + vR * 40.)), 14.) * (1. - k);
		else vK = (1. - k) * (1. - k) * sstep(0., .06, k) * sstep(4., 30., d);
		vK *= look.z;
		if (vD > .5) vK *= sstep(4., 18., d);
		vW = w / max(d, 1e-3);
		float t = vR * 6.283 + (vD > .5 ? 0. : a * .25 * (vR - .5)), c = cos(t), z = sin(t);
		vec2 p = mat2(vec2(c, z), vec2(-z, c)) * VERTEX.xy;
		// Turned towards the camera: right and up are the axes of the view.
		POSITION = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * w + vec3(p * s * 2., 0.), 1.);
	}
}

void fragment() {
	float r2 = dot(vQ, vQ);
	if (r2 > 1. || vK <= 0.) discard;
	float c = dot(vW, uSunDir);
	if (vD > .5) {
		ALBEDO = (uSunColor * .95 + uAmbSky * .5) * vK * exp(-r2 * 5.);
		ALPHA = 0.;
	} else {
		float n = vn2(vQ * 2.3 + vR * 31.) * .62 + vn2(vQ * 5.1 + vR * 77.) * .38;
		float a = vK * (exp(-r2 * 3.2) - .0408) * sstep(.22, .75, n + .18 * (1. - r2));
		float g = .72, ph = .075 + .16 * (1. - g * g) / pow(1. + g * g - 2. * g * c, 1.5) * .5;
		ALBEDO = (uSunColor * ph + uAmbSky * .26) * a * vec3(.95, .98, 1.);
		ALPHA = a * .7;
	}
}
