shader_type spatial;
render_mode blend_mul, depth_draw_never, ambient_light_disabled, specular_disabled, fog_disabled, cull_disabled;
// Tracks of the wheels of the prospectors (V and F of src/render/tracks.ts): pressed ground, ribs across the way as a relief
// against the sun. One square per row of the ring: position and way, direction and strength, normal.
#include "globals.gdshaderinc"
#include "noise.gdshaderinc"
#include "sstep.gdshaderinc"
#include "ring.gdshaderinc"
#include "ground_mark.gdshaderinc"

varying vec2 vU;
varying float vS;
varying vec3 vRel;
varying vec3 vT;
varying vec3 vB;
varying vec3 vN;

// Half the width and half the length of a mark (core/Game/Tracks: 0.17 and 0.16), a little overlap.
const float HALF_W = .115, HALF_L = .084;

void vertex() {
	vec4 a = ringRow(INSTANCE_ID, 0), b = ringRow(INSTANCE_ID, 1), c = ringRow(INSTANCE_ID, 2);
	vN = normalize(c.xyz);
	vB = normalize(b.xyz - vN * dot(b.xyz, vN));
	vT = cross(vB, vN);
	vec2 q = VERTEX.xy;
	vU = vec2(q.x, a.w + q.y * .080);
	vS = b.w;
	vRel = (MODEL_MATRIX * vec4(a.xyz + vT * q.x * HALF_W + vB * q.y * HALF_L + vN * .004, 1.)).xyz - uScene;
	VERTEX = (inverse(MODEL_MATRIX) * vec4(vRel + uScene, 1.)).xyz;
	NORMAL = inverse(mat3(MODEL_MATRIX)) * vN;
	POSITION = markPosition(PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * vRel, 1.), length(vRel), .03, .006);
}

void fragment() {
	float x = abs(vU.x) * 1.35, e = vn2(vec2(vU.y * 9., vU.x * 3. + 7.)) * .22;
	float inside = sstep(1.02 + e * .5, .86 + e * .4, x), rim = sstep(1.34, 1.1, x) * (1. - inside);
	if (inside + rim < .01) discard;
	float p = vU.y / .052 + abs(vU.x) * .9, f = fract(p), far = sstep(16., 5., length(vRel));
	float s = sstep(0., .14, f) - sstep(.55, .7, f), ds = (f < .2 ? -1. : f > .5 && f < .72 ? 1. : 0.) * .55 * inside * far;
	float sd = sign(vU.x) * rim * .5;
	vec3 N = normalize(vN + vB * ds + vT * sd), S = uSunColor / ECHO_PI, a = (uAmbSky + uAmbGround * .3) * .8;
	vFlat = a;
	vLit = a * (.72 + .28 * s);
	vFlatSun = S * max(dot(vN, uSunDir), 0.);
	vLitSun = S * max(dot(N, uSunDir), 0.);
	vMark = vec3(mix(1., mix(.80, .70 + .12 * s, far), inside), 1.9, vS * (inside + rim * .8));
	vHalo = vec3(1.);
	EMISSION = markRatio(0.);
}

void light() {
	if (LIGHT_IS_DIRECTIONAL) SPECULAR_LIGHT += markRatio(ATTENUATION) - markRatio(0.);
}
