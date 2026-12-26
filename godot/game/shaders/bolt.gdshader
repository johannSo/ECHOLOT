shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled;
// A close stroke of lightning (src/render/bolt.ts): bands turned towards the camera. CUSTOM0 = direction of the channel and
// side, UV = width, share of the way that is already faded.
#include "globals.gdshaderinc"
uniform float uL;

varying vec2 vQ;

void vertex() {
	vec3 w = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene, s = normalize(cross(CUSTOM0.xyz, normalize(w)));
	float px = length(w) * .0016;
	w += s * CUSTOM0.w * (1.2 * UV.x + px) * 5.;
	vQ = vec2(CUSTOM0.w, UV.x * (1. - UV.y * .55));
	POSITION = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * w, 1.);
}

void fragment() {
	float x = vQ.x * vQ.x, c = exp(-x * 70.), h = exp(-x * 7.) - .0009;
	ALBEDO = (vec3(.92, .95, 1.) * c + vec3(.42, .52, 1.) * h * .07) * uL * vQ.y;
}
