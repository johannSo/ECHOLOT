shader_type spatial;
render_mode blend_premul_alpha, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled;
// Sinkers of Jupiter (floater-sinker in src/entities/creatures/jup_floater.ts): thin plates with a keel that tumble down
// fast, in a box around the player that wraps around. Rows of the ring: four random numbers.
#define CR_F0 .03
#define CR_ROUGHNESS .45
#define CR_CLOUDS
#define CR_DOUBLE
#include "flesh.gdshaderinc"
#include "ring.gdshaderinc"

uniform float uCrTime;
uniform float uBox = 420.;
uniform vec3 uPlayer;

varying float vFade;
varying float vEdge;

mat3 rot(vec3 e) {
	vec3 c = cos(e), s = sin(e);
	return mat3(vec3(c.y * c.z, c.y * s.z, -s.y), vec3(s.x * s.y * c.z - c.x * s.z, s.x * s.y * s.z + c.x * c.z, s.x * c.y),
		vec3(c.x * s.y * c.z + s.x * s.z, c.x * s.y * s.z - s.x * c.z, c.x * c.y));
}

void vertex() {
	vec4 aS = ringRow(INSTANCE_ID, 0);
	float sz = mix(.12, .55, pow(aS.w, 3.)), sp = 3. + 5. * aS.x + 2. * aS.w, T = uCrTime + aS.y * 100.;
	vec3 q = aS.xyz * uBox;
	q.y -= T * sp;
	q.x += T * 1.6 * (aS.z - .3) + 3. * sin(T * .9 + aS.x * 30.);
	q.z += T * 1.1 * (aS.y - .5) + 3. * cos(T * .7 + aS.z * 30.);
	q = mod(q - uPlayer + .5 * uBox, uBox) - .5 * uBox;
	float d = length(q), px = d * 2. / (abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y), k = max(sz, px * .7);
	vFade = (1. - smoothstep(.36, .5, d / uBox)) * smoothstep(8., 20., d) * min(1., sz * sz / (k * k));
	mat3 M = rot(vec3(.7 * sin(T * 2.2), T * (.8 + aS.x), .8 * cos(T * 1.9 + aS.z * 9.)));
	vEdge = length(VERTEX.xz);
	VERTEX = uPlayer + q + M * VERTEX * k;
	NORMAL = normalize(M * NORMAL);
}

void crPaint(inout CrSurface s, vec3 view) {
	s.colour = mix(vec3(.17, .105, .075), vec3(.58, .47, .36), smoothstep(.4, 1., vEdge));
	s.cover = vFade * mix(.95, .5, vEdge * vEdge);
	s.thin = .8;
	s.through = vec3(1., .78, .58);
}
#include "flesh_body.gdshaderinc"
