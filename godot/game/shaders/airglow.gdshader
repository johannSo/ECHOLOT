shader_type spatial;
render_mode unshaded, fog_disabled, shadows_disabled, blend_add, depth_draw_never, cull_disabled;
// Airglow of src/render/earth.ts: thin shell of glowing oxygen (558 nm, about 95 km up), length of the way computed exactly.
#include "globe.gdshaderinc"
#include "noise.gdshaderinc"
uniform float uK = 2.6e-10;
uniform sampler2D uAirT : hint_default_white, filter_linear, repeat_disable;   // the haze is drawn before this shell, so apply it here

void vertex() {
	vec3 dir, rel;
	POSITION = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * globeVertex(VERTEX, dir, rel), 1.);
	vD = dir;
	vPb = rel;
}

void fragment() {
	vec3 rd = normalize(vPb), d = normalize(vD);
	float ca = dot(d, -rd), imp = uRad * sqrt(max(0., 1. - ca * ca)), ground = 6.371e6, inner = uRad - 18e3;
	float a = sqrt(max(0., uRad * uRad - imp * imp)), b = inner > imp ? sqrt(inner * inner - imp * imp) : 0.;
	float len = (a - b) * (imp < ground ? 1. : 2.);
	vec3 mid = imp < ground ? d : normalize(d + d + rd * (2. * a / uRad));
	float night = smoothstep(-.02, -.22, dot(mid, uSunB));
	if (night <= 0.) discard;
	ALBEDO = vec3(.30, 1., .38) * len * (.85 + .3 * vn3(mid * 9.)) * night * uK * uE * textureLod(uAirT, SCREEN_UV, 0.).rgb;
}
