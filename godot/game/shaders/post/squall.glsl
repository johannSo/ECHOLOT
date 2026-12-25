#[versions]
full_single = "#define FULL";
full_multisampled = "#define FULL_MULTISAMPLED";
veil_single = "";
veil_multisampled = "#define MULTISAMPLED";

#[vertex]
#version 450
#include "triangle.glslinc"

#[fragment]
#version 450
#VERSION_DEFINES
// Gust front on Titan: wall of haze and rain, collar of cloud, spray along the ground (FRAG in src/render/squall.ts).
// Without FULL it does not read the picture but dims it and adds light; then very bright glints beyond the wall are only
// dimmed and not cut off.
#ifdef FULL_MULTISAMPLED
#define FULL
#define MULTISAMPLED
#endif
#include "common.glslinc"
#include "squall.glslinc"
#include "../noise.gdshaderinc"
#include "../sstep.gdshaderinc"
#include "../squall_shape.gdshaderinc"
#define DEPTH_BINDING 2
#include "depth.glslinc"
layout(location = 0) in vec2 vUv;
#ifdef FULL
layout(location = 0) out vec4 o;
layout(set = 0, binding = 3) uniform sampler2D uSrc;
#else
layout(location = 0, index = 0) out vec4 oL;
layout(location = 0, index = 1) out vec4 oT;
#endif

// Streaks of spray that run with the wind close above the ground
float spray(vec3 p, float d) {
	float u = dot(p, uSqW) + uSqT.w, l = dot(p, uSqX) + uSqT.y;
	l += 1.1 * vn2(vec2(u * .13, l * .3));
	float n = (vn2(vec2(u * .21, l * 1.9)) * .45 + vn2(vec2(u * .55 + 9., l * 5.3)) * .33 + vn2(vec2(u * 1.7, l * 11.)) * .22 * sstep(30., 8., d))
		* (.55 + .75 * vn2(vec2(u * .07, l * .12 + 3.)));
	return uSqT.z * .42 * sstep(.30, .86, n) * sstep(1.2, 4., d) * sstep(140., 45., d) * sstep(-.35, -.75, dot(p, uUp));
}

void main() {
	vec3 rd = rayDir(vUv);
	float d = sceneDist(depthAt(vUv), rd);
	vec4 q = squall(vec3(0.), rd, d);
	float a = uSqT.z > .01 && d < 140. ? spray(rd * d, d) : 0.;
#ifdef FULL
	vec3 c = mix(textureLod(uSrc, vUv, 0.).rgb, uSqC * .8, a);
	c = mix(c, min(c, uSqC * 5.), q.a);   // otherwise glints of the sun beyond the wall pierce it
	o = vec4(c * (1. - q.a) + q.rgb, 1.);
#else
	oL = vec4(uSqC * .8 * a * (1. - q.a) + q.rgb, 0.);
	oT = vec4(vec3((1. - a) * (1. - q.a)), 1.);
#endif
}
