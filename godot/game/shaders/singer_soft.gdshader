shader_type spatial;
render_mode blend_premul_alpha, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled;
// Veil around the mouth and sensing hairs of the singers. CUSTOM0: kind (0 veil, 1 hair), then angle and place across the
// veil, or place along the hair, side and length in m; CUSTOM1: radius in m and a random number of the hair
#define CR_F0 .008
#define CR_ROUGHNESS .4
#define CR_DOUBLE
#include "singer.gdshaderinc"
#include "hair.gdshaderinc"

varying vec4 vA;
varying vec3 vB;
varying float vCov;
varying flat float vSeed;

// Radial and forward
vec3 veil(float th, float v, float time, float open_) {
	float ray = .5 + .5 * cos(th * 14.), len = (.50 + .07 * ray + .06 * sin(th * 3. + 1.)) * (1. - .22 * cos(th));
	float open = mix(2.35, .95, open_) + .16 * sin(th * 2. + time * .6) + .10 * sin(time * .9 + th);
	float ang = open + v * (.75 - .9 * open_) + .30 * v * v * sin(time * .9 + th * 5.) + .20 * v * v * sin(th * 7. + 1.5 * sin(th * 2.) + time * .4);
	return vec3(sin(ang) * len * v, 0., cos(ang) * len * v);
}

vec3 hairPoint(vec3 at, float tt, float len, float random, float time, float scale) {
	CrFrame f = crSpine(at.z + tt * len / CR_LENGTH * .96, scale);
	vec2 q = at.xy * (1. + .55 * tt * (1. - .5 * tt));
	q += tt * tt * len * .12 * vec2(sin(time * .35 + random * 40. - tt * 4.), cos(time * .28 + random * 70. - tt * 3.4) - .5);
	return f.P + (f.R * q.x + f.U * q.y) * scale;
}

void vertex() {
	vec4 look = crBodyRow(32), a = CUSTOM0;
	vec3 at = VERTEX;
	float time = look.x, scale = look.y;
	vA = a;
	vCov = 1.;
	vSeed = look.z;
	if (a.x < .5) {
		CrFrame f = crSpine(at.z, scale);
		float th = a.y;
		vec3 rad = f.R * sin(th) + f.U * cos(th), across = f.R * cos(th) - f.U * sin(th);
		vec3 o = veil(th, a.z, time, look.w), ov = veil(th, a.z + .05, time, look.w) - veil(th, max(a.z - .05, 0.), time, look.w);
		vec3 ot = veil(th + .03, a.z, time, look.w) - veil(th - .03, a.z, time, look.w);
		VERTEX = f.P + (f.R * at.x + f.U * at.y + rad * o.x + f.F * o.z) * scale;
		vec3 dv = rad * ov.x + f.F * ov.z, dt = across * ((length(at.xy) + o.x) * .06) + rad * ot.x + f.F * ot.z;
		NORMAL = normalize(cross(dv, dt));
		vB = mat3(MODELVIEW_MATRIX) * normalize(dv);
	} else {
		vec3 c0 = hairPoint(at, a.y, a.w, CUSTOM1.y, time, scale), c1 = hairPoint(at, a.y + .02, a.w, CUSTOM1.y, time, scale), n;
		VERTEX = crHair(MODELVIEW_MATRIX, abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y, c0, c1 - c0, a.z, CUSTOM1.x * (1. - .75 * a.y) * scale, vCov, n);
		NORMAL = n;
		vB = vec3(0., 1., 0.);
	}
}

void crPaint(inout CrSurface s, vec3 view) {
	if (vA.x < .5) {
		float th = vA.y, v = vA.z;
		vec3 B = normalize(vB);
		float ray = smoothstep(.93, 1., abs(cos(th * 7.))) * (1. - .5 * v);
		vec2 u1 = vec2(v * .45, th * .6366) + vSeed;
		vec3 d1 = texture(tDetail, u1).rgb, d2 = texture(tDetail, u1 * 2. + .3).rgb, nm = texture(tNormal, u1).rgb;
		s.normal = normalize(s.normal + B * (nm.x - .5) * .6 + cross(s.normal, B) * (nm.y - .5) * .6);
		s.nv = clamp(abs(dot(s.normal, view)), .06, 1.);
		float path = 1. / (.16 + s.nv), margin = smoothstep(.93, .985, v);
		float tau = (.018 + .06 * (1. - v)) * path * path * .8 + ray * .16 + d1.r * .07 + d2.b * d2.b * .12 * path + margin * .30 + smoothstep(.4, .9, d2.g) * .7;
		vec3 tissue = mix(vec3(.30, .42, .60), vec3(.88, .44, .38), .15 + .35 * ray + .5 * nm.b * (1. - v));
		s.colour = mix(tissue, vec3(.93, .82, .68), clamp(margin * .6 + smoothstep(.4, .9, d2.g), 0., 1.));
		s.cover = (1. - exp(-tau)) * (1. - smoothstep(.99, 1., v)) * smoothstep(0., .03, v);
	} else {
		s.colour = mix(vec3(.75, .55, .52), vec3(.62, .68, .76), vA.y);
		float e = 1. - vA.z * vA.z;
		s.cover = vCov * (.35 + .4 * (1. - e)) * smoothstep(0., .05, vA.y) * (1. - smoothstep(.6, 1., vA.y)) * smoothstep(0., .3, e);
	}
	s.thin = 1.;
	s.volume = .8;
	s.through = vec3(1., .86, .82);
}
#include "flesh_body.gdshaderinc"
