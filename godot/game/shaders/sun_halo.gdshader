shader_type spatial;
render_mode unshaded, fog_disabled, shadows_disabled, blend_add, depth_draw_never, cull_disabled;
// Rim of the sun close up, CF of src/render/sun.ts: red chromosphere, prominences, corona with rays (much exaggerated).
#include "globals.gdshaderinc"
#include "noise.gdshaderinc"
#include "behind_air.gdshaderinc"
uniform float uB = 1.;
uniform float uDim = 1.;
uniform float uNearby = 0.;
uniform float uLimb = 1.;
uniform vec3 uAxis = vec3(0., 1., 0.);   // axis of the sun as the camera sees it
varying vec2 vQ;

void vertex() { vQ = VERTEX.xy; }

void fragment() {
	float q = length(vQ), r = q / uLimb;
	if (r < .996 || q > 3.5) discard;
	vec2 n = vQ / q;
	float x = r - 1., t = uTime * .004, eq = 1. - pow(abs(dot(n, normalize(uAxis.xy + 1e-4))), 2.);
	float ray = vn3(vec3(n * 2.2, 1.7 + t)) * .55 + vn3(vec3(n * 6.5, 4.1)) * .3 + vn3(vec3(n * 19., x * .8 + 2.)) * .15;
	float co = (pow(r, -7.) * .55 + pow(r, -3.2) * .16 * smoothstep(.25, .85, ray * (.55 + .75 * eq))) * (.55 + .9 * ray) * smoothstep(3.4, 1.6, q);
	float base = smoothstep(.60, .80, vn3(vec3(n * 3.1, 8.3 + t)) * .65 + vn3(vec3(n * 9., 2.2)) * .35), h = .02 + .085 * vn3(vec3(n * 7., 5.));
	vec2 w = vec2(vn3(vec3(n * 26., x * 30. + t * 8.)), vn3(vec3(n * 33., x * 44. - t * 6.)));
	float pr = base * smoothstep(h, h * .25, x + .03 * (w.x - .5)) * smoothstep(.36, .75, w.y * .6 + w.x * .4 + .25 * exp(-x * 60.));
	float ch = exp(-x * 170.) * (.75 + .5 * vn3(vec3(n * 160., 1.)));
	vec3 c = vec3(1., .90, .78) * co * .11 + vec3(1., .25, .11) * (ch * .45 + pr * .62);
	ALBEDO = behindAir(c * uB * uDim * uNearby, SCREEN_UV);
}
