shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, fog_disabled, shadows_disabled;
// Crystals of ice in the vapour of Damascus Sulcus and above it: fine points that catch the lamp and the light of the fountain.
// CUSTOM0: three random numbers.
#include "crevice_spray.gdshaderinc"
varying vec3 vC;

void vertex() {
	vec3 aS = CUSTOM0.xyz;
	float life = 9. + 8. * aS.y, a = fract(uTime / life + aS.x), w = .4 + 2.2 * a;
	vec3 p = VERTEX;
	p.y += 46. * a * (.4 + .6 * a);
	p.x += sin(aS.z * 60. + uTime * .35 + a * 6.) * w;
	p.z += cos(aS.x * 70. + uTime * .31 + a * 5.) * w;
	vec3 v = (MODEL_MATRIX * vec4(p, 1.)).xyz - uScene;
	float d = length(v), tw = pow(.5 + .5 * sin(uTime * (3. + 5. * aS.z) + aS.x * 90.), 6.), sz = .006 + .010 * aS.z * aS.z;
	float pixels = VIEWPORT_SIZE.y * .5 * abs(PROJECTION_MATRIX[1][1]), px = max(sz * pixels / d, 1.1);
	vec3 c = vec3(.75, .88, 1.) * uLum * (.10 + .05 * step(uBase, p.y)), k = p - uCol0;
	for (int i = 0; i < 2; i++) {
		vec3 L;
		c += lampIrradiance(i, v, L) * .28;
	}
	c += uLum * uPu * vec3(.4, .8, .62) * .35 / (1. + dot(k, k) * .05);
	float cov = min(1., sz * pixels / d / px);
	vC = c * (.25 + 3. * tw) * cov * cov * smoothstep(0., .05, a) * sstep(1., .7, a) * smoothstep(.35, 1.4, d);
	POSITION = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * v, 1.);
	POINT_SIZE = min(px, 14.);
}

void fragment() {
	ALBEDO = vC * sstep(1., .2, length(POINT_COORD - .5) * 2.);
}
