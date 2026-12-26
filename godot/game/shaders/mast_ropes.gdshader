shader_type spatial;
render_mode unshaded, blend_premul_alpha, cull_disabled, depth_draw_always, fog_disabled, shadows_disabled, skip_vertex_transform;
// The three ropes of a mast (WIRE in src/game/storm.ts): bands that face the camera, never thinner than a pixel and a half but
// fainter to the same degree. VERTEX.x = number of the point, VERTEX.y = side of the band.
#include "globals.gdshaderinc"

uniform sampler2D uRopes : filter_nearest, repeat_disable;   // row 0: points of the ropes, from the foot of the mast on true axes; row 1: directions there
varying float vA;
varying vec3 vN;
varying vec3 vT;

void vertex() {
	int i = int(VERTEX.x + .5);
	vec3 p = (MODEL_MATRIX * vec4(texelFetch(uRopes, ivec2(i, 0), 0).xyz, 1.)).xyz - uScene, along = texelFetch(uRopes, ivec2(i, 1), 0).xyz;
	float pixel = 1.5 / (abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y), r = .0045, w = max(r, length(p) * pixel);
	vec3 s = normalize(cross(along, p));
	vA = r / w;
	vT = along;
	vN = normalize(cross(s, along));
	if (dot(vN, p) > 0.) vN = -vN;
	VERTEX = mat3(VIEW_MATRIX) * (p + s * VERTEX.y * w);
	POSITION = PROJECTION_MATRIX * vec4(VERTEX, 1.);
}

void fragment() {
	vec3 t = normalize(vT), n = normalize(vN);
	float a = .35 + .65 * vA, ts = dot(t, uSunDir);
	vec3 c = (uAmbSky * (.6 + .4 * dot(n, uUp)) + uAmbGround * .4 + uSunColor * sqrt(max(0., 1. - ts * ts)) * .32) * vec3(.30, .29, .28) / ECHO_PI;
	ALBEDO = c * a;
	ALPHA = a;
}
