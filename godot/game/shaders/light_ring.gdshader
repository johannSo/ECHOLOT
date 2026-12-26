shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled;
// A circle of light on the ice (V and F of src/story/crew/ringe.ts). UV = distance from the line -1…1, angle around the circle.
#include "globals.gdshaderinc"
uniform vec3 uC = vec3(1.);
uniform float uL = 0.;   // light
uniform float uW = 0.;   // how many stand in it, 0…1
uniform float uT = 0.;   // s

varying vec2 vK;

void vertex() {
	vec3 rel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
	vK = UV;
	POSITION = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * rel, 1.);
	// Instead of polygonOffset: pulled towards the camera, so that it lies in front of the ground as the terrain draws it (depth is near / z).
	float d = length(rel);
	POSITION.z *= d / (d - min(d * .5, .03 + .006 * d));
}

void fragment() {
	float x = vK.x * vK.x, line = exp(-x * 160.), halo = exp(-x * 9.) - .0001234;
	float run = .75 + .25 * sin(vK.y * 3. - uT * .8);
	vec3 c = uC * (line * (.7 + uW) * run + halo * (.05 + .16 * uW)) + vec3(1.) * line * uW * .35;
	ALBEDO = c * uL;
}
