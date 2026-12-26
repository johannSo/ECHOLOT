shader_type spatial;
render_mode skip_vertex_transform, cull_front, shadows_disabled, fog_disabled;
// The small knobs on the ridges of the rust veil (src/entities/creatures/mars_mat.ts), like those of slime mould on a seam.
// As in the browser version they take no shadows: in the dark of the cave they glint in the sun.
// A row per knob: place and size · normal and random number · uv in the veil.
#define CR_F0 .032
#define CR_ROUGHNESS .25
#define CR_SOLID
#include "flesh.gdshaderinc"
#include "mars_mat.gdshaderinc"
#include "ring.gdshaderinc"

varying float vH;   // height within the knob
varying float vR;

void vertex() {
	vec4 a = ringRow(INSTANCE_ID, 0), nr = ringRow(INSTANCE_ID, 1);
	vec2 at = ringRow(INSTANCE_ID, 2).xy;
	vec3 n = nr.xyz, t = normalize(cross(n, vec3(.31, .9, .29))), b = cross(n, t);
	float size = a.w * smoothstep(.03, .26, crGrow(at)), turn = nr.w * 6.283;
	t = t * cos(turn) + b * sin(turn);
	b = cross(n, t);
	vec3 q = VERTEX * size;
	q.y *= 1.3 + 1.3 * nr.w;
	q.xz *= .85;
	q.x += q.y * (nr.w - .5) * .7;
	q.xz *= 1. - .32 * (1. - smoothstep(0., .7, VERTEX.y));
	vH = VERTEX.y / 1.68;
	vR = nr.w;
	vec3 p = a.xyz + t * q.x + b * q.z + n * (q.y + crHeight(at) * .7 - .0005);
	NORMAL = mat3(VIEW_MATRIX) * normalize(mat3(MODEL_MATRIX) * (t * NORMAL.x + b * NORMAL.z + n * NORMAL.y));
	VERTEX = mat3(VIEW_MATRIX) * ((MODEL_MATRIX * vec4(p, 1.)).xyz - uScene);
}

void crPaint(inout CrSurface s, vec3 view) {
	vec3 c = mix(vec3(.075, .018, .009), mix(vec3(.20, .050, .016), vec3(.42, .17, .045), vR), smoothstep(.35, 1., vH));
	s.colour = c * mix(.35, 1., smoothstep(0., .5, vH));
	s.thin = .12;
	s.volume = .08;
	s.through = vec3(1., .45, .15);
	s.roughness = .22;
}
#include "flesh_body.gdshaderinc"
