shader_type spatial;
render_mode blend_premul_alpha, depth_draw_always, cull_front, fog_disabled, shadows_disabled;
// Skin of the floaters of Jupiter (floater-skin in src/entities/creatures/jup_floater.ts): a film with ribs, pigment and
// veins; through it one sees the lit far wall and the organ that heats the gas. VERTEX = angle, 0 top … 1 mouth. Front
// faces anticlockwise as in three.js (hence cull_front). INSTANCE_CUSTOM: core/Creatures/Floaters.cs.
#define CR_F0 .026
#define CR_ROUGHNESS .42
#define CR_CLOUDS
#include "flesh.gdshaderinc"
#include "floater_shape.gdshaderinc"

uniform sampler2D tDetail : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D tNormal : filter_linear_mipmap_anisotropic, repeat_enable;

varying vec4 vI;
varying vec3 vP;
varying vec3 vAV;
varying vec3 vUx;
varying vec3 vUy;
varying vec3 vUz;
varying float vD;

void vertex() {
	float a = VERTEX.x, v = VERTEX.y, b = crBreath(INSTANCE_CUSTOM, v);
	vec3 p = crShape(INSTANCE_CUSTOM, a, v, b);
	vec3 da = crShape(INSTANCE_CUSTOM, a + .012, v, b) - crShape(INSTANCE_CUSTOM, a - .012, v, b);
	vec3 dv = crShape(INSTANCE_CUSTOM, a, v + .006, b) - crShape(INSTANCE_CUSTOM, a, max(v - .006, .0005), b);
	NORMAL = normalize(cross(dv, da) + vec3(0., v < .004 ? 1. : 0., 0.));
	if (dot(NORMAL, vec3(p.x, p.y * .3, p.z)) < 0.) NORMAL = -NORMAL;
	VERTEX = p;
	vI = INSTANCE_CUSTOM;
	vP = p;
	vAV = vec3(a, v, b);
	mat3 m = mat3(MODELVIEW_MATRIX);
	vD = length(m[0]);
	vUx = m[0] / vD;
	vUy = m[1] / vD;
	vUz = m[2] / vD;
}

// The organ that heats the gas: a lobed dark red mass below the crown, seen as the way through a soft ellipsoid, so that it
// reads the same from every side
struct Organ { float cover; float stays; float q; vec3 fibre; };
Organ organSeen(vec3 P, vec3 rd, float b, float inside) {
	vec3 oc = vec3(0., .15, 0.), os = vec3(.25, .36, .25) * (1. + .05 * b), op = (P - oc) / os, od = rd / os;
	float oa = dot(od, od), tc = max(-dot(op, od) / oa, 0.);
	vec3 K = P + rd * tc - oc;
	float ka = atan(K.z, K.x), kr = length(K.xz), sc = clamp((.37 - K.y) / .74, 0., 1.);
	float lob = 1. + smoothstep(0., .12, kr) * (.20 * sin(ka * 5. + vI.x) * sin(sc * 9. + vI.x * 2.) + .08 * sin(ka * 11. + sc * 17.));
	Organ o;
	o.fibre = .5 * (texture(tDetail, K.xz * 1.6 + vI.x).rgb + texture(tDetail, K.xy * 1.6 + vI.x * .7).rgb);
	lob *= .90 + .40 * (texture(tNormal, K.xy * 1.1 + K.zx * .7 + vI.x).b - .35);
	o.q = length(op + od * tc) / lob;
	float len = 2. * max(1. - o.q * o.q, 0.) * lob / sqrt(oa);
	o.cover = (1. - exp(-9. * len)) * (.72 + .28 * o.fibre.b) * inside * smoothstep(0., .15, tc);
	o.stays = smoothstep(.82, 1., sin(ka * vI.y * .25 + sin(sc * 6.) * .6)) * smoothstep(.03, .14, kr) * exp(-kr * kr / (.55 * .55)) * .4 * inside * (1. - o.cover);
	return o;
}

