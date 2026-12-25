shader_type spatial;
render_mode fog_disabled, specular_occlusion_disabled, shadows_disabled;
// The lake bed (seegrund in src/entities/dive/floor.ts): ice under salty mud, with glowing mats
#define LAKE_PAINT
#define LAKE_GLOW
#define LAKE_SSS vec3(.004, .012, .014)
#define LAKE_SHADOW
#include "lake.gdshaderinc"

void lakePaint(inout StdSurface s, vec3 wL) {
	float a = vn2(wL.xz * .045 + 4.), b = vn2(wL.xz * .31), c = vn2(wL.xz * 2.1);
	vec3 k = mix(vec3(.62, .54, .44), vec3(1.25, 1.2, 1.1), smoothstep(.52, .78, a * .6 + b * .4));   // silt, salt
	k = mix(k, vec3(.55, .30, .16), smoothstep(.62, .8, b * .7 + c * .3) * .55);                       // rust
	s.albedo *= k * .85;
}

vec3 lakeGlow(StdSurface s, vec3 wL) {
	vec4 nereus = wNereus();
	float dN = distance(wL.xz, nereus.xz), f = wFilm(wL.xz * .9 + 40.), aw = wAwake(dN, nereus.w), be = wPulse(wBeat() - distance(wL, nereus.xyz) / 58.);
	return vec3(.05, .50, .60) * f * exp(-dN * dN / 16000.) * (.05 * wTrail() * (.5 + be) + aw * (.05 + .5 * be)) + vec3(.1, .55, .6) * wShell(vRel) * (.05 + .9 * f);
}
#include "water_body.gdshaderinc"
