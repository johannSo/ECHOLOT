shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, fog_disabled, shadows_disabled, cull_disabled;
// SV and SF of src/render/ring.ts. Wall: dense shells, ankle-high, that run with the front. Strips: the wall shades the ground
// behind it, so the ring also shows on bright ground. The mesh is core/Game/DustRingMesh.Wall; CUSTOM0 = distance behind the
// front, height, density, 0 = strip, 1 = wall.
#include "dust_ring.gdshaderinc"
#include "noise.gdshaderinc"
uniform float uR;      // radius of the front
uniform float uFall;   // how upright the wall is
uniform float uK;
varying vec4 vP;
varying vec3 vC;
varying vec2 vR;
varying float vE;

void vertex() {
	vec4 s = CUSTOM0;
	bool wall = s.w > .5;
	float a = VERTEX.x, th = a * 6.28318531, sh = wall ? s.x * clamp(uR / 5., .2, 1.) : s.x, ph = s.x * 41.;
	float r = max(.02, uR - sh - (wall ? clamp(uR / 5., .25, 1.) * (.05 * sin(th * 9. + uR * 2. + ph) + .03 * sin(th * 23. - uR + ph * 1.7)) : 0.));
	float n = vn2(vec2(a * 64., uR * .55 + s.x * 3.));
	if (a >= .99999) n = vn2(vec2(0., uR * .55 + s.x * 3.));   // the ends of the circle meet
	float h = wall ? s.y * (.62 + .62 * n) * VERTEX.y * uFall : .012;
	vec3 p = vec3(cos(th) * r, ground(a, r) + h - (wall ? .02 : 0.), -sin(th) * r), w = (MODEL_MATRIX * vec4(p, 1.)).xyz - uScene;
	vP = vec4(th * max(uR, 1.), VERTEX.y, s.z * step(s.x + .03, uR), s.w);
	vC = dustLight(w);
	vR = vec2(s.y * step(s.x + .03, uR), r);
	// Shells seen edge-on would pile up to edges of glass.
	vec3 N = normalize(mat3(MODEL_MATRIX) * vec3(cos(th), 0., -sin(th)));
	vE = smoothstep(.02, .5, abs(dot(N, normalize(w))));
	POSITION = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * w, 1.);
	// Towards the camera, in front of the ground (depth is near / z)
	float d = length(w);
	POSITION.z *= d / (d - min(d * .5, (wall ? 0. : .03) + .006 * d));
}

void fragment() {
	float a;
	vec3 c = vC;
	if (vP.w > .5) {
		float v = vP.y, n = vn2(vec2(vP.x * 5., uR * 1.7 + v * 1.3)) * .6 + vn2(vec2(vP.x * 17., uR * 4. + v * 3.)) * .4;
		a = vP.z * uK * sstep(1., .25, v + (n - .5) * .7) * smoothstep(0., .22, v) * (.45 + 1.1 * n) * mix(.12, 1., vE);
	} else {   // veil in streaks outwards, below it the shadow of the wall
		float th = vP.x / max(uR, 1.), n = vn2(vec2(th * 19., vR.y * .9)) * .55 + vn2(vec2(th * 61., vR.y * 2.1)) * .45;
		float f = vR.x * uK * smoothstep(.36, .78, n) * .8, s = vP.z * uK * (.75 + .5 * n);
		a = f + s * (1. - f);
		c *= f / max(a, 1e-6);
	}
	if (a < .004) discard;
	ALBEDO = c;
	ALPHA = min(a, .96);
}
