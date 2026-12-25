// Shared by the parts of the singers of Europa (src/entities/creatures/eur_singer.ts). VERTEX.z runs along the body, 0 nose …
// 1 tail; the body is bent along a spine of 32 points that Render/Lake/SingersView writes into a row per animal, relative to
// the place of the node. Front faces anticlockwise as in three.js.
#define CR_WATER
#include "flesh.gdshaderinc"

uniform sampler2D tDetail : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D tNormal : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D uBodies : filter_nearest, repeat_disable;   // 32 points of the spine (w = roll); fin phase, scale, seed, veil; glow
instance uniform float uAnimal;

const vec3 CR_FLASH = vec3(.20, .58, .86);
const float CR_LENGTH = 14.;

vec4 crBodyRow(int i) { return texelFetch(uBodies, ivec2(i, int(uAnimal + .5)), 0); }

struct CrFrame { vec3 P; vec3 F; vec3 R; vec3 U; };   // place, forward, right, up
CrFrame crSpine(float s, float scale) {
	float x = clamp(s, 0., 1.) * 31.;
	int i = min(int(x), 30);
	float f = x - float(i);
	vec4 b = crBodyRow(i), c = crBodyRow(i + 1), a = i > 0 ? crBodyRow(i - 1) : 2. * b - c, d = i < 30 ? crBodyRow(i + 2) : 2. * c - b;
	vec4 m0 = .5 * (c - a), m1 = .5 * (d - b);
	float f2 = f * f, f3 = f2 * f;
	vec4 p = (2. * f3 - 3. * f2 + 1.) * b + (f3 - 2. * f2 + f) * m0 + (-2. * f3 + 3. * f2) * c + (f3 - f2) * m1;
	vec3 dp = ((6. * f2 - 6. * f) * b + (3. * f2 - 4. * f + 1.) * m0 + (-6. * f2 + 6. * f) * c + (3. * f2 - 2. * f) * m1).xyz;
	CrFrame o;
	o.F = -normalize(dp);
	o.P = p.xyz + o.F * ((max(-s, 0.) - max(s - 1., 0.)) * CR_LENGTH * scale);
	o.U = normalize(vec3(0., 1., 0.) - o.F * o.F.y);
	o.R = cross(o.F, o.U);
	float cr = cos(p.w), sr = sin(p.w);
	vec3 up = o.U * cr + o.R * sr;
	o.R = o.R * cr - o.U * sr;
	o.U = up;
	return o;
}
