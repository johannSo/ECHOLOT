import{t as e}from"./rolldown-runtime-P3Pd_6ND.js";import{$ as t,Ct as n,Q as r,Y as i,Z as a,a as o,at as s,c,dt as l,g as u,l as d,n as f,o as p,ot as m,q as h,r as g,rt as _,s as v,t as y,u as b}from"./index-Dzp57-7B.js";var x=e({JupFloater:()=>w}),S=`
uniform float uTime, uBeat, uVoice;
attribute vec4 aInst; // seed, rib count, breath delay (beats), age 0..1
/** a: azimuth, v: 0 top .. 1 mouth, 1..1.16 siphon. Unit radius. b: breathing */
vec3 crShape(float a, float v, float b, out float lobe){
  float seed = aInst.x, nr = aInst.y;
  float ph = min(v, 1.0) * 3.14159 * 0.865;
  float x = sin(ph), y = cos(ph);
  y = y < 0.0 ? y * (0.62 + 0.10 * aInst.w) : y * 0.70;
  // long folded siphon hanging from the tucked underside, frayed at the lip
  float t = max(v - 1.0, 0.0) / 0.16; float neck = 1.0 - pow(1.0 - t, 2.2);
  float lob = 0.5 + 0.5 * sin(a * 5.0 + 1.2 * sin(a * 2.0 + seed * 4.0));
  y -= t * (0.42 + 0.14 * sin(seed * 3.0)) + t * t * (0.62 * lob * lob + 0.10 * sin(a * 3.0 + seed));
  x -= 0.30 * neck; x += t * t * (0.10 - 0.10 * lob);
  float folds = sin(a * 9.0 + 1.6 * sin(a * 2.0 + seed) + 2.5 * t) + 0.55 * sin(a * 16.0 - 3.0 * t + seed);
  x += (0.020 * smoothstep(0.80, 1.05, v) + 0.030 * t) * folds + 0.022 * t * t * (sin(a * 27.0 + 9.0 * t - uTime * 0.25) + 0.6 * sin(a * 41.0 - 14.0 * t + uTime * 0.18));
  x *= mix(1.0, 1.0 - 0.14 * b, smoothstep(0.85, 1.06, v));                // siphon closes while breathing out
  // panels bulge between the ribs; some are slack
  float rp = a * nr / 6.28318 + 0.55 * sin(a * 2.0 + seed * 5.0) + 0.26 * sin(a * 5.0 + seed) + 0.16 * sin(y * 4.0 + a * 3.0 + seed) * smoothstep(0.05, 0.4, v), cell = floor(rp), f = fract(rp);
  float slack = 0.6 + 0.8 * fract(sin((mod(cell, nr) + seed * 13.0) * 12.9898) * 43758.5);
  lobe = pow(sin(f * 3.14159), 0.7);
  float amp = (0.024 + 0.012 * b) * slack * smoothstep(0.0, 0.25, v) * (1.0 - smoothstep(0.75, 1.0, v));
  x += amp * (lobe - 0.7) * (0.35 + x);
  // growth is never perfectly round
  float lb = 0.5 + 0.5 * sin(a * (3.0 + floor(fract(seed * 1.7) * 3.0)) + seed * 2.0 + y * 1.1); x *= 0.95 + 0.13 * lb * smoothstep(0.03, 0.45, v) * (1.0 - 0.6 * smoothstep(0.7, 1.0, v)); // drei bis fünf große Gaskammern statt einer Kugel
  x *= 1.0 + 0.035 * sin(a * 2.0 + seed * 7.0) + 0.02 * sin(a * 3.0 - seed * 3.0 + y * 2.5) + 0.012 * sin(y * 9.0 + seed);
  x *= 1.0 - 0.034 * b * sin(min(v, 1.0) * 3.14159);
  y *= 1.0 + 0.016 * b;
  vec3 p = vec3(cos(a) * x, y, sin(a) * x);
  float dr = y < -0.55 ? (y + 0.55) : 0.0; p.x += 0.16 * dr * sin(uTime * 0.11 + seed) ; p.z += 0.14 * dr * cos(uTime * 0.09 + seed * 2.0);
  p.x *= 1.0 + 0.30 * fract(seed * 3.7); p.y += 0.10 * p.x * sin(seed * 11.0) * smoothstep(-0.9, 0.2, y); // elongated, slightly lopsided
  p.x += 0.07 * (y * y) * sin(seed * 5.0) + 0.02 * sin(uTime * 0.05 + seed); p.z += 0.06 * (y * y) * cos(seed * 9.0);
  return p;
}
float crBreath(float v){ return crPulse(uBeat - aInst.z - v * 0.10) * uVoice; }
#ifdef USE_INSTANCING
#define CRMV (modelViewMatrix * instanceMatrix)
#else
#define CRMV modelViewMatrix
#endif
`,C=`uniform sampler2D tDetail, tNormal; uniform float uTime, uBeat;`,w=class e{object=new i;medium;herd=[];hi;lo;arms;sink;u={uTime:{value:0},uBeat:{value:0},uVoice:{value:1},uResY:{value:1080},uPlayer:{value:new n},uBox:{value:500}};disposables=[];static async load(t,n,r={}){let[i,a]=await Promise.all([c(t+`flesh_detail.webp`),c(t+`flesh_normal.webp`)]);return new e(i,a,r)}constructor(e,i,s){this.object.name=`jup_floater`,this.medium=s.medium??d();let c=g(s.seed??4),l=s.herd?.length??s.count??7,h=s.spread??520,b=s.height??220;for(let e=0;e<l;e++){let t=new n,r=0;if(s.herd)t=s.herd[e].position.clone(),r=s.herd[e].diameter;else for(let n=0;n<40;n++){r=_.lerp(s.minSize??60,s.maxSize??200,e===0?.8:c()**1.4);let n=c()*6.283,i=e===0?0:Math.sqrt(.08+.92*c())*h;if(t.set(Math.cos(n)*i,(c()-.5)*b,Math.sin(n)*i),this.herd.every(e=>e.position.distanceTo(t)>(e.diameter+r)*.85))break}this.herd.push({position:t,diameter:r,yaw:c()*6.283,seed:c()*10,ribs:18+Math.floor(c()*5)*2,delay:e===0?0:.05*c(),age:_.clamp((r-60)/140,0,1)})}let x=(e,t,n)=>{let r=new o({position:3});r.grid(e,t+n,(e,r,i,a)=>({position:[e*Math.PI*2,a<=t?a/t:1+.16*((a-t)/n),0]}));let i=r.build(),a=e*t*6;return i.addGroup(0,a,0),i.addGroup(a,i.getIndex().count-a,1),i},w=x(256,60,18),T=x(128,28,8),E={...this.u,tDetail:{value:e},tNormal:{value:i}},D=v({name:`floater-skin`,uniforms:E,transparent:!0,depthWrite:!0,f0:.026,roughness:.42,side:0,vertexPars:u(1)+S+`varying vec4 vI; varying vec3 vP, vPd, vUx, vUy, vUz; varying vec3 vAV; varying float vD;`,vertexMain:`
        float a = position.x, v = position.y, l, l2; float b = crBreath(v);
        crPos = crShape(a, v, b, l);
        vec3 da = crShape(a + 0.012, v, b, l2) - crShape(a - 0.012, v, b, l2);
        vec3 dv = crShape(a, v + 0.006, b, l2) - crShape(a, max(v - 0.006, 0.0005), b, l2);
        crNormal = normalize(cross(dv, da) + vec3(0.0, v < 0.004 ? 1.0 : 0.0, 0.0));
        if (dot(crNormal, vec3(crPos.x, crPos.y * 0.3, crPos.z)) < 0.0) crNormal = -crNormal;
        vI = aInst; vP = crPos; vAV = vec3(a, v, b);
        mat3 m = mat3(CRMV); vD = length(m[0]); m /= vD; vUx = m[0]; vUy = m[1]; vUz = m[2];`,fragmentPars:C+p+`varying vec4 vI; varying vec3 vP, vPd, vUx, vUy, vUz; varying vec3 vAV; varying float vD;
        `,fragmentMain:`
        float a = vAV.x, v = vAV.y, b = vAV.z; vec3 P = vP; float R = vD;             // metres = unit * R
        mat3 toV = mat3(vUx, vUy, vUz); vec3 rd = normalize(-crV * toV);                 // view ray in body axes
        float rxz = length(P.xz);
        vec3 Ta = vec3(-sin(a), 0.0, cos(a)), Tv = normalize(cross(Ta, vec3(P.x, P.y * 0.8, P.z) / max(length(P), 1e-3)));
        // metric skin coordinates, stretched along the ribs
        float arcs = max(rxz, 0.12) * R;
        vec2 m = vec2(v * 2.2 * R, a * R * 0.62);
        float yr = v < 1.0 ? cos(v * 2.7175) : -0.91; yr *= yr < 0.0 ? 0.62 + 0.10 * vI.w : 0.70; float warp = 0.16 * sin(yr * 4.0 + a * 3.0 + vI.x) * smoothstep(0.05, 0.4, v);
        float ribs = a * vI.y / 6.28318 + 0.55 * sin(a * 2.0 + vI.x * 5.0) + 0.26 * sin(a * 5.0 + vI.x) + warp; float cell = floor(ribs), f = fract(ribs); float hc = crH1(mod(cell, vI.y) + vI.x);
        vec3 d1 = texture2D(tDetail, m / 46.0 + vI.x).rgb, d2 = texture2D(tDetail, m / 13.0 + 0.3).rgb, d3 = texture2D(tDetail, m / 3.4).rgb;
        vec3 n1 = texture2D(tNormal, m / 46.0 + vI.x).rgb, n2 = texture2D(tNormal, m / 9.0).rgb, n3 = texture2D(tNormal, m / 150.0 + 0.41 * vI.x).rgb;
        float strong = mod(cell + step(0.5, f), 2.0) < 0.5 ? 1.0 : smoothstep(0.16, 0.42, v); // every second rib starts lower down
        // crow's feet: wrinkles radiating from the rib cords, tighter when the skin contracts
        float fr = min(f, 1.0 - f); float wr = exp(-fr * 9.0) * (0.45 + 0.8 * b) * smoothstep(0.12, 0.35, v) * strong;
        float wav = sin(m.x * 0.85 + hc * 40.0 + 5.0 * fr) + 0.6 * sin(m.x * 2.1 + hc * 90.0 - 9.0 * fr);
        float wf = fwidth(m.x), cw = cos(m.x * 0.85 + hc * 40.0 + 5.0 * fr) * 0.32 * (1.0 - smoothstep(0.7, 2.0, wf)) + 0.35 * cos(m.x * 2.1 + hc * 90.0 - 9.0 * fr) * (1.0 - smoothstep(0.3, 0.8, wf)); // finer than a pixel: fade
        vec2 nx = (n1.xy + n2.xy - 1.0) * vec2(0.55) + vec2(cw * wr * 0.9, 0.0);
        vec3 vTa = toV * Ta, vTv = toV * Tv; normal = normalize(normal + vTv * nx.x + vTa * nx.y); crNV = clamp(abs(dot(normal, crV)), 0.04, 1.0);
        float cord; { float g = min(f, 1.0 - f), w = fwidth(ribs); cord = (1.0 - smoothstep(0.022, 0.05 + min(w, 0.4), g)) * strong * min(1.0, 0.08 / max(w, 0.02)); } float cord2 = 0.0;
        { float g = abs(f - 0.5); cord2 = (1.0 - smoothstep(0.006, 0.03 + fwidth(ribs), g)) * 0.6; }
        float hoops = smoothstep(0.90, 0.995, sin(v * 96.0 + 1.5 * (n1.b - 0.5) + hc * 0.8)) * smoothstep(0.05, 0.2, v);
        float cap = smoothstep(0.60, 0.10, v + 0.24 * (n3.b - 0.5) + 0.05 * (n1.b - 0.5));               // sun-facing pigment
        float freck = smoothstep(0.48, 0.80, n1.b * 0.45 + n3.b * 0.62 + 0.10 * cap) * (0.35 + 0.65 * d3.b);
        // radiating marks: every second pair of panels carries a dark wedge that opens towards the rim (as in compass jellies), ragged and never quite alike
        float mk = ribs * 0.5 + 0.09 * (n3.b - 0.5) + 0.03 * (n1.b - 0.5), mf = abs(fract(mk) - 0.5), mh = crH1(mod(floor(mk), vI.y * 0.5) + vI.x * 3.0);
        float mw = mix(0.03, 0.34, smoothstep(0.18, 0.86, v)) * (0.70 + 0.5 * mh), aaM = 0.045 + fwidth(ribs) * 0.6;
        float mark = (1.0 - smoothstep(mw - aaM, mw + aaM, mf)) * mix(1.0, 0.45, smoothstep(0.10, 0.0, mf - mw + 0.12) * smoothstep(0.35, 0.7, v)) * smoothstep(0.10, 0.26, v + 0.1 * (n3.b - 0.5)) * (1.0 - smoothstep(0.84, 0.97, v)) * (0.75 + 0.35 * n1.b);
        float veins = pow(d1.r, 1.4) * 0.5 * smoothstep(0.35, 0.65, n3.b) + d2.r * 0.35 * (0.3 + n1.b);
        float siph = smoothstep(0.78, 0.99, v + 0.05 * (n1.b - 0.5));
        float pig = clamp(max(cap * 0.90, mark * 0.95) + freck * 0.50, 0.0, 0.92);                      // melanin-like: blocks light from both sides
        // ---- skin
        vec3 skinC = mix(vec3(0.70, 0.55, 0.38), vec3(0.80, 0.70, 0.56), n3.b);
        skinC = mix(skinC, vec3(0.72, 0.60, 0.48), smoothstep(0.55, 0.95, v) * 0.7);
        skinC = mix(skinC, vec3(0.185, 0.085, 0.056), pig);
        skinC = mix(skinC, vec3(0.46, 0.265, 0.165), clamp(veins * 0.40, 0.0, 0.6));
        skinC = mix(skinC, vec3(0.86, 0.78, 0.64), clamp(d2.g * 0.7 + d3.g * 0.35 * (1.0 - cap), 0.0, 0.7) * (1.0 - 0.75 * pig));
        skinC *= 0.74 + 0.18 * d3.b + 0.10 * d2.b - 0.12 * d3.r;
        skinC = mix(skinC, vec3(0.80, 0.68, 0.52), cord * 0.34 + cord2 * 0.10); skinC = mix(skinC, vec3(0.58, 0.44, 0.33), hoops * 0.25);
        { float fo = sin(a * 9.0 + 1.6 * sin(a * 2.0 + vI.x)); skinC = mix(skinC, mix(vec3(0.36, 0.20, 0.13), vec3(0.58, 0.42, 0.30), clamp(0.35 + 0.35 * fo + 0.4 * d1.b, 0.0, 1.0)), siph); }
        float T = (1.0 - 0.55 * max(cap, mark)) * (1.0 - 0.35 * freck) * (1.0 - 0.5 * cord - 0.2 * cord2) * (1.0 - 0.55 * clamp(veins, 0.0, 1.0)) * (1.0 - 0.15 * hoops);
        T *= mix(0.45, 1.0, smoothstep(0.0, 0.55, crNV));                                                  // oblique = thicker
        // ---- far wall seen through the skin (ellipsoid approximation)
        vec3 E = vec3(1.0 + 0.30 * fract(vI.x * 3.7), P.y < 0.0 ? 0.66 : 0.72, 1.0); vec3 pe = P / E, re = rd / E; float A = dot(re, re), B = dot(pe, re);
        float tt = max(-2.0 * B / A, 0.0); vec3 Q = P + rd * tt; vec3 Nq = normalize(Q / (E * E));
        float qa = atan(Q.z, Q.x), qv = acos(clamp(Q.y / 0.70, -1.0, 1.0)) / 2.72;
        float inside = smoothstep(0.02, 0.5, tt) * (1.0 - smoothstep(0.95, 1.02, v));
        vec3 qd = texture2D(tNormal, vec2(qv * 2.35, qa * 0.62) * R / 150.0 + 0.41 * vI.x).rgb;
        float qrib; { float g = abs(fract(qa * vI.y / 6.28318 + 0.5) - 0.5); qrib = 1.0 - 0.26 * exp(-g * g * 160.0); }
        float qcap = smoothstep(0.50, 0.05, qv + 0.16 * (qd.b - 0.5));
        vec3 wall = mix(vec3(0.78, 0.63, 0.46), vec3(0.50, 0.28, 0.14), qcap) * qrib * (0.75 + 0.5 * qd.b);
        // ---- heating organ: lobed dark-red mass below the crown, seen as path length through a soft ellipsoid (reads the same from every side)
        vec3 oc = vec3(0.0, 0.15, 0.0), os = vec3(0.25, 0.36, 0.25) * (1.0 + 0.05 * b), op = (P - oc) / os, od = rd / os;
        float oa = dot(od, od), tc = max(-dot(op, od) / oa, 0.0); vec3 K = P + rd * tc - oc;
        float ka = atan(K.z, K.x), kr = length(K.xz), sc = clamp((0.37 - K.y) / 0.74, 0.0, 1.0);
        float lob = 1.0 + smoothstep(0.0, 0.12, kr) * (0.20 * sin(ka * 5.0 + vI.x) * sin(sc * 9.0 + vI.x * 2.0) + 0.08 * sin(ka * 11.0 + sc * 17.0));
        vec3 of = 0.5 * (texture2D(tDetail, K.xz * 1.6 + vI.x).rgb + texture2D(tDetail, K.xy * 1.6 + vI.x * 0.7).rgb), on = texture2D(tNormal, K.xy * 1.1 + K.zx * 0.7 + vI.x).rgb;
        lob *= 0.90 + 0.40 * (on.b - 0.35); float q = length(op + od * tc) / lob, len = 2.0 * max(1.0 - q * q, 0.0) * lob / sqrt(oa);
        float organ = (1.0 - exp(-9.0 * len)) * (0.72 + 0.28 * of.b); organ *= inside * smoothstep(0.0, 0.15, tc);
        float stays = smoothstep(0.82, 1.0, sin(ka * vI.y * 0.25 + sin(sc * 6.0) * 0.6)) * smoothstep(0.03, 0.14, kr) * exp(-pow(kr / 0.55, 2.0)) * 0.4 * inside * (1.0 - organ);
        vec3 orgC = mix(vec3(0.040, 0.012, 0.010), vec3(0.17, 0.070, 0.045), smoothstep(0.0, 1.0, q) * 0.6 + 0.5 * of.r);
        wall *= 1.0 - 0.97 * organ; wall *= mix(vec3(1.0), vec3(1.0, 0.56, 0.38), 0.6 * exp(-pow(max(q - 1.0, 0.0) * 2.1, 2.0)) * inside); wall *= 1.0 - stays;
        diffuseColor.rgb = skinC * mix(1.0, mix(0.55, 1.0, siph), T * smoothstep(0.1, 0.7, crNV));
        cr.thin = T * 0.6 * (1.0 - 0.85 * organ) * (1.0 - 0.6 * pig); cr.volume = 0.25; cr.wrap = 0.55; cr.through = vec3(1.0, 0.72, 0.46); cr.forward = 0.35;
        cr.inner = (wall * 0.85 + orgC * organ * 0.6) * T * 1.05 * inside * (1.0 - 0.72 * pig); cr.innerN = toV * Nq;
        // siphon folds: thin wet tissue, light arrives through the opposite side
        if (siph > 0.0) { cr.inner = mix(cr.inner, vec3(0.62, 0.30, 0.17) * (0.35 + 0.65 * d2.b) * 0.55, siph); cr.thin = mix(cr.thin, 0.24, siph); cr.innerN = normalize(mix(cr.innerN, toV * vec3(-P.x, 0.4, -P.z), siph)); }
        roughnessFactor = mix(0.34, 0.50, cap) + 0.14 * d2.b + 0.10 * d3.r;
        // the envelope is a film: clouds shine through where it is thin, the limb and the organ close it
        float clr = T * smoothstep(0.12, 0.75, crNV) * (1.0 - organ) * (1.0 - 0.6 * stays) * (1.0 - siph) * (0.75 + 0.5 * n3.b) * (1.0 - 0.75 * pig); diffuseColor.a = 1.0 - 0.40 * clamp(clr, 0.0, 1.0); diffuseColor.rgb *= mix(1.0, 0.75, clr) * mix(vec3(1.0), mix(vec3(0.24, 0.13, 0.11), vec3(0.42, 0.27, 0.22), of.b), organ) * mix(vec3(1.0), vec3(0.92, 0.88, 1.0), 1.0 - siph);
        { float eN = abs(dot(normalize(nonPerturbedNormal), crV)); diffuseColor.a *= smoothstep(0.0, 1.5 * fwidth(eN) + 1e-4, eN); } // the overlay target has no MSAA: soften the outline here`},this.medium),O=v({name:`floater-siphon`,uniforms:E,transparent:!0,depthWrite:!1,side:2,f0:.012,roughness:.5,vertexPars:u(1)+S+`varying vec4 vI; varying vec3 vP, vAV, vUx, vUy, vUz; varying float vD;`,vertexMain:`
        float a = position.x, v = position.y, l; float b = crBreath(v);
        crPos = crShape(a, v, b, l); vec3 da = crShape(a + 0.008, v, b, l) - crShape(a - 0.008, v, b, l), dv = crShape(a, v + 0.004, b, l) - crShape(a, v - 0.004, b, l);
        crNormal = normalize(cross(dv, da)); vI = aInst; vP = crPos; vAV = vec3(a, (v - 1.0) / 0.16, b);
        mat3 m = mat3(CRMV); vD = length(m[0]); m /= vD; vUx = m[0]; vUy = m[1]; vUz = m[2];`,fragmentPars:C+p+`varying vec4 vI; varying vec3 vP, vAV, vUx, vUy, vUz; varying float vD;`,fragmentMain:`
        float a = vAV.x, t = vAV.y; vec2 m = vec2(t * 0.95, a * 0.24) * vD;
        vec3 d1 = texture2D(tDetail, m / 30.0 + vI.x).rgb, d2 = texture2D(tDetail, m / 8.0).rgb, n1 = texture2D(tNormal, m / 14.0).rgb;
        vec3 Ta = mat3(vUx, vUy, vUz) * vec3(-sin(a), 0.0, cos(a)); normal = normalize(normal + Ta * (n1.y - 0.5) * 0.7 + vUy * (n1.x - 0.5) * 0.5); crNV = clamp(abs(dot(normal, crV)), 0.05, 1.0);
        float fold = 0.5 + 0.5 * sin(a * 9.0 + 1.6 * sin(a * 2.0 + vI.x) + 2.5 * t);
        float lip = t + 0.05 * (crN2(vec2(a * 14.0, vI.x)) - 0.5); float edge = smoothstep(0.90, 0.985, lip);
        float tau = (0.55 * (1.0 - t) * (1.0 - t) + 0.10 + 0.10 * n1.b) / (0.22 + crNV) + d1.b * d1.b * 0.55 + d2.b * d2.b * 0.25 + d1.r * 0.30 * (1.0 - 0.6 * t) + fold * 0.22 * (1.0 - 0.5 * t) + edge * 0.5;
        tau = mix(5.0, tau, smoothstep(0.02, 0.62, t)); tau += 0.25 * (1.0 - t);
        vec3 col = mix(vec3(0.34, 0.18, 0.12), vec3(0.60, 0.44, 0.32), clamp(0.15 + 0.55 * t + 0.5 * d1.b, 0.0, 1.0)); col = mix(col, vec3(0.72, 0.56, 0.42), edge * 0.5 + d2.g * 0.4);
        diffuseColor.rgb = col; diffuseColor.a = (1.0 - exp(-tau)) * (1.0 - smoothstep(0.985, 1.0, lip));
        cr.thin = 0.24; cr.volume = 0.4; cr.forward = 0.08; cr.wrap = 0.4; cr.through = vec3(1.0, 0.70, 0.48);`},this.medium);this.disposables.push(O),this.hi=new t(w,[D,O],2),this.lo=new t(T,[D,O],l),this.hi.renderOrder=this.lo.renderOrder=1;for(let[e,t]of[[this.hi,2],[this.lo,l]])e.geometry.setAttribute(`aInst`,new a(new Float32Array(t*4),4));let k=new o({position:3,aA:4});for(let e=0;e<62;e++){let t=e<9,n=t?e/9*6.283+(c()-.5)*.4:c()*6.283,r=t?1.5+1.1*c():.5+2.3*c()**1.6,i=t?.052:.0016+.0022*c(),a=c(),o=k.count;for(let e=0;e<=40;e++)for(let o=-1;o<=1;o+=2)k.vert({position:[n,e/40,o],aA:[r,i,a,+!!t]});for(let e=0;e<40;e++){let t=o+e*2;k.idx.push(t,t+1,t+2,t+1,t+3,t+2)}}let A=k.build();A.setAttribute(`aInst`,new a(new Float32Array(l*4),4));let j=v({name:`floater-arms`,uniforms:E,transparent:!0,depthWrite:!1,side:2,f0:.006,roughness:.8,vertexPars:u(1)+S+y+`attribute vec4 aA; varying vec4 vA; varying vec3 vH; varying float vCov;
        vec3 strand(float az, float t){
          float l; vec3 root = crShape(az, aA.w > 0.5 ? 0.985 : (aA.z < 0.45 ? 1.13 : 0.985 + 0.05 * fract(aA.z * 17.0)), 0.0, l) * vec3(0.98, 0.995, 0.98); float s = t * aA.x; float w = 1.0 - exp(-s * 1.4);
          float lag = uTime * 0.16 - s * 1.5 + aInst.x * 3.0;                         // slow wave running down
          float pull = crPulse(uBeat - aInst.z - 0.16 - s * 0.22) * uVoice;
          vec3 p = root + vec3(cos(az), 0.0, sin(az)) * (0.10 * w + 0.10 * s * aA.z) ;
          p.y -= s * (1.0 - 0.018 * pull);
          p.x += w * (0.20 * sin(lag) + 0.07 * sin(lag * 2.3 + aA.z * 20.0)) + 0.030 * s * sin(s * 5.0 - uTime * 0.23 + aA.z * 50.0);
          p.z += w * (0.16 * cos(lag * 0.83 + 1.0) + 0.07 * sin(lag * 1.9 + aA.z * 31.0)) + 0.030 * s * cos(s * 4.3 - uTime * 0.2 + aA.z * 70.0);
          return p; }`,vertexMain:`
        vec3 p0 = strand(position.x, position.y), p1 = strand(position.x, position.y + 0.012);
        float t = position.y; float rad = aA.y * (aA.w > 0.5 ? (1.0 - 0.7 * t) * (0.35 + 0.65 * smoothstep(0.0, 0.2, t)) : 1.25 * (1.0 - 0.8 * t));
        crPos = crHair(p0, p1 - p0, position.z, rad, vCov, crNormal); vA = aA; vH = vec3(position.z, t * aA.x, t);`,fragmentPars:C+p+`varying vec4 vA; varying vec3 vH; varying float vCov;`,fragmentMain:`
        float x = vH.x, s = vH.y; float al; vec3 col;
        if (vA.w > 0.5) { // arm: muscular cord with hundreds of fine side threads
          float ax = abs(x); float wx = fwidth(x); float cw = 0.055 + 0.015 * sin(s * 90.0); float cordA = (1.0 - smoothstep(cw, max(cw * 1.4, cw + wx * 1.2), ax)) * min(1.0, cw * 2.2 / max(wx, 0.001));
          float k = s * 130.0 + ax * 5.0 * (0.6 + vA.z) + vA.z * 40.0; float id = floor(k); float th = abs(fract(k) - 0.5) * 2.0;
          float lenT = 0.45 + 0.55 * crH1(id + step(0.0, x) * 57.0); float aa = clamp(fwidth(k) * 1.5, 0.0, 1.0);
          float threads = mix(smoothstep(0.62, 0.95, th), 0.24, aa) * (1.0 - smoothstep(lenT * 0.75, lenT, ax));
          al = max(cordA * 0.96, threads * 0.58 * (1.0 - ax)) ; col = mix(vec3(0.42, 0.20, 0.14), vec3(0.24, 0.060, 0.045), cordA * (0.5 + 0.5 * sin(s * 46.0)));
        } else { al = 0.9 * (1.0 - 0.4 * x * x); col = mix(vec3(0.24, 0.085, 0.060), vec3(0.42, 0.26, 0.18), vH.z); }
        diffuseColor.rgb = col; diffuseColor.a = al * vCov * (1.0 - smoothstep(0.75, 1.0, vH.z)) * smoothstep(0.0, 0.02, vH.z);
        cr.thin = 0.5; cr.volume = 0.6; cr.forward = 0.15; cr.through = vec3(1.0, 0.80, 0.62);`},this.medium);this.arms=new t(A,j,l),this.arms.renderOrder=2,f(this.arms,this.u.uResY);let M=s.sinkers??700;this.u.uBox.value=s.sinkerBox??420;let N=new r;{let e=new o({position:3,normal:3});e.grid(8,4,(e,t)=>{let n=e*6.2832,r=Math.sin(t*Math.PI),i=Math.cos(t*Math.PI);return{position:[Math.cos(n)*r,i*.12+.22*r*r*Math.cos(n)*Math.cos(n),Math.sin(n)*r*.55],normal:[Math.cos(n)*r*.12,i,Math.sin(n)*r*.2]}},!0);let t=e.build();N.setAttribute(`position`,t.getAttribute(`position`)),N.setAttribute(`normal`,t.getAttribute(`normal`)),N.setIndex(t.getIndex());let n=new Float32Array(M*4);for(let e=0;e<M*4;e++)n[e]=c();N.setAttribute(`aS`,new a(n,4)),N.instanceCount=M}let P=v({name:`floater-sinker`,uniforms:E,transparent:!0,depthWrite:!1,side:2,f0:.03,roughness:.45,vertexPars:`uniform float uTime, uBox, uResY; uniform vec3 uPlayer; attribute vec4 aS; varying float vFade; varying float vEdge;
        mat3 rot(vec3 e){ vec3 c = cos(e), s = sin(e); return mat3(c.y*c.z, c.y*s.z, -s.y, s.x*s.y*c.z-c.x*s.z, s.x*s.y*s.z+c.x*c.z, s.x*c.y, c.x*s.y*c.z+s.x*s.z, c.x*s.y*s.z-s.x*c.z, c.x*c.y); }`,vertexMain:`
        float sz = mix(0.12, 0.55, pow(aS.w, 3.0)); float sp = 3.0 + 5.0 * aS.x + 2.0 * aS.w; float T = uTime + aS.y * 100.0;
        vec3 q = aS.xyz * uBox; q.y -= T * sp; q.x += T * 1.6 * (aS.z - 0.3) + 3.0 * sin(T * 0.9 + aS.x * 30.0); q.z += T * 1.1 * (aS.y - 0.5) + 3.0 * cos(T * 0.7 + aS.z * 30.0);
        q = mod(q - uPlayer + 0.5 * uBox, uBox) - 0.5 * uBox;
        float d = length(q); vFade = (1.0 - smoothstep(0.36, 0.5, d / uBox)) * smoothstep(8.0, 20.0, d);
        float px = d * 2.0 / (projectionMatrix[1][1] * uResY); float k = max(sz, px * 0.7); vFade *= min(1.0, sz * sz / (k * k));
        mat3 M = rot(vec3(0.7 * sin(T * 2.2), T * (0.8 + aS.x), 0.8 * cos(T * 1.9 + aS.z * 9.0)));
        crPos = uPlayer + q + M * position * k; crNormal = normalize(M * normal); vEdge = length(position.xz);`,fragmentPars:`varying float vFade; varying float vEdge;`,fragmentMain:`diffuseColor.rgb = mix(vec3(0.17, 0.105, 0.075), vec3(0.58, 0.47, 0.36), smoothstep(0.4, 1.0, vEdge)); diffuseColor.a = vFade * mix(0.95, 0.5, vEdge * vEdge); cr.thin = 0.8; cr.through = vec3(1.0, 0.78, 0.58);`},this.medium);this.sink=new m(N,P),this.sink.renderOrder=3,this.sink.frustumCulled=!1,f(this.sink,this.u.uResY),this.disposables.push(w,T,A,N,D,j,P,e,i),this.object.add(this.hi,this.lo,this.arms,this.sink),this.update(0,{time:0,pulse:0,beatPhase:0,playerPos:new n,lampPos:new n,lampDir:new n,lampOn:!1})}m=new s;q=new l;e=new h;p=new n;s=new n;update(e,t){let n=t.time;this.u.uTime.value=n,this.u.uBeat.value=t.beatPhase,this.u.uVoice.value=t.mood===`silent`?.15:1,this.u.uPlayer.value.copy(t.playerPos);let r=this.herd,i=r.length,a=this.p,o=this.order,s=this.dist,c=0,l=0,u=0;if(o.length!==i){o.length=0;for(let e=0;e<i;e++)o.push(e)}for(let e=0;e<i;e++)s[e]=r[e].position.distanceTo(t.playerPos);for(let e=1;e<i;e++){let t=o[e],n=e-1;for(;n>=0&&s[o[n]]<s[t];)o[n+1]=o[n],n--;o[n+1]=t}let d=-1,f=-1;for(let e=0;e<i;e++){let t=s[e]/r[e].diameter;t>7||(d<0||t<s[d]/r[d].diameter?(f=d,d=e):(f<0||t<s[f]/r[f].diameter)&&(f=e))}for(let e of o){let t=r[e],i=t.seed;a.copy(t.position),a.y+=5*Math.sin(n*.045+i*2),a.x+=6*Math.sin(n*.031+i),a.z+=6*Math.cos(n*.027+i*3),this.q.setFromEuler(this.e.set(.05*Math.sin(n*.06+i),t.yaw+n*.004,.05*Math.cos(n*.05+i*1.7))),this.m.compose(a,this.q,this.s.setScalar(t.diameter/2)),e===d||e===f?this.put(this.hi,c++,t):this.put(this.lo,l++,t),this.put(this.arms,e,t),u=Math.max(u,a.length()+t.diameter*2.5)}this.hi.count=c,this.lo.count=l,this.hi.visible=c>0,this.lo.visible=l>0;for(let e of[this.hi,this.lo,this.arms])e.instanceMatrix.needsUpdate=!0,e.geometry.getAttribute(`aInst`).needsUpdate=!0,b(e,T,u)}order=[];dist=[];put(e,t,n){e.setMatrixAt(t,this.m),e.geometry.getAttribute(`aInst`).setXYZW(t,n.seed,n.ribs,n.delay,n.age)}dispose(){this.object.removeFromParent(),this.hi.dispose(),this.lo.dispose(),this.arms.dispose();for(let e of this.disposables)e.dispose()}},T=new n;export{x as t};