shader_type spatial;
render_mode fog_disabled, specular_occlusion_disabled, shadows_disabled;
// Chimneys of salt and magnesium minerals (schlot in src/entities/dive/floor.ts). Colours of the points: red = colonies
// (crowns, ledges), blue = hollows.
#define LAKE_PAINT
#define LAKE_GLOW
#define LAKE_SSS vec3(.006, .02, .02)
#define LAKE_SHADOW
#include "lake.gdshaderinc"
varying vec3 vMarks;

void vertex() {
	vRel = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz - uScene;
	vMarks = COLOR.rgb;
	COLOR = vec4(1.);
}

void lakePaint(inout StdSurface s, vec3 wL) {
	float cav = vMarks.b, st = vn2(vec2(atan(wL.x, wL.z) * 9., wL.y * .35)) * .5 + vn2(wL.xz * 1.7 + wL.y * .9) * .5;
	s.albedo *= mix(vec3(.92, .88, .78), vec3(.42, .28, .17), smoothstep(.45, .85, st * .7 + cav * .45)) * (1. - .7 * cav);
}

vec3 lakeGlow(StdSurface s, vec3 wL) {
	vec4 nereus = wNereus();
	float dN = distance(wL, nereus.xyz), be = wPulse(wBeat() - dN / 58.), aw = wAwake(dN, nereus.w);
	vec3 wq = wL + vec3(vn3(wL * 2.3), vn3(wL * 2.3 + 7.), vn3(wL * 2.3 + 13.)) * .9;
	float sp = smoothstep(.58, .86, vn3(wq * 9.) * .55 + vn3(wq * 23.) * .45) * smoothstep(.3, .75, vn3(wL * 1.1)) * 1.9;
	float sm = smoothstep(.35, .9, vn3(wq * 1.7 + 5.) * .7 + vn3(wq * 7.) * .3), e = vMarks.r * (sp * 1.3 + .18 * sm);
	return mix(vec3(.05, .50, .62), vec3(.16, .62, .42), vn3(wL * .6)) * e * (.085 * wTrail() * (.6 + .8 * be) + aw * (.10 + 1.0 * be))
		+ vec3(.1, .55, .6) * wShell(vRel) * (.05 + e);
}
#define LAKE_VERTEX
#include "water_body.gdshaderinc"
