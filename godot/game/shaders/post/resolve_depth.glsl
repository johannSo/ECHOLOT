#[compute]
#version 450
// Depth without multisampling for stages that want an ordinary texture: the first sample, never an average, because near/z
// has no meaning between two surfaces. The stages of the chain itself read the samples directly (depth.glslinc).
layout(local_size_x = 8, local_size_y = 8) in;
layout(set = 0, binding = 0) uniform sampler2DMS uDepthMs;
layout(set = 0, binding = 1, r32f) writeonly uniform image2D oDepth;
void main() {
	ivec2 p = ivec2(gl_GlobalInvocationID.xy);
	if (all(lessThan(p, imageSize(oDepth)))) imageStore(oDepth, p, vec4(texelFetch(uDepthMs, p, 0).r));
}
