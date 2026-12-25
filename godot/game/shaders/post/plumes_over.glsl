#[versions]
single = "";
multisampled = "#define MULTISAMPLED";

#[vertex]
#version 450
#include "triangle.glslinc"

#[fragment]
#version 450
#VERSION_DEFINES
// Lays the plumes over the scene (COMP in src/render/plumes.ts): 4 x 4 of the small pixels, weighted by distance and by how
// similar their depth is, so that outlines stay sharp. Dims the scene and adds light, without reading it.
#include "common.glslinc"
#define DEPTH_BINDING 2
#include "depth.glslinc"
layout(location = 0) in vec2 vUv;
layout(location = 0, index = 0) out vec4 oL;
layout(location = 0, index = 1) out vec4 oT;
layout(set = 0, binding = 1) uniform sampler2D uLow;

void main() {
	vec2 size = vec2(textureSize(uLow, 0));
	float d0 = depthAt(vUv);
	vec2 p = vUv * size - .5, i = floor(p), f = p - i;
	vec4 a = vec4(0.);
	float W = 0.;
	for (int y = -1; y <= 2; y++) for (int x = -1; x <= 2; x++) {
		vec2 k = i + vec2(x, y);
		float d = depthAt((k + .5) / size);
		vec2 e = abs(vec2(x, y) - f);
		float w = max(0., 1. - e.x * .5) * max(0., 1. - e.y * .5);
		float dd = abs(d - d0) / max(max(d, d0), 1e-12);
		w *= 1. / (1e-2 + dd * dd * 30.) + 1e-4;
		a += texelFetch(uLow, ivec2(clamp(k, vec2(0.), size - 1.)), 0) * w;
		W += w;
	}
	a /= W;
	oL = vec4(a.rgb, 0.);
	oT = vec4(vec3(a.a), 1.);
}
