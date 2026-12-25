#[compute]
#version 450
#include "common.glslinc"
layout(local_size_x = 8, local_size_y = 8) in;
layout(set = 0, binding = 1, rgba16f) writeonly uniform image2D oImg;
layout(set = 0, binding = 2) uniform sampler2D uSrc;
layout(set = 0, binding = 3) uniform sampler2D uL;
layout(set = 0, binding = 4) uniform sampler2D uT;
layout(set = 0, binding = 5) uniform sampler2D uDepth;
#define uLo uSizes.zw
#include "compose.glslinc"
void main() {
	ivec2 p = ivec2(gl_GlobalInvocationID.xy), s = imageSize(oImg); if (any(greaterThanEqual(p, s))) return;
	vec2 uv = (vec2(p) + .5) / vec2(s);
	if (uMisc.y > .5) { imageStore(oImg, p, vec4(textureLod(uSrc, uv, 0.).rgb * textureLod(uT, uv, 0.).rgb + textureLod(uL, uv, 0.).rgb, 1.)); return; } // naive, for comparison
	imageStore(oImg, p, compose(uv));
}
