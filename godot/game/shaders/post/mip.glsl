#[compute]
#version 450
// One mip level of a picture stored as sRGB: averages 2 x 2 pixels in linear light. Level 0 is only copied.
layout(local_size_x = 8, local_size_y = 8) in;
layout(set = 0, binding = 0) uniform sampler2D uFrom;
layout(set = 0, binding = 1, rgba8) uniform restrict writeonly image2D uTo;
layout(push_constant) uniform Params { float uCopy, uA, uB, uC; };

vec3 toLinear(vec3 c) { return mix(c / 12.92, pow((c + .055) / 1.055, vec3(2.4)), step(.04045, c)); }
vec3 toSrgb(vec3 c) { return mix(c * 12.92, 1.055 * pow(c, vec3(1. / 2.4)) - .055, step(.0031308, c)); }

void main() {
	ivec2 p = ivec2(gl_GlobalInvocationID.xy), size = imageSize(uTo);
	if (p.x >= size.x || p.y >= size.y) return;
	if (uCopy > .5) {
		imageStore(uTo, p, vec4(texelFetch(uFrom, p, 0).rgb, 1.));
		return;
	}
	ivec2 last = textureSize(uFrom, 0) - 1;
	vec3 c = vec3(0.);
	for (int i = 0; i < 4; i++) c += toLinear(texelFetch(uFrom, min(p * 2 + ivec2(i & 1, i >> 1), last), 0).rgb);
	imageStore(uTo, p, vec4(toSrgb(c * .25), 1.));
}
