#[vertex]
#version 450
layout(location = 0) out vec2 vUv;
void main() { vec2 p = vec2(gl_VertexIndex == 1 ? 3. : -1., gl_VertexIndex == 2 ? 3. : -1.); vUv = p * .5 + .5; gl_Position = vec4(p, 0., 1.); }

#[fragment]
#version 450
// FXAA of src/render/pipeline.ts (generated for the spike, formulas unchanged).
layout(location = 0) in vec2 vUv;
layout(location = 0) out vec4 o;
layout(set = 0, binding = 0) uniform sampler2D uSrc;
layout(set = 0, binding = 1) uniform sampler2D uDep;
layout(push_constant, std430) uniform Params {
	vec2 uPx; float uSharp, uKeep; float uNear, pad0, pad1, pad2;
};
    
// 1/z ist auf Ebenen linear im Bild: zweite Differenz ≠ 0 heißt echte Umrisskante. Texturkörnung bleibt so scharf, statt zu Schlieren zu verlaufen
/* Näher als 2,5 m (Bildschirme und Beschriftung der Kabine) glättet nur die Umrisse, sonst zerfällt kleine Schrift */ float edge(){ float d=texture(uDep,vUv).r; vec2 a=vec2(uPx.x,0.),b=vec2(0.,uPx.y); float h=abs(texture(uDep,vUv-a).r+texture(uDep,vUv+a).r-2.*d),v=abs(texture(uDep,vUv-b).r+texture(uDep,vUv+b).r-2.*d); return max(h,v)/max(d,1e-12); }
float L(vec2 d){ return texture(uSrc,vUv+d*uPx).a; }
vec4 fxaa(){ vec4 m=texture(uSrc,vUv); float a=L(vec2(-1,-1)),b=L(vec2(1,-1)),c=L(vec2(-1,1)),d=L(vec2(1,1)); float mn=min(m.a,min(min(a,b),min(c,d))),mx=max(m.a,max(max(a,b),max(c,d))); if(mx-mn<max(.05,mx*.12)||((mx-mn<uKeep||texture(uDep,vUv).r>uNear*.4)&&edge()<.03)){ vec3 n=(texture(uSrc,vUv+vec2(uPx.x,0.)).rgb+texture(uSrc,vUv-vec2(uPx.x,0.)).rgb+texture(uSrc,vUv+vec2(0.,uPx.y)).rgb+texture(uSrc,vUv-vec2(0.,uPx.y)).rgb)*.25; return vec4(max(m.rgb+(m.rgb-n)*uSharp,0.),1.); }
 vec2 dir=vec2(-((a+b)-(c+d)),((a+c)-(b+d))); float rd=max((a+b+c+d)*.03125,.0078125); float rc=1./(min(abs(dir.x),abs(dir.y))+rd); dir=clamp(dir*rc,-8.,8.)*uPx; vec3 A=.5*(texture(uSrc,vUv+dir*(1./3.-.5)).rgb+texture(uSrc,vUv+dir*(2./3.-.5)).rgb); vec4 b1=texture(uSrc,vUv-dir*.5),b2=texture(uSrc,vUv+dir*.5); vec3 B=A*.5+.25*(b1.rgb+b2.rgb); float lb=dot(B,vec3(.299,.587,.114)); return vec4(lb<mn||lb>mx?A:B,1.); }
// Godot encodes to sRGB when it copies the picture to the screen, so undo that here.
vec3 toLinear(vec3 c) { return mix(pow((c + .055) / 1.055, vec3(2.4)), c / 12.92, lessThan(c, vec3(.04045))); }
void main() { o = vec4(toLinear(fxaa().rgb), 1.); }
