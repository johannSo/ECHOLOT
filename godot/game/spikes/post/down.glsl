#[vertex]
#version 450
layout(location = 0) out vec2 vUv;
void main() { vec2 p = vec2(gl_VertexIndex == 1 ? 3. : -1., gl_VertexIndex == 2 ? 3. : -1.); vUv = p * .5 + .5; gl_Position = vec4(p, 0., 1.); }

#[fragment]
#version 450
// DOWN of src/render/pipeline.ts (generated for the spike, formulas unchanged).
layout(location = 0) in vec2 vUv;
layout(location = 0) out vec4 o;
layout(set = 0, binding = 0) uniform sampler2D uSrc;
layout(push_constant, std430) uniform Params {
	vec2 uPx; float uFirst; float pad;
};
    
vec3 s(vec2 d){ vec3 c=max(texture(uSrc,vUv+d*uPx).rgb,0.); if(uFirst>0.){ c=min(c,vec3(6e4)); c/=1.+max(c.r,max(c.g,c.b))*uFirst; } return c; }
void main(){ vec3 c=s(vec2(0.))*.125; c+=(s(vec2(-2,-2))+s(vec2(2,-2))+s(vec2(-2,2))+s(vec2(2,2)))*.03125; c+=(s(vec2(0,-2))+s(vec2(0,2))+s(vec2(-2,0))+s(vec2(2,0)))*.0625; c+=(s(vec2(-1,-1))+s(vec2(1,-1))+s(vec2(-1,1))+s(vec2(1,1)))*.125; if(uFirst>0.) c/=max(1e-4,1.-min(.9999,max(c.r,max(c.g,c.b))*uFirst)); o=vec4(c,1.); }
