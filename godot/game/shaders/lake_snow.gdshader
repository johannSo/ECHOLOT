shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, fog_disabled, shadows_disabled;
// Marine snow (Snow in src/entities/dive/snow.ts): a box around the camera that repeats, and sparks that light up when touched.
// UV: size in m, a random number. The place of the node does not matter.
#include "speck.gdshaderinc"
uniform vec3 uOff;
uniform vec4 uHole;     // middle of the capsule and the radius around it that stays free
uniform float uBox = 9.;
uniform float uPx = 500.;
uniform float uK = 1.;
uniform float uStir;

varying vec3 vC;
varying float vSoft;

void vertex() {
	vec3 q = VERTEX + vec3(sin(uTime * .21 + UV.y * 40.), sin(uTime * .17 + UV.y * 70.), cos(uTime * .19 + UV.y * 55.)) * .12;
	vec3 p = mod(q - uOff + uBox * .5, uBox) - uBox * .5, e = mat3(VIEW_MATRIX) * p;
	float dh = length(p - uHole.xyz), px = uPx * UV.x / max(-e.z, .05), dr = clamp(px, 2.4, 26.);
	POSITION = PROJECTION_MATRIX * vec4(e, 1.);
	POINT_SIZE = dr;
	vSoft = clamp(px / 9., 0., 1.);
	vC = vec3(0.);
	if (dh < uHole.w || e.z > 0.) POSITION = vec4(2., 2., -1., 1.);
	else {
		float edge = sstep(uBox * .5, uBox * .36, max(max(abs(p.x), abs(p.y)), abs(p.z))), cov = min(1., (px * px) / (dr * dr));
		vec3 s = speck(p) * .16 * uK * cov * edge;
		s *= mix(1., .35, smoothstep(8., 26., px));
		s /= 1. + s * 1.6;   // very close flakes: large pale discs
		float fl = step(.965, UV.y) * uStir * sstep(3.6, 1.6, dh) * pow(max(0., sin(uTime * 5. + UV.y * 900.)), 6.);
		vC = s + vec3(.12, .75, .9) * fl * 1.6 * cov;
	}
}

void fragment() {
	float r = length(POINT_COORD - .5) * 2.;
	ALBEDO = vC * mix(sstep(1., 0., r), sstep(1., .6, r) * (.55 + .45 * smoothstep(.2, .95, r)), vSoft);
}
