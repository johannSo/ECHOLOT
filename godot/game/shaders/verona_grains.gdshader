shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, fog_disabled, shadows_disabled;
// Grains of ice that fall from Verona Rupes. CUSTOM0: three random numbers, number of the source; UV: speed along x and z.
#include "verona_fall.gdshaderinc"
varying vec3 vC;

void vertex() {
	vec4 aS = CUSTOM0;
	float L = 52., t = fract(uTime / L + aS.x) * L;
	vec3 w = (MODEL_MATRIX * vec4(fall(VERTEX, UV, t), 1.)).xyz - uScene;
	float d = length(w), sz = .014 + .060 * aS.y * aS.y, pixels = VIEWPORT_SIZE.y * .5 * abs(PROJECTION_MATRIX[1][1]), px = max(sz * pixels / d, 1.);
	float ph = .35 + 1.6 * pow(max(0., dot(normalize(w), uSunDir)), 4.), tw = .35 + 2.4 * pow(.5 + .5 * sin(uTime * (1.2 + 3. * aS.z) + aS.x * 80.), 8.);
	float cov = min(1., sz * pixels / d / px);
	vC = uSunColor * 1.1 * ph * tw * cov * gust(aS.w, uTime - t) * smoothstep(0., 1.5, t) * sstep(L, L * .7, t);
	POSITION = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * w, 1.);
	POINT_SIZE = min(px, 10.);
}

void fragment() {
	ALBEDO = vC * sstep(1., .3, length(POINT_COORD - .5) * 2.);
}
