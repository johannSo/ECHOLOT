#[versions]
single = "";
multisampled = "#define MULTISAMPLED";
outlines = "#define OUTLINES";

#[vertex]
#version 450
#include "triangle.glslinc"

#[fragment]
#version 450
#VERSION_DEFINES
#ifdef OUTLINES
#define MULTISAMPLED
#endif
// Lays the clouds over the scene (COMPOSITE in src/render/clouds.ts). Dims it and adds light, without reading it. With
// several samples per pixel there are two draws: "multisampled" takes the pixels whose samples are equally far away,
// "outlines" the others, sample by sample. So nothing of the bright sky is left around a dark thing. (gl_SampleMask would
// do it in fewer steps, but Godot takes it for a second colour and refuses the pipeline.)
#include "common.glslinc"
#include "clouds.glslinc"
#define DEPTH_BINDING 4
#include "depth.glslinc"
layout(location = 0) in vec2 vUv;
layout(location = 0, index = 0) out vec4 oL;
layout(location = 0, index = 1) out vec4 oT;
layout(set = 0, binding = 2) uniform sampler2D uCl;
layout(set = 0, binding = 3) uniform sampler2D uDist;
#ifdef MULTISAMPLED
// near/z, for the pixels this draw is for
float mine() {
	ivec2 p = ivec2(gl_FragCoord.xy);
	int n = textureSamples(uDepth);
	float first = texelFetch(uDepth, p, 0).r;
	bool outline = false;
	for (int i = 1; i < n && !outline; i++) {
		float d = texelFetch(uDepth, p, i).r;
		outline = abs(d - first) > .1 * max(d, first);
	}
#ifdef OUTLINES
	if (!outline) discard;
	return texelFetch(uDepth, p, gl_SampleID).r;
#else
	if (outline) discard;
	return first;
#endif
}
#else
float mine() { return texelFetch(uDepth, ivec2(gl_FragCoord.xy), 0).r; }
#endif

void main() {
	float z = sceneDist(mine(), rayDir(vUv));
	// Soft enlargement (four shifted reads = square kernel), then sharpened
	vec2 px = 1. / vec2(textureSize(uCl, 0)), a = px * .3, b = px * 1.6;
	vec4 c = (texture(uCl, vUv - a) + texture(uCl, vUv + vec2(a.x, -a.y)) + texture(uCl, vUv + vec2(-a.x, a.y)) + texture(uCl, vUv + a)) * .25;
	vec4 w = (texture(uCl, vUv - vec2(b.x, 0.)) + texture(uCl, vUv + vec2(b.x, 0.)) + texture(uCl, vUv - vec2(0., b.y)) + texture(uCl, vUv + vec2(0., b.y))) * .25;
	vec3 k = c.rgb * .22;
	c.rgb += clamp((c.rgb - w.rgb) * .9, -k, k);
	if (z > cHaze2.y) {
		oL = vec4(c.rgb, 1.);
		oT = vec4(vec3(c.a), 1.);
		return;
	}
	float d = texture(uDist, vUv).r, op = 1. - c.a;
	float share = max(smoothstep(d * .55, d * 1.5, z) * op, (1. - exp(-cHaze2.x * z)) * min(1., op * 1.3));
	oL = vec4(c.rgb / max(op, .04) * share, 1.);
	oT = vec4(vec3(1. - share), 1.);
}
