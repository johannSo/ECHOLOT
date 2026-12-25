shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, fog_disabled, shadows_disabled, skip_vertex_transform;
// Dust from the boots and gas from the jets: DV and DF of src/entities/footprints.ts. One point per row of the ring; it moves
// here from its start: position and birth, velocity and life, size, random number, opacity, growth, light, 0 dust / 1 gas.
#include "globals.gdshaderinc"
#include "ring.gdshaderinc"

uniform float uT = 0.;
uniform float uGravity = 1.6;
uniform float uDrag = 0.;
uniform vec3 uTop = vec3(0., 1., 0.);   // up at the anchor
uniform vec3 uWind = vec3(0.);
uniform vec3 uGrain = vec3(.12);        // colour of the dust

varying vec4 vC;
varying float vSoft;

void vertex() {
	vec4 a = ringRow(VERTEX_ID, 0), b = ringRow(VERTEX_ID, 1), c = ringRow(VERTEX_ID, 2), d = ringRow(VERTEX_ID, 3);
	float t = uT - a.w;
	vC = vec4(0.);
	vSoft = 0.;
	if (t < 0. || t > b.w) {
		POSITION = vec4(2., 2., -1., 1.);
		POINT_SIZE = 0.;
	} else {
		bool gas = d.y > .5;
		float k = gas ? 6. : uDrag;
		vec3 way;
		if (k > .01) {
			float e = (1. - exp(-k * t)) / k;
			way = b.xyz * e + (gas ? vec3(0.) : uWind * (t - e) - uTop * .10 * t * t);
		} else {
			way = b.xyz * t - uTop * (.5 * uGravity * t * t);
		}
		vec3 rel = (MODEL_MATRIX * vec4(a.xyz + way, 1.)).xyz;
		VERTEX = (VIEW_MATRIX * vec4(rel, 1.)).xyz;
		// Once POSITION is set anywhere, the engine wants it always.
		POSITION = PROJECTION_MATRIX * vec4(VERTEX, 1.);
		float dist = max(.15, length(rel)), size = c.x + c.w * t, px = size * VIEWPORT_SIZE.y * .5 * abs(PROJECTION_MATRIX[1][1]) / dist, q = t / b.w;
		float alpha = c.z * mix(1., pow(c.x / size, 2.), .8);
		alpha *= k > .01 ? smoothstep(0., .08, q) * pow(1. - q, 1.3) : 1. - smoothstep(.9, 1., q);
		alpha *= smoothstep(.12, .5, dist);
		if (px < 1.4) {   // smaller than a pixel: paler instead
			alpha *= px * px / 1.96;
			px = 1.4;
		}
		POINT_SIZE = min(px, 220.);
		vSoft = c.x > .012 ? 1. : 0.;
		float cosine = dot(normalize(rel), uSunDir);
		float phase = .55 + .9 * pow(.5 + .5 * cosine, 5.) + .25 * pow(.5 - .5 * cosine, 3.);
		vec3 E0 = uSunColor * phase * d.x * .5 + uAmbSky + uAmbGround * .5;
		for (int i = 0; i < 2; i++) {
			vec3 L;
			E0 += lampIrradiance(i, rel, L) * .6;
		}
		vC = vec4((gas ? vec3(.8, .86, .92) : uGrain) * E0 / ECHO_PI, alpha);
	}
}

void fragment() {
	vec2 p = POINT_COORD * 2. - 1.;
	float r = dot(p, p), a = vC.a * mix(1., (1. - r) * (1. - r), vSoft);
	if (r > 1. || a < .0015) discard;
	ALBEDO = vC.rgb;
	ALPHA = a;
}
