shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, fog_disabled, shadows_disabled;
// Ice crystals and droplets near the camera, streaks along the speed against it (src/render/flurry.ts). A box around the
// camera that wraps around: the place of the node does not matter. VERTEX = random place 0…1, UV.x = end of the line.
#include "sstep.gdshaderinc"
uniform vec3 uOff;
uniform vec3 uVel;
uniform vec3 uCol = vec3(1.);
uniform float uB = 64.;
uniform float uK;
uniform float uMin;

varying float vA;

void vertex() {
	vec3 p = (fract(VERTEX - uOff) - .5) * uB;
	float d = length(p), sz = .35 + .65 * fract(VERTEX.x * 91.7 + VERTEX.y * 37.3), len = length(uVel);
	p -= uVel * UV.x;
	vA = uK * sz * sstep(uB * .5, uB * .22, d) * sstep(uMin, uMin + 3., d) * (1. - UV.x * .7) * min(1., 6. / d) / (1. + len * .9);
	POSITION = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * p, 1.);
}

void fragment() { ALBEDO = uCol * vA; }
