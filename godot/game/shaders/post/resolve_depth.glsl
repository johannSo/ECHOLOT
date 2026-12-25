#[compute]
#version 450
// Depth without multisampling: r = first sample (never an average, near/z has no meaning between two surfaces),
// g = share of the samples that hit anything. The rest is sky, which compose.glsl needs to know at outlines.
layout(local_size_x = 8, local_size_y = 8) in;
layout(set = 0, binding = 0) uniform sampler2DMS uDepthMs;
layout(set = 0, binding = 1, rg32f) writeonly uniform image2D oDepth;
void main() {
	ivec2 p = ivec2(gl_GlobalInvocationID.xy);
	if (any(greaterThanEqual(p, imageSize(oDepth)))) return;
	int n = textureSamples(uDepthMs);
	float first = texelFetch(uDepthMs, p, 0).r, hits = step(1e-30, first);
	for (int i = 1; i < n; i++) hits += step(1e-30, texelFetch(uDepthMs, p, i).r);
	imageStore(oDepth, p, vec4(first, hits / float(n), 0., 0.));
}
