#[vertex]
#version 450
#include "triangle.glslinc"

#[fragment]
#version 450
layout(location = 0) out vec4 o;
layout(set = 0, binding = 1) uniform sampler2D uSrc;
void main() { o = texelFetch(uSrc, ivec2(gl_FragCoord.xy), 0); }
