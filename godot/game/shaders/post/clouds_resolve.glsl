#[vertex]
#version 450
#include "triangle.glslinc"

#[fragment]
#version 450
// Adds up pictures over time at twice the size of the march (RESOLVE in src/render/clouds.ts). Every sample counts by its
// distance from the middle of the pixel; what is kept is held within the spread of its neighbours.
#include "common.glslinc"
#include "clouds.glslinc"
layout(location = 0) in vec2 vUv;
layout(location = 0) out vec4 o;
layout(set = 0, binding = 2) uniform sampler2D uCur;
layout(set = 0, binding = 3) uniform sampler2D uDist;
layout(set = 0, binding = 4) uniform sampler2D uHist;

void main() {
	vec2 p = vUv * uRes - uJit, c = floor(p), fr = p - c - .5;
	vec4 m1 = vec4(0.), m2 = vec4(0.), s = vec4(0.);
	float W = 0.;
	for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) {
		vec4 v = texelFetch(uCur, ivec2(clamp(c + vec2(x, y), vec2(0.), uRes - 1.)), 0);
		vec2 d = vec2(x, y) - fr;
		float w = exp(-1.9 * dot(d, d));
		s += v * w;
		W += w;
		m1 += v;
		m2 += v * v;
	}
	s /= W;
	m1 /= 9.;
	m2 = sqrt(max(m2 / 9. - m1 * m1, 0.));
	vec3 at = rayDir(vUv) * texture(uDist, vUv).r + cDelta.xyz;
	float w = dot(cPrevW.xyz, at);
	vec2 u = vec2(dot(cPrevX.xyz, at), -dot(cPrevY.xyz, at)) / w * .5 + .5;
	if (w <= 0. || any(lessThan(u, vec2(0.))) || any(greaterThan(u, vec2(1.))) || uBlend >= 1.) { o = s; return; }
	float moved = length((u - vUv) * uRes);
	vec4 r = m2 * mix(3.5, 1.5, clamp(moved * .4, 0., 1.)) + m1 * .012 + 1e-7, h = clamp(texture(uHist, u), m1 - r, m1 + r);
	o = mix(h, s, uBlend * (.45 + 1.1 * exp(-5. * dot(fr, fr))));
}
