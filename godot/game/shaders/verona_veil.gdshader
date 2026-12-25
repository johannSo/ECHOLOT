shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled;
// Fine veils of dust between the grains that fall from Verona Rupes. A row per veil: start · random numbers, source · speed.
#include "verona_fall.gdshaderinc"
#include "ring.gdshaderinc"
varying vec2 vU;
varying vec3 vR;
varying vec3 vA;

void vertex() {
	vec3 aP = ringRow(INSTANCE_ID, 0).xyz;
	vec4 aS = ringRow(INSTANCE_ID, 1);
	vec2 aV = ringRow(INSTANCE_ID, 2).xy;
	float L = 60., t = fract(uTime / L + aS.x) * L, R = .35 + .040 * t * (.6 + .8 * aS.y);
	vec3 w = (MODEL_MATRIX * vec4(fall(aP, aV * .8, t), 1.)).xyz - uScene;
	vec3 z = normalize(-w), x = normalize(cross(INV_VIEW_MATRIX[1].xyz, z) + 1e-4), y = cross(z, x);
	float d = length(w);
	w += (x * VERTEX.x + y * (VERTEX.y - 1.) * 3.2) * R;
	vU = VERTEX.xy;
	vR = w;
	vA = vec3(gust(aS.w, uTime - t) * smoothstep(0., 4., t) * sstep(L, L * .5, t) / (1. + t * .05) * smoothstep(2., 9., d), aS.xz);
	POSITION = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * w, 1.);
}

void fragment() {
	float r = length(vU);
	if (r > 1.) discard;
	vec2 p = vU * vec2(3.2, .8) + vA.yz * 23.;
	float n = vn2(p * 1.4 + vec2(0., uTime * .06)) * .6 + vn2(p * 3.7) * .4, d = sstep(1., .1, r + (n - .5) * .8) * n * vA.x;
	float ph = .25 + 1.5 * pow(max(0., dot(normalize(vR), uSunDir)), 5.);
	ALBEDO = uSunColor * .055 * ph * d;
}
