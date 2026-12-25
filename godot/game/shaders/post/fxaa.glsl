#[versions]
single = "";
multisampled = "#define MULTISAMPLED";

#[vertex]
#version 450
#include "triangle.glslinc"

#[fragment]
#version 450
#VERSION_DEFINES
// FXAA of src/render/pipeline.ts. 1/z is linear across a plane in the picture: only a second difference other than 0 is a real
// outline. So the grain of textures stays sharp instead of smearing. Nearer than 2.5 m (screens and labels of the cabin) only
// outlines are smoothed, or small print would fall apart.
#include "common.glslinc"
layout(location = 0) in vec2 vUv;
layout(location = 0) out vec4 o;
layout(set = 0, binding = 1) uniform sampler2D uSrc;
#define DEPTH_BINDING 2
#include "depth.glslinc"
vec4 at(vec2 d) { return textureLod(uSrc, vUv + d / uSizes.xy, 0.); }
float depth(ivec2 d) { return depthAt(ivec2(gl_FragCoord.xy) + d); }
float edge(float d) {
	float h = abs(depth(ivec2(-1, 0)) + depth(ivec2(1, 0)) - 2. * d), v = abs(depth(ivec2(0, -1)) + depth(ivec2(0, 1)) - 2. * d);
	return max(h, v) / max(d, 1e-12);
}
bool texture_only(float contrast) {
	float d = depth(ivec2(0));
	return (contrast < uTone.w || d > uNear * .4) && edge(d) < .03;
}
vec3 smoothed() {
	vec4 m = at(vec2(0.));
	float a = at(vec2(-1, -1)).a, b = at(vec2(1, -1)).a, c = at(vec2(-1, 1)).a, d = at(vec2(1, 1)).a;
	float mn = min(m.a, min(min(a, b), min(c, d))), mx = max(m.a, max(max(a, b), max(c, d)));
	if (mx - mn < max(.05, mx * .12) || texture_only(mx - mn)) {
		vec3 n = (at(vec2(1, 0)).rgb + at(vec2(-1, 0)).rgb + at(vec2(0, 1)).rgb + at(vec2(0, -1)).rgb) * .25;
		return max(m.rgb + (m.rgb - n) * uTone.z, 0.);
	}
	vec2 dir = vec2(-((a + b) - (c + d)), (a + c) - (b + d));
	float rd = max((a + b + c + d) * .03125, .0078125);
	dir = clamp(dir / (min(abs(dir.x), abs(dir.y)) + rd), -8., 8.);
	vec3 A = .5 * (at(dir * (1. / 3. - .5)).rgb + at(dir * (2. / 3. - .5)).rgb);
	vec3 B = A * .5 + .25 * (at(-dir * .5).rgb + at(dir * .5).rgb);
	float lb = dot(B, vec3(.299, .587, .114));
	return lb < mn || lb > mx ? A : B;
}
// Godot encodes to sRGB when it copies the picture to the screen, so undo that here.
vec3 toLinear(vec3 c) { return mix(pow((c + .055) / 1.055, vec3(2.4)), c / 12.92, lessThan(c, vec3(.04045))); }
void main() { o = vec4(toLinear(smoothed()), 1.); }