void crPaint(inout CrSurface s, vec3 view) {
	float a = vAV.x, v = vAV.y, b = vAV.z, R = vD;                          // metres = units * R
	vec3 P = vP, rd = normalize(-view * mat3(vUx, vUy, vUz));               // the ray in the axes of the body
	mat3 toV = mat3(vUx, vUy, vUz);
	vec3 Ta = vec3(-sin(a), 0., cos(a)), Tv = normalize(cross(Ta, vec3(P.x, P.y * .8, P.z) / max(length(P), 1e-3)));
	// Coordinates on the skin in metres, stretched along the ribs
	vec2 m = vec2(v * 2.2 * R, a * R * .62);
	float yr = v < 1. ? cos(v * 2.7175) : -.91;
	yr *= yr < 0. ? .62 + .10 * vI.w : .70;
	float ribs = a * vI.y / 6.28318 + .55 * sin(a * 2. + vI.x * 5.) + .26 * sin(a * 5. + vI.x) + .16 * sin(yr * 4. + a * 3. + vI.x) * smoothstep(.05, .4, v);
	float cell = floor(ribs), f = fract(ribs), hc = crH1(mod(cell, vI.y) + vI.x), ribsW = fwidth(ribs);
	vec3 d1 = texture(tDetail, m / 46. + vI.x).rgb, d2 = texture(tDetail, m / 13. + .3).rgb, d3 = texture(tDetail, m / 3.4).rgb;
	vec3 n1 = texture(tNormal, m / 46. + vI.x).rgb, n2 = texture(tNormal, m / 9.).rgb, n3 = texture(tNormal, m / 150. + .41 * vI.x).rgb;
	float strong = mod(cell + step(.5, f), 2.) < .5 ? 1. : smoothstep(.16, .42, v);   // every second rib starts lower down
	// Crow's feet: wrinkles from the cords of the ribs, tighter when the skin contracts. Finer than a pixel: they fade
	float fr = min(f, 1. - f), wr = exp(-fr * 9.) * (.45 + .8 * b) * smoothstep(.12, .35, v) * strong, wf = fwidth(m.x);
	float cw = cos(m.x * .85 + hc * 40. + 5. * fr) * .32 * (1. - smoothstep(.7, 2., wf)) + .35 * cos(m.x * 2.1 + hc * 90. - 9. * fr) * (1. - smoothstep(.3, .8, wf));
	vec2 nx = (n1.xy + n2.xy - 1.) * vec2(.55) + vec2(cw * wr * .9, 0.);
	s.normal = normalize(s.normal + toV * Tv * nx.x + toV * Ta * nx.y);
	float nv = clamp(abs(dot(s.normal, view)), .04, 1.);
	float cord = (1. - smoothstep(.022, .05 + min(ribsW, .4), fr)) * strong * min(1., .08 / max(ribsW, .02));
	float cord2 = (1. - smoothstep(.006, .03 + ribsW, abs(f - .5))) * .6;
	float hoops = smoothstep(.90, .995, sin(v * 96. + 1.5 * (n1.b - .5) + hc * .8)) * smoothstep(.05, .2, v);
	float cap = sstep(.60, .10, v + .24 * (n3.b - .5) + .05 * (n1.b - .5));           // pigment on the side of the sun
	float freck = smoothstep(.48, .80, n1.b * .45 + n3.b * .62 + .10 * cap) * (.35 + .65 * d3.b);
	// Marks like rays: every second pair of panels has a dark wedge that opens towards the rim, ragged and never quite alike
	float mk = ribs * .5 + .09 * (n3.b - .5) + .03 * (n1.b - .5), mf = abs(fract(mk) - .5), mh = crH1(mod(floor(mk), vI.y * .5) + vI.x * 3.);
	float mw = mix(.03, .34, smoothstep(.18, .86, v)) * (.70 + .5 * mh), aaM = .045 + ribsW * .6;
	float mark = (1. - smoothstep(mw - aaM, mw + aaM, mf)) * mix(1., .45, sstep(.10, 0., mf - mw + .12) * smoothstep(.35, .7, v));
	mark *= smoothstep(.10, .26, v + .1 * (n3.b - .5)) * (1. - smoothstep(.84, .97, v)) * (.75 + .35 * n1.b);
	float veins = pow(d1.r, 1.4) * .5 * smoothstep(.35, .65, n3.b) + d2.r * .35 * (.3 + n1.b);
	float siph = smoothstep(.78, .99, v + .05 * (n1.b - .5));
	float pig = clamp(max(cap * .90, mark * .95) + freck * .50, 0., .92);             // like melanin: stops light from both sides
	// Skin
	vec3 skinC = mix(vec3(.70, .55, .38), vec3(.80, .70, .56), n3.b);
	skinC = mix(skinC, vec3(.72, .60, .48), smoothstep(.55, .95, v) * .7);
	skinC = mix(skinC, vec3(.185, .085, .056), pig);
	skinC = mix(skinC, vec3(.46, .265, .165), clamp(veins * .40, 0., .6));
	skinC = mix(skinC, vec3(.86, .78, .64), clamp(d2.g * .7 + d3.g * .35 * (1. - cap), 0., .7) * (1. - .75 * pig));
	skinC *= .74 + .18 * d3.b + .10 * d2.b - .12 * d3.r;
	skinC = mix(skinC, vec3(.80, .68, .52), cord * .34 + cord2 * .10);
	skinC = mix(skinC, vec3(.58, .44, .33), hoops * .25);
	float fo = sin(a * 9. + 1.6 * sin(a * 2. + vI.x));
	skinC = mix(skinC, mix(vec3(.36, .20, .13), vec3(.58, .42, .30), clamp(.35 + .35 * fo + .4 * d1.b, 0., 1.)), siph);
	float T = (1. - .55 * max(cap, mark)) * (1. - .35 * freck) * (1. - .5 * cord - .2 * cord2) * (1. - .55 * clamp(veins, 0., 1.)) * (1. - .15 * hoops);
	T *= mix(.45, 1., smoothstep(0., .55, nv));                                       // aslant = thicker
	// The far wall through the skin, as if on an ellipsoid
	vec3 form = vec3(1. + .30 * fract(vI.x * 3.7), P.y < 0. ? .66 : .72, 1.), pe = P / form, re = rd / form;
	float tt = max(-2. * dot(pe, re) / dot(re, re), 0.);
	vec3 Q = P + rd * tt, Nq = normalize(Q / (form * form));
	float qa = atan(Q.z, Q.x), qv = acos(clamp(Q.y / .70, -1., 1.)) / 2.72;
	float inside = smoothstep(.02, .5, tt) * (1. - smoothstep(.95, 1.02, v));
	float qd = texture(tNormal, vec2(qv * 2.35, qa * .62) * R / 150. + .41 * vI.x).b, qg = abs(fract(qa * vI.y / 6.28318 + .5) - .5);
	float qcap = sstep(.50, .05, qv + .16 * (qd - .5));
	vec3 wall = mix(vec3(.78, .63, .46), vec3(.50, .28, .14), qcap) * (1. - .26 * exp(-qg * qg * 160.)) * (.75 + .5 * qd);
	Organ o = organSeen(P, rd, b, inside);
	vec3 orgC = mix(vec3(.040, .012, .010), vec3(.17, .070, .045), smoothstep(0., 1., o.q) * .6 + .5 * o.fibre.r);
	float beside = max(o.q - 1., 0.) * 2.1;
	wall *= 1. - .97 * o.cover;
	wall *= mix(vec3(1.), vec3(1., .56, .38), .6 * exp(-beside * beside) * inside);
	wall *= 1. - o.stays;
	s.colour = skinC * mix(1., mix(.55, 1., siph), T * smoothstep(.1, .7, nv));
	s.thin = T * .6 * (1. - .85 * o.cover) * (1. - .6 * pig);
	s.volume = .25;
	s.wrap = .55;
	s.through = vec3(1., .72, .46);
	s.forward = .35;
	s.inner = (wall * .85 + orgC * o.cover * .6) * T * 1.05 * inside * (1. - .72 * pig);
	s.innerN = toV * Nq;
	if (siph > 0.) {   // folds of the siphon: thin wet tissue, light comes through the opposite side
		s.inner = mix(s.inner, vec3(.62, .30, .17) * (.35 + .65 * d2.b) * .55, siph);
		s.thin = mix(s.thin, .24, siph);
		s.innerN = normalize(mix(s.innerN, toV * vec3(-P.x, .4, -P.z), siph));
	}
	s.roughness = mix(.34, .50, cap) + .14 * d2.b + .10 * d3.r;
	// The envelope is a film: clouds shine through where it is thin, its edge and the organ close it
	float clr = T * smoothstep(.12, .75, nv) * (1. - o.cover) * (1. - .6 * o.stays) * (1. - siph) * (.75 + .5 * n3.b) * (1. - .75 * pig);
	s.cover = 1. - .40 * clamp(clr, 0., 1.);
	s.colour *= mix(1., .75, clr) * mix(vec3(1.), mix(vec3(.24, .13, .11), vec3(.42, .27, .22), o.fibre.b), o.cover) * mix(vec3(1.), vec3(.92, .88, 1.), 1. - siph);
	float eN = abs(dot(s.smoothed, view));
	s.cover *= smoothstep(0., 1.5 * fwidth(eN) + 1e-4, eN);   // soft outline without several samples per pixel
}
#include "flesh_body.gdshaderinc"
