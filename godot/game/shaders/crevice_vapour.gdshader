shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled;
// Vapour out of the vents of Damascus Sulcus: cards turned to the camera that rise and fray.
// A row per card: the vent · four random numbers.
#include "crevice_spray.gdshaderinc"
#include "ring.gdshaderinc"

varying vec2 vU;
varying vec4 vA;
varying vec3 vR;
varying vec3 vL;

void vertex() {
	vec3 aP = ringRow(INSTANCE_ID, 0).xyz;
	vec4 aS = ringRow(INSTANCE_ID, 1);
	float life = 17. + 9. * aS.y, a = fract(uTime / life + aS.x), up = 28. * a * (.55 + .45 * a) + 2.;
	vec3 p = aP + vec3(sin(aS.z * 40. + a * 5. + aS.x * 9.) * (.5 + 1.6 * a), up, cos(aS.y * 50. + a * 4.) * (.5 + 1.6 * a));
	float R = (.7 + 3.4 * a) * (.7 + .6 * aS.z);
	vec3 w = (MODEL_MATRIX * vec4(p, 1.)).xyz - uScene, z = normalize(-w), x = normalize(cross(INV_VIEW_MATRIX[1].xyz, z)), y = cross(z, x);
	float rot = aS.y * 6.28 + uTime * .03 * (aS.z - .5);
	vec2 c = vec2(VERTEX.x * cos(rot) - VERTEX.y * sin(rot), VERTEX.x * sin(rot) + VERTEX.y * cos(rot));
	w += (x * c.x + y * c.y) * R;
	vU = VERTEX.xy;
	vR = w;
	vL = p;
	vA = vec4(smoothstep(0., .10, a) * sstep(1., .45, a) * smoothstep(1.2, 5., length(w)) / (1. + a * 2.2), aS.x, aS.z, a);
	POSITION = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * w, 1.);
}

void fragment() {
	float r = length(vU);
	if (r > 1.) discard;
	vec2 q = vU * 1.6 + vA.yz * 17.;
	float n = vn2(q * 1.3 + uTime * .05) * .6 + vn2(q * 3.1 - uTime * .07) * .4, d = sstep(1., .15, r + (n - .5) * .9) * n * vA.x;
	if (d < .002) discard;
	float h = uBase - vL.y;
	vec3 V = normalize(vR), k = vL - uCol0;
	vec3 c = vec3(.62, .82, 1.) * (uLum * (.034 * exp(-max(0., h) * .085) + .004)) + uAmbSky * .25;
	c += uLum * uPu * vec3(.34, .78, .72) * .09 / (1. + dot(k, k) * .035);
	for (int i = 0; i < 2; i++) {
		vec3 L, light = lampIrradiance(i, vR, L);
		float g = dot(L, -V);
		c += light * .05 * (.5 + .5 * g * g) * smoothstep(.4, 3., length(vR));
	}
	ALBEDO = c * d;
}
