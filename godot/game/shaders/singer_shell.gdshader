shader_type spatial;
render_mode blend_premul_alpha, depth_draw_always, cull_front, fog_disabled, shadows_disabled;
// Skin of the singers: gelatine with fibres, rings of muscle and rows of pores; the red organs shine through.
#define CR_F0 .006
#define CR_ROUGHNESS .42
#include "singer.gdshaderinc"

varying vec3 vT;
varying vec3 vB;
varying vec3 vUp;
varying vec4 vS;      // around, along, half width and height of the section
varying flat vec2 vLook;   // seed, glow
varying float vR;

void vertex() {
	vec4 look = crBodyRow(32);
	vec3 q = VERTEX;
	float s = q.z, around = UV.x;
	vR = length(q.xy);
	q.xy *= 1. - .018 * crPulse(wBeat() - s * .3) + .01 * sin(look.x * .5 - s * 9.);
	CrFrame f = crSpine(s, look.y);
	vec3 n = normalize(f.R * NORMAL.x + f.U * NORMAL.y + f.F * NORMAL.z);
	VERTEX = f.P + (f.R * q.x + f.U * q.y) * look.y;
	NORMAL = n;
	mat3 toView = mat3(MODELVIEW_MATRIX);
	vT = toView * f.F;
	vB = toView * normalize(cross(n, f.F));
	vUp = toView * f.U;
	vS = vec4(around, s, q.xy);
	vLook = vec2(look.z, crBodyRow(33).x);
}

void crPaint(inout CrSurface s, vec3 view) {
	vec3 T = normalize(vT), B = normalize(vB);
	// Along the body in m, around it three repeats without a seam
	vec2 m = vec2(vS.y * CR_LENGTH, vS.x * 3.), par = vec2(dot(view, T), -dot(view, B) * .8) / max(s.nv, .35), u1 = m * vec2(.8, 1.) + vLook.x;
	vec3 d1 = texture(tDetail, u1).rgb, d2 = texture(tDetail, (u1 - par * .035) * 1.7 + .37).rgb;   // the second layer of fibres lies deeper
	vec3 d3 = texture(tDetail, u1 * 4.).rgb, nm = texture(tNormal, u1).rgb, nm2 = texture(tNormal, u1 * 3.).rgb;
	float blotch = nm.b;
	vec2 nxy = (nm.xy + nm2.xy - 1.) * .55;
	// Rings of muscle
	float ringP = m.x * 5.2 + (blotch - .5) * 1.6, ring = pow(.5 + .5 * sin(ringP * 6.2832), 6.);
	nxy.x += .14 * cos(ringP * 6.2832);
	s.normal = normalize(s.normal + T * nxy.x + B * nxy.y);
	s.nv = clamp(abs(dot(s.normal, view)), .05, 1.);
	float head = 1. - smoothstep(0., .09, vS.y), dorsal = .5 + .5 * cos(vS.x * 6.2832);
	float fibre = pow(d1.b, 1.5) * .6 + pow(d2.b, 1.5) * .45, path = 1. / (.12 + s.nv);
	float tau = (.016 + .026 * blotch + .030 * dorsal * dorsal) * path * path * .8;
	tau += fibre * .20 * path * (.4 + blotch) + ring * .035 * path * blotch * 2. + d2.r * .045 + d1.r * d1.r * .05 + d3.b * d3.b * .05 * path;
	tau += head * .14 * path;
	// Lateral lines: rows of pores that feel electric fields
	float rows = 0., ry = abs(vS.x - .5);
	for (int k = 0; k < 3; k++) {
		float dy = (ry - .12 - .105 * float(k)) * 6.28 * vR, px = m.x * 6. + float(k) * .37, ix = floor(px), dx = (fract(px) - .5) / 6.;
		float rr = .010 + .006 * crH1(ix + float(k) * 31.);
		rows += sstep(rr, rr * .45, length(vec2(dx, dy)));
	}
	float gran = smoothstep(.22, .6, d1.g) + .6 * smoothstep(.3, .7, d3.g) * smoothstep(.35, .65, blotch);
	vec3 tissue = mix(vec3(.24, .40, .62), vec3(.55, .64, .78), clamp(fibre * 1.4 + ring * .3, 0., 1.));
	tissue = mix(tissue, vec3(.80, .46, .46), (.10 + .40 * head) * (.4 + blotch));   // blood
	tissue = mix(tissue, vec3(.93, .80, .60), clamp(gran, 0., 1.));
	tissue = mix(tissue, vec3(.92, .86, .80), clamp(rows, 0., 1.) * .8);
	tau += gran * .8 + rows * .7;
	// Light scattered by the organs seeps into the gelatine: nearest approach of the ray to the column of organs
	vec3 Ub = normalize(vUp), Rb = cross(T, Ub);
	vec2 vd = -vec2(dot(view, Rb), dot(view, Ub));
	vd /= max(length(vd), .05);
	vec2 rel = vec2(0., -.10 * vR) - vS.zw;
	float dist = abs(rel.x * vd.y - rel.y * vd.x) / max(vR, .02);
	float organ = exp(-dist * dist * 5.5) * smoothstep(.04, .12, vS.y) * (.75 + .5 * sin(vS.y * 61.) * .5);
	s.colour = mix(tissue, vec3(.86, .17, .10), clamp(organ * 1.1, 0., .85));
	tau += organ * .20;
	s.cover = 1. - exp(-tau);
	s.thin = .85;
	s.volume = .75;
	s.through = vec3(1., .86, .80);
	s.forward = .8;
	s.roughness = .38 + .25 * fibre;
	s.emissive += CR_FLASH * (crPulse(wBeat() - vS.y * .3) * vLook.y * smoothstep(.03, .1, vS.y) * (.012 + .075 * organ) * (.7 + fibre));
}
#include "flesh_body.gdshaderinc"
