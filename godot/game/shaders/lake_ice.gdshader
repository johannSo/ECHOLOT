shader_type spatial;
render_mode fog_disabled, specular_occlusion_disabled, shadows_disabled;
// The ice above the lake (eisdecke in src/entities/dive/ceiling.ts): hardly any gloss; the light enters and comes back blue-green.
// Cracks and bands of bubbles lie in the ice, and in the cracks glows the turf of microbes.
#define LAKE_VERTEX
#define LAKE_PAINT
#define LAKE_GLOW
#define LAKE_SSS vec3(.012, .055, .075)
#define LAKE_SHADOW
#include "lake.gdshaderinc"
#include "ice_tile.gdshaderinc"

void vertex() {
	vRoute = bendTile(VERTEX, NORMAL);
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
}

void lakePaint(inout StdSurface s, vec3 wL) {
	float big = vn2(wL.xz * .07), md = vn2(wL.xz * .6 + 3.);
	float vein = smoothstep(.86, 1., 1. - abs(vn2(wL.xz * .33 + 7.) * 2. - 1.));
	vec3 c = s.albedo * mix(vec3(.50, .66, .72), vec3(.95, 1., .99), smoothstep(.2, .8, big * .6 + md * .4));
	c = mix(c, vec3(.33, .38, .27), vein * .42 * smoothstep(.35, .7, big));
	float bub = smoothstep(.78, .92, vn2(wL.xz * 7.)) * smoothstep(.45, .75, vn2(wL.xz * .9 + 31.));
	c = mix(c, vec3(1.), bub * .45);
	vec2 nq = wL.xz - wNereus().xz;
	float nd = dot(nq, nq);
	if (nd < 36.) {
		// A ring of crust around the reef, in patches towards the rim; dark where it touches
		float rN = sqrt(nd) + 1.3 * (vn2(wL.xz * 1.3) - .5) + .5 * (vn2(wL.xz * 4.) - .5), kr = vn2(wL.xz * 6.);
		float ring = sstep(4.4, 2.5, rN);
		ring = smoothstep(.15, .75, ring + .5 * (kr - .5));
		c = mix(c, vec3(.30, .23, .15) * (.65 + .7 * kr), ring * .85);
		c *= 1. - .45 * sstep(3.4, 2.3, rN);
	}
	s.albedo = c;
}

vec3 lakeGlow(StdSurface s, vec3 wL) {
	// Awake turf: the pulse runs along the ceiling, away from the wreck
	vec4 nereus = wNereus();
	float dN = distance(wL, nereus.xyz), film = wFilm(wL.xz) * (.35 + .65 * vRoute);
	float beat = wPulse(wBeat() - dN / 58.), aw = wAwake(dN, nereus.w);
	float e = film * (.030 * wTrail() * vRoute * (.45 + 1.5 * beat) + aw * (.09 + .85 * beat) * (1. + 2.2 * exp(-dN / 22.)));
	return vec3(.05, .52, .62) * e + vec3(.12, .62, .70) * wShell(vRel) * (.10 + 1.2 * film) * (.5 + .5 * s.albedo.g);
}
#include "water_body.gdshaderinc"
