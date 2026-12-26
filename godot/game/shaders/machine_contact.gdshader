shader_type spatial;
render_mode blend_mul, unshaded, depth_draw_never, fog_disabled, shadows_disabled;
// Wheels, feet and belly of a prospector keep the light of the sky away from the ground (contact in src/entities/schuerfer.ts).
#include "ground_mark.gdshaderinc"
global uniform vec3 uScene;   // where the camera stands in the scene, see globals.gdshaderinc

uniform float uF = 0.;   // 1 = it stands on its feet
varying vec2 vP;

float spot(vec2 p, vec2 middle, vec2 r) {
	vec2 q = (p - middle) / r;
	return exp(-dot(q, q));
}

void vertex() {
	vP = VERTEX.xz;
	vec3 rel = (MODEL_MATRIX * vec4(VERTEX + vec3(0., .01, 0.), 1.)).xyz - uScene;
	POSITION = markPosition(PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * rel, 1.), length(rel), .10, .006);
}

void fragment() {
	vec2 a = vec2(abs(vP.x), vP.y);
	float o = spot(a, vec2(.505, -.58), vec2(.13, .17)) + spot(a, vec2(.505, .03), vec2(.13, .17)) + spot(a, vec2(.505, .62), vec2(.13, .17));
	o = min(o, 1.) * .72;
	o = max(o, uF * .6 * max(spot(a, vec2(.245, -.665), vec2(.12)), spot(a, vec2(.255, .715), vec2(.12))));
	vec2 b = max(abs(vP) - vec2(.36, .62), 0.);
	float s = .42 * exp(-dot(b, b) / .075);
	ALBEDO = vec3((1. - o) * (1. - s));
}
