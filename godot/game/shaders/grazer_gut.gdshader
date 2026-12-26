shader_type spatial;
render_mode cull_front, fog_disabled, shadows_disabled;
// Gut of the grazers. It glows with the beat; that is how one finds them on the ceiling.
#define CR_F0 .006
#define CR_ROUGHNESS .6
#define CR_SOLID
#include "grazer.gdshaderinc"

void vertex() {
	vec3 rest;
	vec4 limb;
	crStand(VERTEX, NORMAL, CUSTOM0, INSTANCE_CUSTOM, true, rest, limb);
	vP = rest;
	vRig = limb;
	vSeed = INSTANCE_CUSTOM.y;
}

void crPaint(inout CrSurface s, vec3 view) {
	vec3 d = texture(tNormal, vP.zx * 5. + vSeed).rgb, e = texture(tDetail, vP.zy * 6.).rgb;
	vec3 c = mix(vec3(.07, .035, .012), vec3(.36, .20, .065), smoothstep(.3, .75, d.b * .7 + .3 * e.b));
	s.colour = mix(c, vec3(.45, .37, .27), (1. - s.nv) * (1. - s.nv) * .6);
	s.normal = normalize(s.normal + vec3(d.xy - .5, 0.) * .6);
	s.thin = .35;
	s.volume = .4;
	s.through = vec3(1., .6, .3);
}

vec3 crGlow(CrSurface s, vec3 view) {
	float nv = abs(dot(s.normal, view));
	return s.colour * vec3(4.6, 2.6, 1.3) * (nv * nv * (.12 + .8 * crPulse(wBeat())));
}
#include "flesh_body.gdshaderinc"
