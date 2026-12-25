#[vertex]
#version 450
layout(location = 0) out vec2 vUv;
void main() { vec2 p = vec2(gl_VertexIndex == 1 ? 3. : -1., gl_VertexIndex == 2 ? 3. : -1.); vUv = p * .5 + .5; gl_Position = vec4(p, 0., 1.); }

#[fragment]
#version 450
// FINAL of src/render/pipeline.ts (generated for the spike, formulas unchanged).
layout(location = 0) in vec2 vUv;
layout(location = 0) out vec4 o;
layout(set = 0, binding = 0) uniform sampler2D uSrc;
layout(set = 0, binding = 1) uniform sampler2D uBloom;
layout(set = 0, binding = 2) uniform sampler2D uExp;
layout(set = 0, binding = 3) uniform sampler2D uDep;
layout(push_constant, std430) uniform Params {
	vec4 uSunS; vec4 uSunC4; vec4 uFade4; vec2 uRes; float uTime, uBloomK; float uGrain, uVig, uAb, uExpK; float uHurt, uSat, uCon, pad0;
};
#define uSunC uSunC4.xyz
#define uFadeCol uFade4.xyz
#define uFade uFade4.w
const vec3 uGradeLift = vec3(0.), uGradeGain = vec3(1.);
           

float h13(vec3 p){ p=fract(p*.1031); p+=dot(p,p.zyx+31.32); return fract((p.x+p.y)*p.z); }
float h12(vec2 p){ vec3 q=fract(vec3(p.xyx)*.1031); q+=dot(q,q.yzx+33.33); return fract((q.x+q.y)*q.z); }
float vn3(vec3 p){ vec3 i=floor(p),f=fract(p); f=f*f*(3.-2.*f); return mix(mix(mix(h13(i),h13(i+vec3(1,0,0)),f.x),mix(h13(i+vec3(0,1,0)),h13(i+vec3(1,1,0)),f.x),f.y),mix(mix(h13(i+vec3(0,0,1)),h13(i+vec3(1,0,1)),f.x),mix(h13(i+vec3(0,1,1)),h13(i+vec3(1,1,1)),f.x),f.y),f.z); }
float vn2(vec2 p){ vec2 i=floor(p),f=fract(p); f=f*f*(3.-2.*f); return mix(mix(h12(i),h12(i+vec2(1,0)),f.x),mix(h12(i+vec2(0,1)),h12(i+vec2(1,1)),f.x),f.y); }

/* AgX (Troy Sobotka, Näherung nach Benjamin Wrensch, MIT) */
vec3 agx(vec3 v){ const mat3 M=mat3(.842479062253094,.0423282422610123,.0423756549057051,.0784335999999992,.878468636469772,.0784336,.0792237451477643,.0791661274605434,.879142973793104); v=M*v; v=clamp(log2(max(v,1e-10)),-12.47393,4.026069); v=(v+12.47393)/16.5; vec3 x2=v*v,x4=x2*x2; return 15.5*x4*x2-40.14*x4*v+31.96*x4-6.868*x2*v+.4298*x2+.1191*v-.00232; }
vec3 agxE(vec3 v){ const mat3 M=mat3(1.19687900512017,-.0528968517574562,-.0529716355144438,-.0980208811401368,1.15190312990417,-.0980434501171241,-.0990297440797205,-.0989611768448433,1.15107367264116); return M*v; }
vec3 hdr(vec2 u){ return texture(uSrc,u).rgb; }
void main(){ vec2 c=vUv-.5; float r2=dot(c,c); vec3 col; if(uAb>0.){ vec2 d=c*r2*uAb; col=vec3(hdr(vUv+d).r,hdr(vUv).g,hdr(vUv-d).b); } else col=hdr(vUv);
 vec3 bl=texture(uBloom,vUv).rgb/6.; col=mix(col,bl,uBloomK);
 // Sonnenblende: Beugungsstern + Halo, nur wenn die Sonne sichtbar ist
 if(uSunS.z>0.){ vec2 q=(vUv-uSunS.xy)*vec2(uRes.x/uRes.y,1.); float d=length(q), a=atan(q.y,q.x); float ln=.62+.38*sin(a*2.3+1.1)*sin(a*5.+.6); /* Strahlen verschieden lang */ float st=pow(abs(cos(a*3.+.4)),220.)*.5+pow(abs(cos(a*3.+1.45)),500.)*.5; float g=.00055/(d*d+.0006)*exp(-d*9.)+st*.009*ln/(d+.02)*exp(-d*6.5/ln)+.003*exp(-d*9.); vec2 gh=(vec2(.5)-uSunS.xy); float f=0.; for(int i=0;i<4;i++){ vec2 p=(vUv-(uSunS.xy+gh*(1.25+float(i)*.42)))*vec2(uRes.x/uRes.y,1.); float rr=.018+.022*float(i); f+=smoothstep(rr,rr*.86,length(p))*.0009; } float oc=1.; if(all(lessThan(abs(uSunS.xy-.5),vec2(.5)))){ oc=0.; /* Schiff, Figur und Gelände verdecken die Blendung */ for(int i=0;i<9;i++){ float k=float(i)*2.4; oc+=texture(uDep,uSunS.xy+vec2(cos(k)*uRes.y/uRes.x,sin(k))*.0021*sqrt(float(i))).r<=1e-9?1.:0.; } oc/=9.; } col+=uSunC*(g+f)*uSunS.z*uSunS.w*oc*pow(max(1.,texture(uExp,vec2(.5)).r*uExpK*uSunC.g*.3),-.8); /* lang belichtete Gegenlichtbilder (Saturns Nachtseite) nicht überstrahlen */ }
 col*=texture(uExp,vec2(.5)).r*uExpK; col*=1.-uVig*smoothstep(.12,.72,r2*1.6);
 vec3 x=agx(col); float l=dot(x,vec3(.2126,.7152,.0722)); x=pow(max(x*uGradeGain+uGradeLift*(1.-x),0.),vec3(uCon)); l=dot(x,vec3(.2126,.7152,.0722)); x=l+(x-l)*uSat; x=agxE(x); x=clamp(x,0.,1.);
 float gr=h12(gl_FragCoord.xy+fract(uTime*7.31)*vec2(311.,173.))+h12(gl_FragCoord.xy*1.37+fract(uTime*3.77)*vec2(97.,411.))-1.; x+=gr*uGrain*(1.-l*.6); 
 if(uHurt>0.) x=mix(x,vec3(dot(x,vec3(.33)))*vec3(.6,.1,.05),uHurt*smoothstep(.05,.6,r2));
 x=mix(uFadeCol,x,uFade); o=vec4(x,dot(x,vec3(.299,.587,.114))); }
