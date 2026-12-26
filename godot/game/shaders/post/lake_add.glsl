#[versions]
single = "";
multisampled = "#define MULTISAMPLED";

#[vertex]
#version 450
#include "triangle.glslinc"

#[fragment]
#version 450
#VERSION_DEFINES
// Adds the light scattered by the water to the scene (ADD in src/entities/dive/water.ts): 3 x 3 of the small pixels, weighted
// by how similar their depth is, so that outlines stay sharp. Drawn with additive blending.
#include "common.glslinc"
#define DEPTH_BINDING 2
#include "depth.glslinc"
layout(location = 0) in vec2 vUv;
layout(location = 0) out vec4 o;
layout(set = 0, binding = 1) uniform sampler2D uLow;

void main() {
	vec2 size = vec2(textureSize(uLow, 0));
	float d0 = log(depthAt(vUv) + uNear * .004);
	vec2 p = vUv * size, i = floor(p);
	vec3 L = vec3(0.);
	float w = 0.;
	for (int y = -1; y < 2; y++) for (int x = -1; x < 2; x++) {
		vec2 c = i + vec2(x, y) + .5, q = c / size, f = max(vec2(0.), 1. - abs(p - c) / 1.5);
		float d = log(depthAt(q + .25 / uSizes.xy) + uNear * .004) - d0, k = f.x * f.y / (.002 + d * d * 8.) + 1e-5;
		L += texelFetch(uLow, ivec2(clamp(c, vec2(0.), size - 1.)), 0).rgb * k;
		w += k;
	}
	o = vec4(L / w, 0.);
}
