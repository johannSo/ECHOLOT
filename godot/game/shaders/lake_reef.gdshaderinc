// The reef that has grown around the probe, and its colonies (colony in src/entities/dive/nereus.ts)
#define LAKE_GLOW
#define LAKE_SSS vec3(.02, .03, .025)
#define LAKE_SHADOW
#include "lake.gdshaderinc"

vec3 lakeGlow(StdSurface s, vec3 wL) {
	vec4 nereus = wNereus();
	float nz = vn3(wL * 3.1), tp = smoothstep(.62, .9, vn3(wL * 13.));
	float be = wPulse(wBeat() - distance(wL, nereus.xyz) * .02), aw = smoothstep(0., 14., nereus.w);
	return mix(vec3(.05, .48, .60), vec3(.20, .62, .40), nz) * tp * (.10 * wTrail() * (.5 + .8 * be) + aw * (.10 + 1.1 * be)) + vec3(.12, .6, .65) * wShell(vRel) * (.05 + tp);
}
#include "water_body.gdshaderinc"
