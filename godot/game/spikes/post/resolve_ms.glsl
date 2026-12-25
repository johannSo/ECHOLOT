#[compute]
#version 450
// Own MSAA resolve in one pass: colour and coverage (alpha) are averaged, depth is one sample. Godot averages depth too,
// but near/z averaged across an outline is a distance at which there is nothing.
layout(local_size_x = 8, local_size_y = 8) in;
layout(set = 0, binding = 0) uniform sampler2DMS uColorMs;
layout(set = 0, binding = 1) uniform sampler2DMS uDepthMs;
layout(set = 0, binding = 2, rgba16f) writeonly uniform image2D oColor;
layout(set = 0, binding = 3, r32f) writeonly uniform image2D oDepth;
void main() {
	ivec2 p = ivec2(gl_GlobalInvocationID.xy); if (any(greaterThanEqual(p, imageSize(oColor)))) return;
	int n = textureSamples(uColorMs); vec4 c = vec4(0.);
	for (int i = 0; i < n; i++) c += texelFetch(uColorMs, p, i);
	imageStore(oColor, p, c / float(n));
	imageStore(oDepth, p, vec4(texelFetch(uDepthMs, p, 0).r));
}
