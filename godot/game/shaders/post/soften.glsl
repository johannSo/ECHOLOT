#[vertex]
#version 450
#include "triangle.glslinc"

#[fragment]
#version 450
// Lays a picture of half size over the scene, keeping its edges: four samples weighted by how similar their depth is. UPS in
// src/entities/ship/fx.ts. a = how much of the scene is hidden.
layout(location = 0) in vec2 vUv;
layout(location = 0, index = 0) out vec4 oL;
layout(location = 0, index = 1) out vec4 oT;
layout(set = 0, binding = 1) uniform sampler2D uLow;
layout(set = 0, binding = 2) uniform sampler2D uDepth;
void main() {
	vec2 size = vec2(textureSize(uLow, 0));
	float d0 = log2(textureLod(uDepth, vUv, 0.).r + 1e-9), W = 0.;
	vec2 p = vUv * size - .5, i = floor(p), f = p - i;
	vec4 s = vec4(0.);
	for (int y = 0; y < 2; y++) for (int x = 0; x < 2; x++) {
		vec2 q = i + vec2(x, y), u = (q + .5) / size, a = vec2(x, y) * 2. - 1.;
		float d = log2(textureLod(uDepth, u, 0.).r + 1e-9);
		float w = (x == 0 ? 1. - f.x : f.x) * (y == 0 ? 1. - f.y : f.y) * .8 + .05;
		w /= .02 + abs(d - d0) * 3.;
		// Half a pixel outwards smooths the pattern of the steps
		s += mix(texelFetch(uLow, ivec2(clamp(q, vec2(0.), size - 1.)), 0), textureLod(uLow, u + a * .5 / size, 0.), step(abs(d - d0), .25) * .75) * w;
		W += w;
	}
	s /= W;
	oL = vec4(max(s.rgb, 0.), 0.);
	oT = vec4(vec3(1. - clamp(s.a, 0., 1.)), 1.);
}
