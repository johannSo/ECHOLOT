#[vertex]
#version 450
layout(location = 0) out vec2 vUv;
void main() { vec2 p = vec2(gl_VertexIndex == 1 ? 3. : -1., gl_VertexIndex == 2 ? 3. : -1.); vUv = p * .5 + .5; gl_Position = vec4(p, 0., 1.); }

#[fragment]
#version 450
// UP of src/render/pipeline.ts (generated for the spike, formulas unchanged).
layout(location = 0) in vec2 vUv;
layout(location = 0) out vec4 o;
layout(set = 0, binding = 0) uniform sampler2D uSrc;
layout(push_constant, std430) uniform Params {
	vec2 uPx; float uW; float pad;
};
    
void main(){ vec3 c=texture(uSrc,vUv).rgb*.25; for(int i=0;i<4;i++){ vec2 a=vec2(i&1,i>>1)*2.-1.; c+=texture(uSrc,vUv+a*uPx).rgb*.0625; } c+=(texture(uSrc,vUv+vec2(uPx.x,0.)).rgb+texture(uSrc,vUv-vec2(uPx.x,0.)).rgb+texture(uSrc,vUv+vec2(0.,uPx.y)).rgb+texture(uSrc,vUv-vec2(0.,uPx.y)).rgb)*.125; o=vec4(c*uW,1.); }
