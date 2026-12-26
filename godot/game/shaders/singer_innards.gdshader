shader_type spatial;
render_mode cull_front, fog_disabled, shadows_disabled;
// Organs of the singers: cord, electric lamellae, gut. CUSTOM0: kind (0, 1, 2), along 0 … 1, around or a random number, cosine across
#define CR_F0 .007
#define CR_ROUGHNESS .4
#define CR_SOLID
#include "singer.gdshaderinc"

varying vec4 vK;
varying float vS;
varying flat float vGlow;

void vertex() {
	vec4 look = crBodyRow(32), k = CUSTOM0;
	vec3 q = VERTEX, at = VERTEX;
	float time = look.x;
	if (k.x == 1.) {
		float w = k.y * k.y;
		q.x += sign(q.x) * w * .012 * sin(time * .8 + at.z * 30.);
		q.y += w * .022 * sin(time * .6 - at.z * 26. + k.z);
		q.z += w * .0010 * sin(time * .7 + at.z * 40.);
	}
	CrFrame f = crSpine(q.z, look.y);
	VERTEX = f.P + (f.R * q.x + f.U * q.y) * look.y;
	NORMAL = normalize(f.R * NORMAL.x + f.U * NORMAL.y + f.F * NORMAL.z);
	vK = k;
	vS = q.z;
	vGlow = crBodyRow(33).x;
}

void crPaint(inout CrSurface s, vec3 view) {
	vec3 col;
	float fl = crPulse(wBeat() - vS * .3) * vGlow, fres = (1. - s.nv) * (1. - s.nv);
	if (vK.x < .5) {
		vec3 d = texture(tDetail, vec2(vS * 9., vK.z)).rgb;
		col = mix(vec3(.42, .055, .055), vec3(.78, .27, .22), .45 * d.b + .5 * d.r + .25 * crFbm(vec2(vS * 160., vK.z * 4.)));
		col = mix(col, vec3(.86, .62, .60), fres * .45);
		col = mix(col, vec3(.80, .55, .54), 1. - smoothstep(.015, .07, vS));
		s.emissive += CR_FLASH * (fl * .022 * (.4 + fres));
	} else if (vK.x < 1.5) {
		vec2 lu = vec2(vK.y * .30 + vK.z * 5., vK.w * .055 + vK.z * 3.);
		vec3 d = texture(tDetail, lu).rgb, nm = texture(tNormal, lu * 1.7).rgb;
		s.normal = normalize(s.normal + vec3(nm.xy - .5, 0.) * .35);
		s.nv = clamp(abs(dot(s.normal, view)), .05, 1.);
		fres = pow(1. - s.nv, 1.6);
		float hue = .5 + .5 * sin(vS * 61. + vK.z * 2.);
		vec3 deep = mix(vec3(.30, .018, .016), vec3(.52, .060, .022), hue * .7 + .3 * vK.z), lit = mix(vec3(.80, .115, .060), vec3(.92, .27, .075), hue);
		col = mix(deep, lit, .25 + .55 * fres + .25 * smoothstep(.5, 1., vK.y));
		col = mix(col, vec3(.94, .45, .28), .22 * d.b + .25 * d.r * smoothstep(.1, .6, vK.y));
		col = mix(col, vec3(.96, .74, .50), smoothstep(.80, 1., vK.y) * (.25 + .6 * step(.55, fract(vK.z * 7.))));
		col = mix(vec3(.55, .12, .10), col, smoothstep(0., .18, vK.y));
		col *= mix(.42, 1., smoothstep(.05, .6, vK.y)) * (.62 + .38 * abs(vK.w));   // crowded roots are dark
		float gap = .12 + .88 * pow(abs(vK.w), 1.5) + .5 * fres;
		s.emissive += CR_FLASH * (fl * gap * mix(1., .25, smoothstep(.2, 1., vK.y)) * (.35 + .8 * vK.z) * .6);
	} else {
		col = mix(vec3(.34, .24, .12), vec3(.72, .56, .30), crFbm(vec2(vS * 120., vK.z * 5.)));
		col = mix(col, vec3(.85, .80, .68), fres * .7);
	}
	s.colour = col;
	s.thin = .55;
	s.volume = .3;
	s.wrap = .45;
	s.through = vec3(1., .36, .16);
}
#include "flesh_body.gdshaderinc"
