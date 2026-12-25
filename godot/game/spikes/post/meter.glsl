#[vertex]
#version 450
layout(location = 0) out vec2 vUv;
void main() { vec2 p = vec2(gl_VertexIndex == 1 ? 3. : -1., gl_VertexIndex == 2 ? 3. : -1.); vUv = p * .5 + .5; gl_Position = vec4(p, 0., 1.); }

#[fragment]
#version 450
// METER of src/render/pipeline.ts (generated for the spike, formulas unchanged).
layout(location = 0) in vec2 vUv;
layout(location = 0) out vec4 o;
layout(set = 0, binding = 0) uniform sampler2D uSrc;
layout(set = 0, binding = 1) uniform sampler2D uPrev;
layout(set = 0, binding = 2) uniform sampler2D uSmall;
layout(push_constant, std430) uniform Params {
	vec3 uSun; float uRef; float uRate, uMin, uMax, uReset; float uFloor, uGain, pad0, pad1;
};
     
void main(){ float s=0.,w=0.; for(int y=0;y<14;y++)for(int x=0;x<20;x++){ vec2 q=(vec2(x,y)+.5)/vec2(20.,14.); float l=dot(texture(uSrc,q).rgb,vec3(.2126,.7152,.0722)); vec2 d=(q-.5)*vec2(1.5,1.7); float k=exp(-dot(d,d)*1.8)*smoothstep(uRef*.0004,uRef*.03,l)+.002; l=min(l,uRef*2.); s+=log(max(l,uRef*1e-5))*k; w+=k; }
 float L=exp(s/w), e0=clamp(.16/max(L,1e-9),uMin,uMax);
 float h[32]; for(int i=0;i<32;i++) h[i]=0.; for(int y=0;y<36;y++)for(int x=0;x<64;x++){ vec2 q=(vec2(x,y)+.5)/vec2(64.,36.), ds=(q-uSun.xy)*vec2(1.78,1.); if(uSun.z>0.&&dot(ds,ds)<.007) continue; vec3 c=texture(uSmall,q).rgb; float l=mix(dot(c,vec3(.2126,.7152,.0722)),max(c.r,max(c.g,c.b)),.3)/uRef; if(l<1.6) h[int(clamp((log2(max(l,1e-6))+8.)*3.6,0.,31.))]+=1./2304.; }
 float hi=0.,wd=0.,a=0.; for(int i=31;i>=0;i--){ float b=a+h[i]; if(a<.0025&&b>=.0025) hi=uRef*exp2((float(i)+1.-(.0025-a)/h[i])/3.6-8.); if(b>=.04){ wd=uRef*exp2((float(i)+1.-(.04-a)/h[i])/3.6-8.); break; } a=b; } float gd=min(1.,uFloor/.6); hi=max(hi,wd*1.9*(1.-gd)); /* große gleichmäßige Flächen (Uranus) wirken schon bei 80 % weiß: höchstens ~70 % */
 float e=clamp(min(e0,max(mix(1.1,1.8,gd)/max(hi*uGain,1e-9),e0*uFloor)),uMin,uMax); float p=texture(uPrev,vec2(.5)).r; float r=e<p?min(1.,uRate*(e<e0*.97?4.:2.2)):uRate; o=vec4(uReset>.5||!(p>0.)?e:exp(mix(log(p),log(e),r)),e0,hi,1.); }
