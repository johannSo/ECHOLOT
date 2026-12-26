shader_type spatial;
render_mode blend_premul_alpha, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled;
// Undulating fins of the singers. CUSTOM0: across 0 … 1, width in m, side
#define CR_F0 .008
#define CR_ROUGHNESS .4
#define CR_DOUBLE
#include "singer.gdshaderinc"

varying vec3 vT;
varying vec3 vB;
varying vec3 vF;           // across, along, width
varying flat vec2 vLook;   // seed, glow

// Right, up and forward from the root in m
vec3 finLocal(vec3 fin, float u, float s, float time) {
	float w = fin.y, env = smoothstep(.085, .25, s) * (1. - .35 * smoothstep(.8, 1., s)), ph = s * 15.5 - time + fin.z * .35;
	float ang = (.72 * sin(ph - u * 1.15) + .12 * sin(ph * 1.9 + 1.)) * env - .16 - .16 * u;
	float ruf = u * u * u * (.030 * sin(s * 251. + time * .7) + .035 * sin(s * 143. - time * .9 + 2.)) * smoothstep(0., .3, w);
	return vec3(w * u * cos(ang), w * u * sin(ang) + ruf, -.22 * u * u * w);
}

void vertex() {
	vec4 look = crBodyRow(32);
	vec3 fin = CUSTOM0.xyz, p = VERTEX;
	float s = p.z, u = fin.x, time = look.x;
	CrFrame f = crSpine(s, look.y);
	f.R *= fin.z;
	vec3 o = finLocal(fin, u, s, time);
	vec3 du = finLocal(fin, u + .03, s, time) - finLocal(fin, u - .03, s, time);
	vec3 ds = finLocal(fin, u, s + .002, time) - finLocal(fin, u, s - .002, time);
	ds.z -= .004 * CR_LENGTH;
	vec3 n = normalize(cross(du, ds));
	VERTEX = f.P + (f.R * (abs(p.x) + o.x) + f.U * (p.y + o.y) + f.F * o.z) * look.y;
	NORMAL = normalize(f.R * n.x + f.U * n.y + f.F * n.z);
	mat3 toView = mat3(MODELVIEW_MATRIX);
	vT = toView * f.F;
	vB = toView * normalize(f.R * du.x + f.U * du.y + f.F * du.z);
	vF = vec3(u, s, fin.y);
	vLook = vec2(look.z, crBodyRow(33).x);
}

void crPaint(inout CrSurface s, vec3 view) {
	vec3 T = normalize(vT), B = normalize(vB);
	float x = vF.x * vF.z, z = vF.y * CR_LENGTH;   // m across and along
	vec2 u1 = vec2(x * .55, (z + x * .25) * .42) + vLook.x * 3.;
	vec3 d1 = texture(tDetail, u1).rgb, d2 = texture(tDetail, u1 * 3.1 + .2).rgb, nm = texture(tNormal, u1 * 1.5).rgb;
	vec2 nxy = (nm.xy - .5) * .7;
	// Rays: fine pairs of struts, slightly irregular, branching in the outer half
	float rp = (z + x * .25 + (nm.b - .5) * .10) * 9., r1 = abs(fract(rp) - .5) * 2., r2 = abs(fract(rp * 2. + .5) - .5) * 2.;
	float ray = smoothstep(.80, .98, r1) * (1. - .6 * vF.x) + .6 * smoothstep(.78, .98, r2) * smoothstep(.35, .7, vF.x);
	nxy.y += .25 * (fract(rp) - .5) * smoothstep(.3, 1., r1);
	s.normal = normalize(s.normal + (B * nxy.x + T * nxy.y));
	s.nv = clamp(abs(dot(s.normal, view)), .05, 1.);
	// Ragged margin
	float edgeN = crN2(vec2(z * 9., vLook.x * 7.)) * .6 + crN2(vec2(z * 31., 3.)) * .4, lim = 1. - (.012 + .035 * edgeN * edgeN) / max(vF.z, .12);
	float aa = fwidth(vF.x) + 1e-4, edge = 1. - smoothstep(lim - aa, lim + aa, vF.x);
	float margin = exp(-abs((lim - vF.x) * vF.z) / .016) * (.45 + .55 * nm.b * 2.), root = 1. - smoothstep(0., .45, vF.x), path = 1. / (.16 + s.nv);
	float tau = (.014 + .035 * root * root + .022 * nm.b) * path * path * .75 + ray * .07 * path + d1.r * .07 * (.4 + nm.b) + d2.b * d2.b * .10 * path + margin * .42;
	float gran = smoothstep(.25, .65, d1.g) + .5 * smoothstep(.35, .8, d2.g);
	tau += gran * .6;
	vec3 tissue = mix(vec3(.28, .43, .62), vec3(.64, .69, .76), clamp(ray + margin * .7 + d1.r * .5, 0., 1.));
	tissue = mix(tissue, vec3(.86, .42, .36), root * .55 + .12 * nm.b);
	s.colour = mix(tissue, vec3(.93, .80, .60), clamp(gran, 0., 1.));
	s.cover = (1. - exp(-tau)) * edge * smoothstep(0., .05, vF.x + .02);
	s.thin = 1.;
	s.volume = .7;
	s.through = vec3(1., .88, .84);
	s.forward = 1.;
	s.roughness = .36;
	s.emissive += CR_FLASH * (crPulse(wBeat() - vF.y * .3) * vLook.y * edge * (.035 * root + .03 * ray * root));
}
#include "flesh_body.gdshaderinc"
